using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation.Snowmaking;
using MountainPlanner.UI.Tools;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Bug Bash 2 BB123 part 2 (owner 2026-12-16): Analysis › Snowmaking behaves like Analysis › Network. While it is open
    /// the ground is locked at Snow depth and the snow pipes and guns show (<see cref="Presentation.MapLayers.SetSnowView"/>,
    /// the player's layers left alone), the weather is off, the guns' patches lie on the ground, and only the snowmaking parts
    /// can be picked. The tab's Maps menu colours the pipes by one of three maps (<see cref="SnowMap"/>; none each time the tab
    /// opens). The Guns choice (Current Plan or All Guns) is one for the maps and the Check network tool: it holds while the
    /// game is open, starts on Current Plan in each loaded game, and asks the worker for its "every gun running" solve only
    /// while the tab or the tool shows it.
    /// </summary>
    public sealed partial class MountainViewer
    {
        bool _snowTabOn, _snowMapsWired, _snowAllGuns;
        SnowMap _snowMap;

        /// <summary>Analysis › Snowmaking open (tests and captures).</summary>
        internal bool SnowTabOn => _snowTabOn;
        internal SnowMap SnowMapOn => _snowMap;
        internal bool SnowAllGuns => _snowAllGuns;

        void WireSnowMaps()
        {
            if (_snowMapsWired || Hud == null) return;
            _snowMapsWired = true;
            Hud.SnowViewChanged += on =>
            {
                _snowTabOn = on;
                if (on) _snowMap = SnowMap.None;   // the plan: plain pipes each time the tab opens
                ShowSnowTabView();
            };
            Hud.SnowMapChosen += m => { _snowMap = m; SyncSnowMaps(); };
            Hud.SnowGunsChosen += SetSnowAllGuns;
            Hud.SnowFlowFloorChosen += on => { _snowFlowFloor = on; SyncSnowMaps(); };
        }

        void ShowSnowTabView()
        {
            _layers?.SetSnowView(_snowTabOn);
            UpdateSnowCheck();
            SyncSnowMaps();
        }

        /// <summary>The Guns choice (the legend's dropdown, the Check tool's switch).</summary>
        bool _snowFlowFloor = true;

        void SetSnowAllGuns(bool all)
        {
            _snowAllGuns = all;
            UpdateSnowCheck();
            SyncSnowMaps();
        }

        /// <summary>The worker's "every gun running" solve runs only while something shows it.</summary>
        void UpdateSnowCheck() => SetSnowCheck(_snowAllGuns && (_snowTabOn || _tools?.ActiveId == CheckNetworkTool.ToolId));

        /// <summary>The HUD's copy of the map and the choice, and whether no gun runs in the answer shown (from <see cref="UpdateHud"/>).</summary>
        void SyncSnowMaps()
        {
            if (Hud == null) return;
            WireSnowMaps();
            var s = _simNow;
            var sol = _snowCheckOn ? s?.SnowCheck : s?.Snowmaking;
            bool idle = false;
            if (sol != null && sol.Solved)
            {
                idle = true;
                foreach (var st in sol.GunStates) if (st == GunState.Running || st == GunState.RunningWarm) { idle = false; break; }
            }
            Hud.SetSnowMaps(_snowMap, _snowAllGuns, idle);
            // Owner 2026-12-16: by default a pipe carrying less water than one gun draws shows as no flow.
            int gunGpm = Domain.Snowmaking.GunCatalog.LeastStageGpm;
            Hud.SetSnowFlowFloor(_snowFlowFloor, gunGpm);
            if (_snowView != null) _snowView.FlowFloorGpm = _snowFlowFloor ? gunGpm : Presentation.Snowmaking.SnowMapColours.NoFlowGpm;
        }

        /// <summary>Opens Analysis › Snowmaking with <paramref name="map"/> on (or closes it), as the player would (captures).</summary>
        internal void SetSnowMapForCapture(SnowMap map, bool open = true)
        {
            if (Hud == null) return;
            if (open)
            {
                Hud.SetAnalysisTab("snow");
                Hud.SetAnalysis(true);
            }
            else Hud.SetAnalysis(false);
            _snowMap = open ? map : SnowMap.None;
            SyncSnowMaps();
        }

        /// <summary>A loaded game (or a new area) starts on Current Plan with the tab's map off.</summary>
        void ResetSnowMaps()
        {
            _snowAllGuns = false;
            _snowMap = SnowMap.None;
        }

        // ---------- the guns' patches ----------

        object _plumeGuns, _plumeGround;
        readonly Vector2[] _plumeXz = new Vector2[24];

        /// <summary>Each gun's landing patch on the ground (the gun tool's outline), laid again when the guns or the ground change.</summary>
        void SetSnowPlumes(Domain.Design.SnowNetwork net, object ground)
        {
            if (ReferenceEquals(net.Guns, _plumeGuns) && ReferenceEquals(ground, _plumeGround)) return;
            _plumeGuns = net.Guns;
            _plumeGround = ground;
            var plumes = new Vector3[net.Guns.Count][];
            for (int i = 0; i < plumes.Length; i++)
            {
                var g = net.Guns[i];
                int n = SnowGunTool.OutlineXz(g.Model, g.At, g.AimCentideg, _plumeXz);
                var o = new Vector3[n];
                for (int k = 0; k < n; k++)
                {
                    float x = _plumeXz[k].x, z = _plumeXz[k].y, h = _resort.Surface.HeightAt(x, z);
                    o[k] = new Vector3(x, (float.IsNaN(h) ? 0 : h) + 0.3f, z);
                }
                plumes[i] = o;
            }
            _snowView.SetPlumes(plumes);
        }
    }
}
