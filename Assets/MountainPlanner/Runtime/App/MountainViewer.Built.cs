using System;
using System.Collections.Generic;
using MountainPlanner.App.Edits;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Geo;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Design;
using MountainPlanner.Presentation.Lifts;
using MountainPlanner.World.Lifts;
using UnityEngine;
using MountainPlanner.World;

namespace MountainPlanner.App
{
    /// <summary>
    /// Built work on the mountain (task 07, decision SK11): built trails through the terrain shader's trail map (groomed
    /// in winter, mown in summer, earth faces) and built lifts as their models, rope and moving chairs. Plans stay with
    /// the DesignOverlay's lines. It follows the terrain edit session's history and redraws once the edits it changed
    /// have been laid over the mountain.
    /// </summary>
    public sealed partial class MountainViewer
    {
        [Tooltip("The lift models (Mountain Planner ▸ Import Lifts): terminals, towers and chairs for built lifts.")]
        public LiftModelSet Lifts;
        public Material LiftStructureMaterial, LiftGlassMaterial, LiftChairMaterial;
        [Tooltip("MountainPlanner/LiftCable: the haul rope.")]
        public Shader CableShader;

        TrailSurfaceMap _trailMap;
        LiftMaterials _liftMaterials;
        Material _cableMaterial;
        readonly Dictionary<LiftId, (Lift Lift, LiftView View)> _liftViews = new Dictionary<LiftId, (Lift, LiftView)>();
        // TW-02 v4 (task 15): the ground under each built lift's towers when its view was built; hand grading there rebuilds
        // the view (its masts follow the ground under fixed heads).
        readonly Dictionary<LiftId, double[]> _liftGround = new Dictionary<LiftId, double[]>();
        TerrainEditSession _builtFor;
        bool _builtDirty;
        // Task P3-11: the engine-free part of the built work (the trail look's numbers, the trails' shapes and ratings) runs
        // on a worker while the ground lands, for the design and edits it was started with.
        System.Threading.Tasks.Task<TrailMapView.Prepared> _builtJob;
        DesignDocument _builtJobDoc;
        Domain.Edits.TerrainEdits _builtJobTerrain;
        float _liftSnow = -1;

        /// <summary>The built lifts' views (captures and tests).</summary>
        public IEnumerable<LiftView> LiftViews
        {
            get { foreach (var kv in _liftViews) yield return kv.Value.View; }
        }

        /// <summary>True while built work waits to be redrawn: captures wait for it.</summary>
        bool BuiltBusy => _builtDirty;

        void FollowBuiltWork(TerrainEditSession session)
        {
            if (_builtFor != null) _builtFor.History.Changed -= MarkBuiltDirty;
            _builtFor = session;
            FollowDesignForSimulation(session);   // SI-20: the simulation reads each revision too (MountainViewer.Simulation.cs)
            if (session == null) return;
            session.History.Changed += MarkBuiltDirty;
            _trailMap ??= new TrailSurfaceMap();
            _liftMaterials ??= new LiftMaterials(LiftStructureMaterial, LiftGlassMaterial, LiftChairMaterial);
            if (_cableMaterial == null && CableShader != null) _cableMaterial = new Material(CableShader) { name = "Haul rope" };
            _stepTo = default;   // another design: its first change is a whole one
            _designEpoch++;
            SnowOnlyChange(session.History.Current);
            _builtDirty = true;
        }

        // Bug Bash 2 BB104: a snowmaking-only edit on the same ground (a gun, a hydrant, a water line) changes nothing the
        // built work draws (trails, lifts, their lists and labels) or the ski network reads, so none of it is redone.
        void MarkBuiltDirty(DesignSnapshot snapshot) { if (!SnowOnlyChange(snapshot)) _builtDirty = true; }

        DesignSnapshot _stepTo;
        bool _stepSnowOnly;
        /// <summary>Counts the design changes that weren't snowmaking-only on the same ground: two designs of one count
        /// share their built work and their ski network.</summary>
        long _designEpoch;

        /// <summary>
        /// Whether <paramref name="now"/> differs from the design before it only in its snowmaking network, with the ground
        /// the very same (a pump house or a booster lays a pad, so that is a whole change). One answer per change, whoever
        /// of the design's followers asks first.
        /// </summary>
        bool SnowOnlyChange(DesignSnapshot now)
        {
            if (ReferenceEquals(now.Document, _stepTo.Document) && ReferenceEquals(now.Terrain, _stepTo.Terrain)) return _stepSnowOnly;
            // Bug Bash 2 BB109: a trail's grooming or snowmaking setting chosen is such a change too: nothing built, drawn or
            // skied reads them (it was the whole resort drawn again, a new ski network and the lift lines laid out twice: a
            // second's freeze a click).
            _stepSnowOnly = _stepTo.Document != null && now.Document != null && ReferenceEquals(now.Terrain, _stepTo.Terrain)
                            && now.Document.SameButSnowAndUpkeep(_stepTo.Document);
            if (!_stepSnowOnly) _designEpoch++;
            _stepTo = now;
            return _stepSnowOnly;
        }

