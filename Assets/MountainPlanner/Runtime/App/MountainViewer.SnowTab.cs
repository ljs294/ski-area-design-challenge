using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Measure;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation;
using MountainPlanner.UI;
using MountainPlanner.UI.Hud;
using MountainPlanner.UI.Tools;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.16 commit 4 (SM-08 v2): Analysis › Snowmaking from the newest snapshot. Twice a second (as the lifts' live
    /// cells) the tab's model is built again only when the network, its answer, the hour's figures, the wet bulb or a
    /// source's rounded figures moved (<see cref="SnowTabModel.Signature"/>), so the HUD never rebuilds per tick. A row
    /// under the pointer lights its trail, water or pump on the map; a source's or a pump's row opens its card; a
    /// problem's Show me lights its parts and flies there.
    /// </summary>
    public sealed partial class MountainViewer
    {
        bool _snowTabWired, _snowTabForce;
        float _nextSnowTab;
        long _snowTabSig = long.MinValue;
        SnowTabModel _snowTabModel, _snowTabCapture;
        readonly SnowTabInput _snowTabInput = new SnowTabInput();
        readonly List<SnowTrailInfo> _snowTabTrails = new List<SnowTrailInfo>();
        readonly List<SnowSourceInfo> _snowTabSources = new List<SnowSourceInfo>();
        readonly HashSet<ulong> _snowTabUsed = new HashSet<ulong>();
        object _snowTabDoc, _snowTabSections;
        // The row under the pointer: its water's outline (UpdateWaterHover) or its pump's light (UpdateSnowHover).
        WaterKey _snowTabWater;
        SnowId _snowTabPart;

        void WireSnowTab()
        {
            if (_snowTabWired || Hud == null) return;
            _snowTabWired = true;
            Hud.SnowmakingHovered += HoverSnowTabRow;
            Hud.SnowmakingChosen += ChooseSnowTabRow;
            Hud.SnowmakingShowMe += ShowSnowTabProblem;
            Hud.SnowmakingRefreshWanted += () => _snowTabForce = true;
        }

        /// <summary>From <see cref="UpdateHud"/>: the tab's model twice a second, when anything it shows moved.</summary>
        void UpdateSnowTab()
        {
            if (Hud == null) return;
            WireSnowTab();
            if (!_snowTabForce && Time.unscaledTime < _nextSnowTab) return;
            _nextSnowTab = Time.unscaledTime + LiftLiveSeconds;
            _snowTabForce = false;
            if (_snowTabCapture != null) { Hud.SetSnowmaking(_snowTabCapture); return; }
            var s = _simNow;
            var doc = Design?.Document;
            var i = _snowTabInput;
            i.Net = doc?.Snow;
            var sol = s?.Snowmaking;
            // A solve of another network (an edit on its way) shows no figures until the new one lands.
            if (sol != null && (_snowNetBuilt == null || !ReferenceEquals(sol.Graph, _snowNetBuilt.Graph))) sol = null;
            i.Sol = sol;
            i.Figures = s?.GunFigures;
            i.GunTrails = s?.GunTrails;
            i.Live = s?.TrailSnowmaking;
            i.Check = s?.SnowCheck;   // BB122: "can run about N at once" while the every-gun answer is asked
            i.Weather = s != null;
            i.WetBulbBaseTenthsF = s?.WeatherBase.WetBulb ?? 0;
            i.WetBulbSummitTenthsF = s?.WeatherSummit.WetBulb ?? 0;
            i.Metric = DisplayUnits.Current == UnitSystem.Metric;
            bool any = i.Net != null && !i.Net.IsEmpty;
            if (any) { RefreshSnowTabTrails(doc); RefreshSnowTabSources(doc, s); }
            else { _snowTabTrails.Clear(); _snowTabSources.Clear(); _snowTabDoc = null; }
            i.Trails = _snowTabTrails;
            i.Sources = _snowTabSources;
            long sig = SnowTabModel.Signature(i);
            if (sig != _snowTabSig || _snowTabModel == null)
            {
                _snowTabSig = sig;
                _snowTabModel = SnowTabModel.Build(i);
            }
            Hud.SetSnowmaking(_snowTabModel);   // the same model again only lets a redraw held under an open menu through
        }

        /// <summary>
        /// The player's trails with built runs: each built run goes to the trail on its middle (as the worker is sent its
        /// schedule, <see cref="SnowmakingOn"/>), else stands as its own row. Built again when the design or its sections change.
        /// </summary>
        void RefreshSnowTabTrails(DesignDocument doc)
        {
            if (ReferenceEquals(doc, _snowTabDoc) && ReferenceEquals(_sections, _snowTabSections)) return;
            _snowTabDoc = doc;
            _snowTabSections = _sections;
            _snowTabTrails.Clear();
            var runsOf = new Dictionary<ulong, List<ulong>>();
            var order = new List<ulong>();
            // BB126: a row per built trail, with the id the worker knows it by (its guns and schedule are the trail's).
            if (_sections != null)
                foreach (var t in TrailUnits.Built(_sections))
                {
                    ulong row = t.Id.Value;
                    if (!runsOf.TryGetValue(row, out var list)) { runsOf[row] = list = new List<ulong>(); order.Add(row); }
                    list.Add(t.UnitId);
                }
            else
                foreach (var t in doc.Trails)
                {
                    if (t.Stage != WorkStage.Built) continue;
                    ulong row = GroomRowOfRun(doc, t.Id.Value);
                    if (!runsOf.TryGetValue(row, out var list)) { runsOf[row] = list = new List<ulong>(); order.Add(row); }
                    list.Add(t.Id.Value);
                }
            foreach (ulong row in order)
            {
                var plan = TrailSnowmakingNow(row);
                var resolved = TrailRowOf(row);
                var run = resolved == null ? doc.FindTrail(new TrailId(row)) : null;
                if (resolved == null && run == null) continue;
                var posted = resolved != null ? resolved.Posted : run.Posted;
                _snowTabTrails.Add(new SnowTrailInfo
                {
                    Id = row, Name = resolved != null ? resolved.Name : run.Name, Symbol = posted.HasValue ? TrailTool.Symbol(posted.Value) : "",
                    Runs = runsOf[row].ToArray(), Plan = plan ?? (run != null ? run.Snowmaking : TrailSnowmaking.Default),
                });
            }
        }

        /// <summary>The sources a pump house, an intake or an outlet names, with the snapshot's water.</summary>
        void RefreshSnowTabSources(DesignDocument doc, Simulation.SimSnapshot s)
        {
            _snowTabSources.Clear();
            if (s == null) return;
            _snowTabUsed.Clear();
            foreach (var h in doc.Snow.Houses) if (h.Source != 0) _snowTabUsed.Add(h.Source);
            foreach (var n in doc.Snow.Nodes) if (n.Source != 0) _snowTabUsed.Add(n.Source);
            for (int k = 0; k < s.SourceCount; k++)
            {
                ulong id = s.SourceIds[k];
                if (!_snowTabUsed.Contains(id)) continue;
                bool pond = doc.FindPond(new PondId(id)) != null, dam = !pond && doc.FindDam(new DamId(id)) != null;
                _snowTabSources.Add(new SnowSourceInfo
                {
                    Id = id, Name = SnowSourceName(id) ?? "Water", Kind = pond ? "Pond" : dam ? "Dam" : "Lake", Lake = !pond && !dam,
                    HeldGallons = s.SourceHeldGallons[k], CapacityGallons = s.SourceCapacityGallons[k], FloorGallons = s.SourceFloorGallons[k],
                    BelowFullMicrons = s.SourceBelowFullMicrons[k], InGpm = s.SourceInGpm[k], OutGpm = s.SourceOutGpm[k],
                });
            }
        }

        WaterKey SnowTabWaterKey(ulong source)
        {
            var doc = Design?.Document;
            if (doc == null || source == 0) return default;
            return new WaterKey(doc.FindPond(new PondId(source)) != null ? KindPond : doc.FindDam(new DamId(source)) != null ? KindDam : KindLake, source);
        }

        // ---------- hover, select, show me ----------

        void HoverSnowTabRow(SnowRowKind kind, ulong id)
        {
            _snowTabWater = kind == SnowRowKind.Source ? SnowTabWaterKey(id) : default;
            _snowTabPart = kind == SnowRowKind.Part ? new SnowId(id) : SnowId.None;
            ulong trail = kind == SnowRowKind.Trail ? id : 0;
            FocusTrailRow(trail != 0 ? trail : _hoveredTrailRow != 0 ? _hoveredTrailRow : _focusedTrailRow);
        }

        void ChooseSnowTabRow(SnowRowKind kind, ulong id)
        {
            if (kind == SnowRowKind.Source) { var key = SnowTabWaterKey(id); if (!key.IsNone) ShowWaterCardFor(key.ToString()); }
            else if (kind == SnowRowKind.Part) { _snowCardAtMm = 0; ShowWaterCardFor(SnowCards.Key(new SnowId(id))); }
        }

        readonly List<SnowId> _snowTabShow = new List<SnowId>();

        /// <summary>Show me, as the Check tool's: its parts lit and the camera on the first; a source's opens its card.</summary>
        void ShowSnowTabProblem(SnowTabModel.Problem p)
        {
            if (p == null) return;
            if (p.Source != 0) { ChooseSnowTabRow(SnowRowKind.Source, p.Source); return; }
            var net = Design?.Document?.Snow;
            if (net == null || p.Parts.Length == 0) return;
            _snowTabShow.Clear();
            PointMm? at = null;
            foreach (ulong v in p.Parts)
            {
                var id = new SnowId(v);
                _snowTabShow.Add(id);
                if (at.HasValue) continue;
                if (net.FindGun(id) is SnowGun gun) at = gun.At;
                else if (net.FindNode(id) is SnowNode node) at = node.At;
                else if (net.FindHouse(id) is PumpHouse house) at = house.Centre;
                else if (net.FindPipe(id) is SnowPipe pipe && pipe.Route.Count > 0) at = pipe.Route[pipe.Route.Count / 2];
            }
            ShowSnowPieces(_snowTabShow, at);
        }

        // ---------- the ui-parity states (-uicapture) ----------

        /// <summary>-uicapture: the mockup's fixed tab (null: the sim's own again).</summary>
        internal void SetSnowTabForCapture(SnowTabModel m)
        {
            _snowTabCapture = m;
            _snowTabSig = long.MinValue;
            _snowTabModel = null;
            _snowTabForce = true;
            UpdateSnowTab();
        }
    }
}