        /// <summary>
        /// BB104: whether what was made from <paramref name="was"/> still stands for <paramref name="doc"/>, for the things that
        /// read none of a design's snowmaking network (grooming, mowing, the groomers' ways, the water): the very same design,
        /// or one that differs only in that network.
        /// </summary>
        static bool SnowAside(DesignDocument doc, object was) => ReferenceEquals(doc, was) || doc != null && was is DesignDocument w && doc.SameButSnow(w);

        /// <summary>
        /// BB109: as <see cref="SnowAside"/>, across a trail's grooming or snowmaking setting too, for the things that read
        /// neither (the groomers' ways and depot, the mowing, the water): <see cref="DesignDocument.SameButSnowAndUpkeep"/>.
        /// </summary>
        static bool UpkeepAside(DesignDocument doc, object was) => ReferenceEquals(doc, was) || doc != null && was is DesignDocument w && doc.SameButSnowAndUpkeep(w);

        /// <summary>The count <paramref name="doc"/> belongs to when it is the current design, else -1 (never matched).</summary>
        long EpochOf(DesignDocument doc) => doc != null && ReferenceEquals(doc, _stepTo.Document) ? _designEpoch : -1;

        /// <summary>TW-02 v4: each tower's base level from the lift's own earthwork (the ground before hand grading), or null.</summary>
        static List<double> FixedBases(LiftBuild.Works works, Lift lift)
        {
            var rope = works?.Rope;
            if (rope == null || rope.Towers.Count != lift.Towers.Count) return null;
            var bases = new List<double>(rope.Towers.Count);
            foreach (var t in rope.Towers) bases.Add(t.BaseY);
            return bases;
        }

        // The ground now at each tower's base (and where a leaned foot may slide), to notice hand grading under a lift.
        double[] GroundUnderTowers(Lift lift, LiftBuild.Works works, Domain.Edits.IHeightSource heights)
        {
            var rope = works?.Rope;
            if (rope == null || heights == null || _resort == null) return Array.Empty<double>();
            double len = lift.LengthMetres;
            if (len <= 0) return Array.Empty<double>();
            var a = _resort.Frame.ToAlbers((float)lift.Bottom.XMetres, (float)lift.Bottom.YMetres);
            var b = _resort.Frame.ToAlbers((float)lift.Top.XMetres, (float)lift.Top.YMetres);
            double ux = (b.X - a.X) / len, uy = (b.Y - a.Y) / len;
            var g = new double[rope.Towers.Count * 2];
            for (int i = 0; i < rope.Towers.Count; i++)
            {
                var t = rope.Towers[i];
                g[2 * i] = heights.At(a.X + ux * t.BaseS, a.Y + uy * t.BaseS);
                g[2 * i + 1] = heights.At(a.X + ux * t.RopeS, a.Y + uy * t.RopeS);
            }
            return g;
        }

        static bool SameGround(double[] a, double[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (Math.Abs(a[i] - b[i]) > 1e-4) return false;
            return true;
        }

        // BR22 (round 4): the heights the towers read while a brush paints, its changes swapped in each frame (one, so no garbage).
        Domain.Edits.DeltaHeights _liveTowerGround;
        /// <summary>The towers re-heighted live in the last call, and its time, ms (the brush bench).</summary>
        public double LastLiveTowersMs { get; private set; }
        /// <summary>Towers moved live since the bench last cleared it, and by the last rebuild of the built work (Confirm: none, BR22).</summary>
        public int LiveTowersMoved { get; set; }
        public int LastBuiltTowersMoved { get; private set; }

        /// <summary>
        /// BR22 (round 4): each built lift's towers stood on <paramref name="ground"/> (a stroke in hand, or a set of edits)
        /// under their fixed heads, as Confirm will stand them (the same heights: <see cref="Domain.Edits.EditedHeights.At(Domain.Edits.IHeightSource, Domain.Edits.EditLattice, Domain.Edits.IPointDeltas, double, double)"/>):
        /// only the towers whose foot is near <paramref name="dirty"/> (lattice points; null for all), only those whose steel
        /// changes move, and nothing is built or destroyed.
        /// </summary>
        void LiveTowers(Domain.Edits.IPointDeltas ground, PointRect? dirty)
        {
            if (_liftViews.Count == 0 || _resort == null || _edits == null || ground == null) return;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var heights = _edits.Pipeline.Heights;
            if (_liveTowerGround == null || !ReferenceEquals(_liveTowerGround.Source, heights.Source))
                _liveTowerGround = new Domain.Edits.DeltaHeights(heights.Source, heights.Lattice, ground);
            _liveTowerGround.Deltas = ground;
            Rect? near = null;
            if (dirty is PointRect d)
            {
                // A tower's foot reads the ground a metre round it, and a leaned foot slides along the line: a few metres' margin.
                const float margin = 4;
                var lat = heights.Lattice;
                var (x0, z0) = _resort.Frame.ToLocal(new AlbersPoint(lat.X(d.MinColumn), lat.Y(d.MaxRow)));
                var (x1, z1) = _resort.Frame.ToLocal(new AlbersPoint(lat.X(d.MaxColumn), lat.Y(d.MinRow)));
                near = Rect.MinMaxRect((float)x0 - margin, (float)z0 - margin, (float)x1 + margin, (float)z1 + margin);
            }
            foreach (var kv in _liftViews)
                if (kv.Value.View != null && kv.Value.View.Reheight(kv.Value.Lift, _liveTowerGround, _resort.Frame, near)) LiveTowersMoved += kv.Value.View.LastReheightMoved;
            _liveTowerGround.Deltas = null;   // the stroke in hand isn't kept past the frame
            LastLiveTowersMs = watch.Elapsed.TotalMilliseconds;
        }

        /// <summary>Once the edits are laid, redraws the trail map and any lift that changed. Called every frame; cheap when nothing did.</summary>
        /// <summary>How long the last rebuild of the built lifts and trail lines took on the main thread, ms (the brush bench).</summary>
        public double LastBuiltMs { get; private set; }

        float _builtLiftScale = -1, _builtRelayNext;
        int _builtLiftVersion = -1;
        bool _relayLiftLines;
        Func<float, float, float> _onSnow;
        /// <summary>How often the lift lines over the snow follow its changes (real seconds; about a face hour at 1×).</summary>
        const float RelaySeconds = 15;

        void UpdateBuiltWork()
        {
            if (_builtFor == null || _resort == null) return;
            float snow = _layers != null && _layers.SnowOn ? _layers.SiteSnow : 0;   // task 4.07 PR A2: as the trees
            if (_liftSnow != snow)
            {
                _liftSnow = snow;
                _liftMaterials?.SetSnowLoad(snow);
            }
            ShowLifts(_layers == null || _layers.LiftsOn, false);
            // Task 4.07 PR A3 round 3: the lines and labels laid over the snow follow it: at once when the Snow layer switches
            // the shell, and as the snow changes, at most every RelaySeconds (the lifts themselves stand on the earth and stay).
            var liftStates = _resort.States;
            if (liftStates != null && liftStates.LiftVersion != _builtLiftVersion)
            {
                bool switched = liftStates.LiftScale != _builtLiftScale;
                if (switched || Time.unscaledTime >= _builtRelayNext)
                {
                    bool first = _builtLiftScale < 0;
                    _builtLiftVersion = liftStates.LiftVersion;
                    _builtLiftScale = liftStates.LiftScale;
                    _builtRelayNext = Time.unscaledTime + RelaySeconds;
                    // The switch lays everything again; the snow's own changes only the lift lines (cheap; the trail map's
                    // rebuild is not, so its lines follow the snow at the switch and with the design).
                    if (!first && _builtFor != null) { _builtDirty |= switched; _relayLiftLines = true; }
                }
            }
            if (_relayLiftLines && !_builtDirty)
            {
                _relayLiftLines = false;
                // Moves the lines' points onto the snow, with no allocation (the benchmark's garbage rule).
                _onSnow ??= (x, z) => _resort != null ? _resort.Surface.SurfaceAt(x, z) : 0;
                _mapLines?.Drape(_onSnow);
            }
            if (!_builtDirty) return;
            if (EditsBusy)
            {
                // While the ground lands: the numbers behind the trail look and the trails' shapes and ratings, off the main
                // thread, over the committed edits (what the ground will show) and the earthwork as accepted.
                if (_builtJob == null && _edits != null && _trailLayer != null)
                {
                    var jobDoc = _builtFor.History.Document;
                    var jobTerrain = _builtFor.History.Terrain;
                    var shown = _builtFor.Pipeline.Heights;
                    var jobHeights = new Domain.Edits.EditedHeights(shown.Source, shown.Lattice, jobTerrain);
                    var frame = _resort.Frame;
                    var earthwork = _edits.Earthwork;
                    var map = _trailMap;
                    var layer = _trailLayer;
                    _builtJobDoc = jobDoc;
                    _builtJobTerrain = jobTerrain;
                    _builtJob = System.Threading.Tasks.Task.Run(() =>
                    {
                        map.Prepare(jobDoc, jobHeights, frame, t => earthwork.DetailOf(t.Id.Value) as TrailBuild);
                        return layer.Prepare(jobDoc, jobHeights, frame, earthwork);
                    });
                }
                return;
            }
            if (_builtJob != null && !_builtJob.IsCompleted) return;   // BuiltBusy stays true until it's taken
            _builtDirty = false;
            var builtWatch = System.Diagnostics.Stopwatch.StartNew();
            LastBuiltTowersMoved = 0;
            if (_designOverlay != null) _designOverlay.ShowBuilt = !ReferenceEquals(_designOverlay.History, _builtFor.History);
            var doc = _builtFor.History.Document;
            var heights = _builtFor.Pipeline.Heights;
            // The job's result counts only for the design and ground now shown; else everything is worked out here.
            TrailMapView.Prepared prepared = null;
            bool mapPrepared = false;
            if (_builtJob != null)
            {
                if (_builtJob.Status == System.Threading.Tasks.TaskStatus.RanToCompletion && ReferenceEquals(_builtJobDoc, doc) && ReferenceEquals(_builtJobTerrain, heights.Edits))
                {
                    prepared = _builtJob.Result;
                    mapPrepared = true;
                }
                else if (_builtJob.IsFaulted) Debug.LogException(_builtJob.Exception);
                _builtJob = null;
                _builtJobDoc = null;
                _builtJobTerrain = null;
            }
            int trails = mapPrepared ? _trailMap.Upload() : _trailMap.Rebuild(doc, heights, _resort.Frame, t => _edits?.Earthwork?.DetailOf(t.Id.Value) as TrailBuild);
            double mapMs = builtWatch.Elapsed.TotalMilliseconds;
            RebuildTrailLayer(doc, heights, prepared);   // the Trails map layer (MountainViewer.Trails.cs, task 08)
            double layerMs = builtWatch.Elapsed.TotalMilliseconds - mapMs;
            var keep = new HashSet<LiftId>();
            foreach (var lift in doc.Lifts)
            {
                if (lift.Stage != WorkStage.Built) continue;
                keep.Add(lift.Id);
                var works = _edits?.Earthwork?.DetailOf(lift.Id.Value) as LiftBuild.Works;
                var underTowers = GroundUnderTowers(lift, works, heights);
                if (_liftViews.TryGetValue(lift.Id, out var shown) && ReferenceEquals(shown.Lift, lift) && _liftGround.TryGetValue(lift.Id, out var was))
                {
                    if (SameGround(was, underTowers)) continue;
                    // BR21: only the ground under its towers moved (a confirmed brush session): the towers re-height in place,
                    // under their fixed heads, with no rebuild of the terminals, rope and chairs.
                    if (shown.View.Reheight(lift, heights, _resort.Frame)) { _liftGround[lift.Id] = underTowers; LastBuiltTowersMoved += shown.View.LastReheightMoved; continue; }
                }
                if (shown.View != null && shown.View == _hovered) _hovered = null;
                if (shown.View != null && shown.View == _held) _held = null;
                shown.View?.Dispose();
                _liftViews.Remove(lift.Id);
                // A lift built before towers came to the tool (task 09) has none: it can't be drawn until it's edited or
                // re-placed. One lift that can't be drawn never stops the others.
                if (lift.Towers.Count == 0 && !LiftCatalogIds.IsBelt(lift.CatalogId))   // a carpet has none (surface lifts PR B)
                {
                    Debug.LogWarning($"[Built] {lift.Name}: no towers (built before task 09's placement); not drawn until it's edited");
                    continue;
                }
                var view = new LiftView(_resort.Root.transform, Lifts, _liftMaterials, _cableMaterial, lift.Name);
                try
                {
                    // LT41: the type's two colours; TW-02 v4: the heads where the lift's own earthwork left them.
                    view.Build(lift, heights, _resort.Frame, LiftLivery.For(lift.CatalogId), FixedBases(works, lift));
                }
                catch (Exception e)
                {
                    Debug.LogException(e);
                    view.Dispose();
                    continue;
                }
                _liftViews[lift.Id] = (lift, view);
                _liftGround[lift.Id] = underTowers;
                var rope = view.Rope;
                SetLiftMapLine(lift, view);
                if (rope == null)
                {
                    var bed = view.Bed;
                    Debug.Log($"[Built] {lift.Name}: a carpet, {bed?.Modules.Count ?? 0} modules, {bed?.LengthMetres / 0.3048 ?? 0:F0} ft, " +
                              $"grade {bed?.Grade ?? 0:P0} ({bed?.AverageGrade ?? 0:P0} on average), rise {bed?.RiseMetres / 0.3048 ?? 0:F1} ft");
                    continue;
                }
                Debug.Log($"[Built] {lift.Name}: {rope.Towers.Count} towers ({string.Join(", ", view.Heads)}), {view.ChairCount} chairs, " +
                          $"TW-01 v2 {(rope.ClearanceOk ? "OK" : "SHORT")} ({(rope.Type.Tow ? "rope over the track" : "lowest chair")} {rope.LowestClearance / 0.3048:F1} ft at {rope.LowestClearanceS / 0.3048:F0} ft, " +
                          $"shortfall {rope.Shortfall / 0.3048:F1} ft at {rope.ShortfallS / 0.3048:F0} ft), top tension {rope.TopTensionShare:P0} of rating, " +
                          $"trains {(view.Posed ? $"posed{(view.RigidNote.Length > 0 ? $" ({view.RigidNote} fixed: no pivots)" : "")} (rope off the axles: {view.RopeRadii} m; {view.SheaveCount} sheaves turn with it; tangent within {view.PoseError * 180 / Math.PI:F3}°{(view.SideMismatches > 0 ? $", {view.SideMismatches} head(s) disagree with the rope's bend:{view.MismatchNote}" : "")})" : "not posable (shipped models)")}, " +
                          $"rope leaves the bottom at {rope.BottomExitLoaded * Mathf.Rad2Deg:F1}° loaded / {rope.BottomExitEmpty * Mathf.Rad2Deg:F1}° empty and reaches the top at " +
                          $"{rope.TopEntryLoaded * Mathf.Rad2Deg:F1}° / {rope.TopEntryEmpty * Mathf.Rad2Deg:F1}° ({(rope.TerminalsOk ? "within" : "OVER")} TW-16), " +
                          (rope.Towers.Count > 0   // a lift built before task 09 places its towers has none
                              ? $"station foundations {rope.Towers[0].Reveal / 0.3048:F1} / {rope.Towers[rope.Towers.Count - 1].Reveal / 0.3048:F1} ft"
                              : "no towers yet"));
            }
            if (_relayLiftLines)
            {
                _relayLiftLines = false;
                foreach (var kv in _liftViews) if (kv.Value.View != null) SetLiftMapLine(kv.Value.Lift, kv.Value.View);
            }
            double liftsMs = builtWatch.Elapsed.TotalMilliseconds - mapMs - layerMs;
            var gone = new List<LiftId>();
            foreach (var kv in _liftViews) if (!keep.Contains(kv.Key)) gone.Add(kv.Key);
            if (_mapLines != null)
            {
                var shown = new HashSet<ulong>();
                foreach (var kv in _liftViews) if (!gone.Contains(kv.Key)) shown.Add(kv.Key.Value);
                _mapLines.KeepOnly(shown);
            }
            foreach (var id in gone)
            {
                if (_liftViews[id].View == _hovered) _hovered = null;
                if (_liftViews[id].View == _held) _held = null;
                _liftViews[id].View.Dispose();
                _liftViews.Remove(id);
                _liftGround.Remove(id);
            }
            ShowLifts(_liftsShown, true);   // new views take the layer
            FillLiftList(doc);
            LabelLifts(doc);
            RequestNetwork(doc);   // the ski network, off the main thread (MountainViewer.Network.cs, task P3-10)
            int chairs = 0;
            foreach (var kv in _liftViews) chairs += kv.Value.View != null ? kv.Value.View.ChairCount : 0;
            LastBuiltMs = builtWatch.Elapsed.TotalMilliseconds;
            _countBuilt++;
            // The split (task P3-11): the trail look (its own stages), the Trails layer, the lifts, and the lists and labels.
            if (trails > 0 || _liftViews.Count > 0)
                Debug.Log($"[Built] {trails} trails, {_liftViews.Count} lifts drawn, {chairs} chairs ({LastBuiltMs:F1} ms{(mapPrepared ? ", prepared while the ground landed" : "")}: trail look {mapMs:F1} ({_trailMap.LastSplit}), " +
                          $"trail layer {layerMs:F1} ({_trailLayer?.LastSplit}; sections {_lastSectionsMs:F1}), lifts {liftsMs:F1}, lists and labels {LastBuiltMs - mapMs - layerMs - liftsMs:F1})");
        }

        // ---------- lift names on the Labels layer (task 09, UI-16) ----------

        MountainPlanner.UI.LandmarkLabelOverlay _liftLabels;
        readonly List<(string Name, MapLabelSpot[] Spots)> _liftLabelSpots = new List<(string, MapLabelSpot[])>();

        // Each lift's name centred on its line and slanted with it (NT7), rebuilt when the design changes; lift names
        // always show (NT7: lift labels win).
        /// <summary>LT10: the lift's trail-map line, ticks at its towers, laid over the snow (task 4.07 PR A3).</summary>
        void SetLiftMapLine(Lift lift, LiftView view)
        {
            if (_mapLines == null) _mapLines = new LiftMapLines(_resort.Root.transform);
            var rope = view.Rope;
            var b0 = new Vector3((float)lift.Bottom.XMetres, 0, (float)lift.Bottom.YMetres);
            var t0 = new Vector3((float)lift.Top.XMetres, 0, (float)lift.Top.YMetres);
            var along = (t0 - b0).normalized;
            var ticks = new List<Vector3>(rope?.Towers.Count ?? 0);
            if (rope != null) foreach (var tower in rope.Towers) ticks.Add(b0 + along * (float)tower.BaseS);
            var surface = _resort.Surface;
            _mapLines.Set(lift.Id.Value, b0, t0, ticks, (x, z) => surface.SurfaceAt(x, z));
        }

        void LabelLifts(DesignDocument doc)
        {
            if (Hud == null || _resort == null) return;
            _liftLabelSpots.Clear();
            foreach (var l in doc.Lifts)
            {
                Vector2 a = DesignFrame.ToLocal(l.Bottom), b = DesignFrame.ToLocal(l.Top), mid = (a + b) / 2;
                // Task 4.11 PR B: the plate leads the name, as the mockup's map labels write it ("3  Summit Quad").
                _liftLabelSpots.Add((string.IsNullOrEmpty(l.Plate) ? l.Name : l.Plate + "  " + l.Name, new[] { new MapLabelSpot(OnGround(mid), OnGround(a), OnGround(b)) }));
            }
            _liftLabels ??= new MountainPlanner.UI.LandmarkLabelOverlay(Hud.ContourLabelLayer, _labelPlacement, MountainPlanner.UI.LabelPlacement.Lifts, yields: false);
            _liftLabels.SetLabels(_liftLabelSpots);
        }

        Vector3 OnGround(Vector2 p) => new Vector3(p.x, _resort.Surface.SurfaceAt(p.x, p.y), p.y);   // task 4.07 PR A3: the top of the snow

        // ---------- Analysis › Lifts (task 09) ----------

        readonly List<MountainPlanner.UI.LiftRow> _liftRowList = new List<MountainPlanner.UI.LiftRow>();
        /// <summary>LO-11 v2: each lift's hold gust in mph (-1: never), for the card's Today row.</summary>
        readonly Dictionary<ulong, int> _holdMph = new Dictionary<ulong, int>();
        bool _liftListWired;
        ulong _focusedLiftId;   // a row under the pointer or a card open: lit like a held lift

        void FillLiftList(DesignDocument doc)
        {
            if (Hud == null || _resort == null) return;
            if (!_liftListWired)
            {
                _liftListWired = true;
                Hud.LiftFocused += id => _focusedLiftId = id;
                Hud.LiftEditChosen += id => ChooseLiftTool(MountainPlanner.UI.Tools.EditLiftTool.ToolId, id);
                Hud.LiftRemoveChosen += id => ChooseLiftTool(MountainPlanner.UI.Tools.RemoveLiftTool.ToolId, id);
                // F6 (LT39): the card's rename, one undoable step that leaves the ground as it is.
                Hud.LiftRenamed = (id, name) =>
                {
                    var history = Design;
                    if (history == null) return "No design is open";
                    var r = history.Submit(new RenameLift(history.Revision, new LiftId(id), name));
                    return r.Accepted ? null : r.Reason;
                };
                // Task 4.11 PR B: the plate, and Runs and Hours (LO-09, LO-07 v2), each one undoable step.
                Hud.LiftPlateChanged = (id, plate) =>
                {
                    var history = Design;
                    if (history == null) return "No design is open";
                    var r = history.Submit(new SetLiftPlate(history.Revision, new LiftId(id), plate));
                    return r.Accepted ? null : r.Reason;
                };
                Hud.LiftScheduleChanged = (id, peak, hours) =>
                {
                    var history = Design;
                    if (history == null) return "No design is open";
                    var r = history.Submit(new SetLiftSchedule(history.Revision, new LiftId(id), peak ? LiftSchedule.PeakDays : LiftSchedule.Daily, hours));
                    return r.Accepted || r.Reason == "Nothing changes." ? null : r.Reason;
                };
                Hud.LiftRideChosen += StartRide;
            }
            _holdMph.Clear();
            _liftRowList.Clear();
            foreach (var l in doc.Lifts)
            {
                var type = LiftType.Of(l);
                double vertical = l.Levels is LiftLevels lv ? lv.TopMetres - lv.BottomMetres
                    : _resort.Surface.HeightAt((float)l.Top.XMetres, (float)l.Top.YMetres) - _resort.Surface.HeightAt((float)l.Bottom.XMetres, (float)l.Bottom.YMetres);
                double slope = Math.Sqrt(l.LengthMetres * l.LengthMetres + vertical * vertical);
                int hold = MountainPlanner.Simulation.SimWorld.HoldLimitMph(MountainPlanner.Simulation.Pacing.Default, MountainPlanner.Simulation.SimDesign.Input(l));
                _holdMph[l.Id.Value] = hold;
                _liftRowList.Add(new MountainPlanner.UI.LiftRow
                {
                    Id = l.Id.Value, Name = l.Name, Model = MountainPlanner.UI.Tools.LiftTypeMenu.ModelName(l.CatalogId),
                    Kind = MountainPlanner.UI.Tools.LiftTypeMenu.TypeName(l.CatalogId),   // F5
                    Status = MountainPlanner.UI.OperatingStatusWords.Placeholder(l.Stage == WorkStage.Built),   // F4: until 4.11
                    LengthMetres = slope, VerticalMetres = Math.Abs(vertical), Capacity = type.Capacity,
                    RideSeconds = type.SpeedMetresPerSecond > 0 ? type.RideSeconds(slope) : 0,
                    Towers = l.Towers.Count, Built = l.Stage == WorkStage.Built,
                    Heads = null, LowestChairsMetres = double.NaN, RiseMetres = double.NaN, RiseLimitMetres = double.PositiveInfinity,
                    Plate = l.Plate, HoldMph = hold, PeakDays = l.Schedule == LiftSchedule.PeakDays, OwnHours = l.Hours, ResortHours = doc.Hours,
                });
                // F6: the built lift's own figures, from its solved rope.
                if (_liftViews.TryGetValue(l.Id, out var shown) && shown.View?.Rope is LiftRope rope)
                {
                    var row = _liftRowList[_liftRowList.Count - 1];
                    var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
                    foreach (var h in shown.View.Heads)
                    {
                        string k = h.Replace("tower_", "");
                        counts[k] = counts.TryGetValue(k, out int c) ? c + 1 : 1;
                    }
                    var parts = new List<string>();
                    foreach (var kv in counts) parts.Add($"{kv.Value} {kv.Key}");
                    row.Heads = string.Join(", ", parts);
                    row.LowestChairsMetres = rope.LowestClearance;
                    row.LowestLabel = MountainPlanner.UI.Tools.LiftSummary.Lowest(rope.Type);
                    row.RiseMetres = rope.RiseMetres;
                    row.RiseLimitMetres = rope.Type.RiseLimitMetres;
                    _liftRowList[_liftRowList.Count - 1] = row;
                }
            }
            Hud.SetLifts(_liftRowList);
        }

        // The card's Edit or Remove: that tool, open on the lift.
        void ChooseLiftTool(string toolId, ulong lift)
        {
            if (_tools == null || Hud == null) return;
            Hud.SetAnalysis(false);
            Hud.SetToolboxTab("lifts");
            Hud.SetToolbox(true);
            if (_tools.ActiveId != toolId) _tools.Choose(toolId);
            if (_tools.Active is MountainPlanner.UI.Tools.EditLiftTool edit) edit.Open(lift);
            else if (_tools.Active is MountainPlanner.UI.Tools.RemoveLiftTool remove) remove.Choose(lift);
        }

        // The Lifts map layer (task 09, LT7; Bug Bash 2 BB127, owner 2026-12-16: "turning off the lift layers shouldn't hide
        // lifts, just their map icons"): off hides the lifts' map lines, names and planned lines; the models, rope, chairs and
        // their riders always draw, and the lifts still pick.
        bool _liftsShown = true;
        void ShowLifts(bool on, bool force)
        {
            if (on == _liftsShown && !force) return;
            _liftsShown = on;
            foreach (var kv in _liftViews) if (kv.Value.View?.Root != null) kv.Value.View.Root.SetActive(!LiftHidden(kv.Key));
            _mapLines?.SetVisible(on && !_networkOn && !TrafficOn);   // the Network view's diagram stands in for them (task P3-10)
        }

        void DrawChairs()
        {
            if (_liftViews.Count == 0 || Camera == null) return;
            var cam = Camera.GetComponent<UnityEngine.Camera>();
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            using (ChairsMarker.Auto())
                foreach (var kv in _liftViews) if (!LiftHidden(kv.Key)) kv.Value.View.DrawChairs(cam, ChairSeconds(kv.Key));
            _chairTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
            _chairFrames++;
        }

        // The chairs' main-thread cost (task 09's benchmark): a profiler marker, and a mean logged when the viewer goes.
        static readonly Unity.Profiling.ProfilerMarker ChairsMarker = new Unity.Profiling.ProfilerMarker("MountainPlanner.Lifts.Chairs");
        long _chairTicks;
        int _chairFrames;

        void LogChairCost()
        {
            if (_chairFrames == 0) return;
            double ms = _chairTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency / _chairFrames;
            Debug.Log($"[Chairs] {ms:F3} ms a frame on the main thread over {_chairFrames} frames, {_liftViews.Count} lifts");
        }

        // ---------- the hovered lift glows (task 09, LT23) ----------

        LiftOutline _outline;
        LiftView _hovered;
        ulong _hoveredId;
        // The lift a tool holds lit (Remove lift's first click), and its view.
        ulong _heldLiftId;
        LiftView _held;
        LiftMapLines _mapLines;

        /// <summary>The built lifts' map lines (captures and tests).</summary>
        public LiftMapLines LiftMapLines => _mapLines;

        /// <summary>The lift lit under the pointer now, or null (captures and tests).</summary>
        public LiftView HoveredLift => _hovered;

        /// <summary>For captures and tests: where the pointer is (a fraction of the screen), or null for the mouse.</summary>
        internal Vector2? HoverPointerForCapture;
        bool _hoverFirstLift = Array.IndexOf(Environment.GetCommandLineArgs(), "-hoverlift") >= 0;

        // Every frame: with no tool armed, the pointer off the panels and out of photo mode, the nearest lift part under the
        // pointer (within a few pixels, in front of the ground) lights its whole lift. Allocates nothing.
        void UpdateLiftHover()
        {
            LiftView hit = null;
            ulong hitId = 0;
            var cam = Camera != null ? Camera.GetComponent<UnityEngine.Camera>() : null;
            // Riding (task 4.11 PR B): the eye is on the lift, so the map's lines are as good as gone (fade distance 0).
            if (_mapLines != null && cam != null) _mapLines.Follow(cam, _riding ? 0f : Camera.Distance, _riding ? 0 : _hoveredId != 0 ? _hoveredId : _heldLiftId);
            _liftLabels?.Update(cam, _resort?.Surface, _liftsShown && _hudShown && !PhotoOpen && (Hud == null || Hud.LabelsOn));
            _areaLabels?.Update(cam, _resort?.Surface, _liftsShown && _hudShown && !PhotoOpen && (Hud == null || Hud.LabelsOn));   // NW-15: the Areas' names (task P3-10)
            UpdateTowerNumbers(cam);   // LD3: T1…Tn over the draft's towers
            // The Network view picks its own way (MountainViewer.Network.cs, task P3-10).
            bool picking = !_networkOn && !_snowTabOn && (_tools == null || !_tools.Armed || _tools.Active is MountainPlanner.UI.Tools.IPicksLifts || _focusedLiftId != 0);
            bool draft = DraftView != null;
            if (!draft) _draftPart = int.MinValue;
            if ((_liftViews.Count > 0 && picking || draft) && cam != null && !PhotoOpen && !_riding)
            {
                // -hoverlift (captures): the pointer on the first built lift on screen, a fifth of the way round its rope (a
                // carpet: its middle).
                if (_hoverFirstLift && HoverPointerForCapture == null)
                    foreach (var kv in _liftViews)
                    {
                        var at = cam.WorldToScreenPoint(kv.Value.View.RopePoint(0.2f));
                        if (at.z <= 0 || at.x < 0 || at.y < 0 || at.x > Screen.width || at.y > Screen.height) continue;
                        HoverPointerForCapture = new Vector2(at.x / Screen.width, at.y / Screen.height);
                        break;
                    }
                var mouse = UnityEngine.InputSystem.Mouse.current;
                Vector2? screen = HoverPointerForCapture.HasValue ? new Vector2(HoverPointerForCapture.Value.x * Screen.width, HoverPointerForCapture.Value.y * Screen.height)
                    : mouse != null && !_scriptedRun ? mouse.position.ReadValue() : (Vector2?)null;   // a scripted run: not the real pointer
                if (screen.HasValue && !PointerOverUi(screen.Value))
                {
                    var ray = cam.ScreenPointToRay(screen.Value);
                    float ground = Camera.GroundAlong(ray, 30000);
                    if (float.IsNaN(ground)) ground = 30000;
                    // About 8 pixels' worth of slack at each distance.
                    float slack = 8 * 2 * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, cam.pixelHeight);
                    float best = float.MaxValue;
                    if (picking)
                    {
                        foreach (var kv in _liftViews)
                        {
                            var view = kv.Value.View;
                            if (view != null && !LiftHidden(kv.Key) && view.Pick(ray, ground + 2, slack, out float t) && t < best) { best = t; hit = view; hitId = kv.Key.Value; }
                        }
                    }
                    PickDraft(ray, ground, slack);
                }
            }
            // A lift a tool holds (Remove lift's first click) stays lit with the hovered one.
            if (_heldLiftId != 0 && !picking) _heldLiftId = 0;
            LiftView held = null;
            ulong holding = _riding ? 0 : _heldLiftId != 0 ? _heldLiftId : _focusedLiftId;   // a tool's lift, else Analysis' row or card (none while riding)
            if (holding != 0) foreach (var kv in _liftViews) if (kv.Key.Value == holding) { held = kv.Value.View; break; }
            if (!_networkOn && !_snowTabOn && !_riding) OpenLiftCardOnClick(cam);   // BB123 part 2: only snowmaking parts pick under its tab
            if (hit == _hovered && held == _held && _draftLit == _draftLitShown) return;
            _draftLitShown = _draftLit;
            _hovered?.SetHighlight(false);
            _held?.SetHighlight(false);
            _hovered = hit;
            _hoveredId = hitId;
            _held = held;
            if (_hoverFirstLift) Debug.Log(hit != null ? $"[Hover] lift {hitId:x16} lit" : "[Hover] nothing lit");
            _hovered?.SetHighlight(true);
            _held?.SetHighlight(true);
            bool lit = hit != null || held != null || _draftLit;
            if (_outline == null && lit && cam != null) _outline = new LiftOutline(cam);
            if (_outline != null) _outline.Lit = lit;
        }

        // ---------- the lift card from the map (F6, LT39) ----------

        Vector2 _cardPress;
        ulong _cardPressId;
        bool _cardPressed;

        // With no tool armed, a click on a lift (the lit one, or a plan's dashed line) opens its card, as Analysis › Lifts'
        // row does; a drag (the camera) doesn't.
        void OpenLiftCardOnClick(UnityEngine.Camera cam)
        {
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (Hud == null || cam == null || mouse == null || PhotoOpen || (_tools != null && _tools.Armed)) { _cardPressed = false; return; }
            var pos = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame && !PointerOverUi(pos) && !SkierTookPress)   // a skier's dot wins (4.13)
            {
                _cardPressed = true;
                _cardPress = pos;
                _cardPressId = _hoveredId != 0 ? _hoveredId : PlanUnder(cam, pos);
            }
            if (!_cardPressed || !mouse.leftButton.wasReleasedThisFrame) return;
            _cardPressed = false;
            if (_cardPressId == 0 || (pos - _cardPress).sqrMagnitude > 36) return;
            ulong now = _hoveredId != 0 ? _hoveredId : PlanUnder(cam, pos);
            if (now == _cardPressId) Hud.OpenLiftCardFor(now);
        }

        // A planned lift's dashed line within 8 pixels of the pointer, as Remove lift picks plans.
        ulong PlanUnder(UnityEngine.Camera cam, Vector2 screen)
        {
            var doc = Design?.Document;
            if (doc == null || doc.Lifts.Count == 0 || !_liftsShown) return 0;
            var ray = cam.ScreenPointToRay(screen);
            float along = Camera.GroundAlong(ray, 30000);
            if (float.IsNaN(along)) return 0;
            var g = ray.GetPoint(along);
            var p = new Vector2(g.x, g.z);
            float reach = Mathf.Max(5f, 8 * along * 2 * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Max(1, cam.pixelHeight));
            ulong best = 0;
            foreach (var l in doc.Lifts)
            {
                if (l.Stage != WorkStage.Plan) continue;
                var a = DesignFrame.ToLocal(l.Bottom);
                var ab = DesignFrame.ToLocal(l.Top) - a;
                float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude) : 0;
                float d = Vector2.Distance(p, a + ab * t);
                if (d < reach) { reach = d; best = l.Id.Value; }
            }
            return best;
        }

        void ReleaseBuiltWork()
        {
            _builtJob = null;
            _builtJobDoc = null;
            _builtJobTerrain = null;
            _hovered = null;
            _hoveredId = 0;
            _held = null;
            _heldLiftId = 0;
            _outline?.Dispose();
            _outline = null;
            _mapLines?.Dispose();
            _mapLines = null;
            FollowBuiltWork(null);
            foreach (var kv in _liftViews) kv.Value.View.Dispose();
            _liftViews.Clear();
            _liftGround.Clear();
            _trailMap?.Dispose();
            _trailMap = null;
            _liftMaterials?.Dispose();
            _liftMaterials = null;
            if (_cableMaterial != null) Destroy(_cableMaterial);
            _cableMaterial = null;
        }
    }
}
