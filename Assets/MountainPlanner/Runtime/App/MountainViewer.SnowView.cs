using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Design;
using MountainPlanner.Presentation.Snowmaking;
using MountainPlanner.UI;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.15: the snowmaking network on the map (<see cref="SnowNetworkView"/>), shown with the Snow pipes map layer, a
    /// snowmaking tool in hand, or Analysis › Snowmaking open. It draws the design's network at once and, on the tab's map
    /// (Bug Bash 2 BB123 part 2), colours it from the game's last solve (the "every gun" check's with All Guns), greyed while a
    /// newer edit is still being solved. Rebuilt only when the network, the solve, the map or the ground move (at most a few
    /// times a second), never per frame.
    /// </summary>
    public sealed partial class MountainViewer
    {
        SnowNetworkView _snowView;
        SnowNetwork _snowViewNet;
        SnowSolution _snowViewSol;
        SnowMap _snowViewMap;
        object _snowViewGround;
        const int ProfileStepMm = 10_000;
        internal const string PipesHeldByTool = "Shown while a snowmaking tool is in hand. Put the tool away to switch the pipes off.";
        internal const string PipesHeldByTab = "Shown while Analysis › Snowmaking is open. Close the tab to switch the pipes off.";
        internal const string GunsHeldByTab = "Shown while Analysis › Snowmaking is open. Close the tab to switch the guns off.";

        void TickSnowView(Camera cam)
        {
            if (_resort == null || _layers == null) return;
            UpdateSnowCheck();   // BB123 part 2: the "every gun" solve only while the tab or the Check tool shows it
            var net = Design?.Document?.Snow;
            bool any = net != null && !net.IsEmpty;
            var map = _snowTabOn ? _snowMap : SnowMap.None;
            // Task 4.16 commit 3 (owner 2026-12-06): the buried network is its own map layer, Snow pipes (off by default), and
            // shows anyway while a snowmaking tool is in hand or Analysis › Snowmaking is open; the guns are models and icons.
            bool shown = any && (_layers.SnowPipesShown || SnowToolInHand);
            if (!shown)
            {
                if (_snowView != null) _snowView.Visible = false;
                _snowLabels?.Update(cam, _resort.Surface, false);
                UpdateTrailFigures(net, null, SnowMap.None);   // the trails' names plain again
                return;
            }
            _snowView ??= new SnowNetworkView(_resort.Root.transform) { Sight = SnowLineHidden };
            _snowView.Visible = true;
            var s = _simNow;
            var sol = s?.SnowCheck ?? s?.Snowmaking;
            // A solve of another network (an edit still on its way) colours nothing: the shape shows greyed.
            if (sol != null && (_snowNetBuilt == null || !ReferenceEquals(sol.Graph, _snowNetBuilt.Graph))) sol = null;
            bool stale = _snowCompile != null || !_simSnowNetSent || (s?.SnowSolvePending ?? false) || (sol == null && map != SnowMap.None);
            _snowView.Stale = stale && map != SnowMap.None;
            _snowView.Map = map;
            _snowView.PlumesOn = _snowTabOn;
            var ground = _snowService?.Ground;
            long slow = SlowLog.Now;
            if (!ReferenceEquals(net, _snowViewNet) || !ReferenceEquals(sol, _snowViewSol) || map != _snowViewMap || !ReferenceEquals(ground, _snowViewGround))
            {
                // Keep the last colours until the new solve lands, so an edit greys the map instead of blanking it.
                // (BB104: the figures are worked out only for the map that is on, so switching it builds this again.)
                if (sol != null || !ReferenceEquals(net, _snowViewNet) || map != _snowViewMap) BuildSnowView(net, sol ?? (ReferenceEquals(net, _snowViewNet) ? _snowViewSol : null), ground, map);
                _snowViewNet = net;
                if (sol != null) _snowViewSol = sol;
                _snowViewMap = map;
                _snowViewGround = ground;
            }
            if (_snowTabOn) SetSnowPlumes(net, ground);
            SlowLog.Lap(ref slow, "snow pipes laid out");
            _snowView.Follow(cam);
            SlowLog.Lap(ref slow, "snow pipes drawn");
            // BB104: the names are the houses', the lines' and the nodes' (a gun has none), so a gun placed leaves them be.
            // BB123 part 2: with a map on, the names carry its figures, made again when the map or the answer changes.
            var figuresSol = map == SnowMap.None ? null : _snowViewSol;
            if (!ReferenceEquals(net.Nodes, _snowLabelsNodes) || !ReferenceEquals(net.Pipes, _snowLabelsPipes) || !ReferenceEquals(net.Houses, _snowLabelsHouses)
                || map != _snowLabelsMap || !ReferenceEquals(figuresSol, _snowLabelsSol))
                BuildSnowLabels(net, figuresSol, map);
            UpdateTrailFigures(net, figuresSol, map);
            _snowLabels?.Update(cam, _resort.Surface, _hudShown && !PhotoOpen && Hud != null && Hud.LabelsOn);
        }

        /// <summary>A tool that works on the network (water line, pump house, inline pump, snow gun, check).</summary>
        bool SnowToolInHand
        {
            get
            {
                string id = _tools?.ActiveId;
                return id == MountainPlanner.UI.Tools.WaterLineTool.ToolId || id == MountainPlanner.UI.Tools.PumpHouseTool.ToolId
                    || id == MountainPlanner.UI.Tools.InlinePumpTool.ToolId || id == MountainPlanner.UI.Tools.SnowGunTool.ToolId
                    || id == MountainPlanner.UI.Tools.CheckNetworkTool.ToolId
                    || id == MountainPlanner.UI.Tools.RemoveWaterTool.ToolId;   // BB105: it removes the network's parts too
            }
        }

        LandmarkLabelOverlay _snowLabels;
        object _snowLabelsNodes, _snowLabelsPipes, _snowLabelsHouses;
        SnowMap _snowLabelsMap;
        SnowSolution _snowLabelsSol;
        int _trailFiguresVersion = -1;
        SnowSolution _trailFiguresSol;
        readonly List<(string Name, MapLabelSpot[] Spots)> _trailFigureOrder = new List<(string, MapLabelSpot[])>();

        /// <summary>
        /// BB123 part 2: on the Water flow map each trail's name carries its guns and the water they draw ("Run 14 · 7 guns ·
        /// 406 gpm"); off it the names are plain again. Made only when the map, the answer or the trails change.
        /// </summary>
        void UpdateTrailFigures(SnowNetwork net, SnowSolution sol, SnowMap map)
        {
            if (_trailLabels == null) return;
            var shown = map == SnowMap.Flow ? sol : null;
            if (_trailFiguresVersion == _trailLabelsVersion && ReferenceEquals(shown, _trailFiguresSol)) return;
            bool had = _trailFiguresSol != null;
            _trailFiguresVersion = _trailLabelsVersion;
            _trailFiguresSol = shown;
            if (shown == null)
            {
                if (had) _trailLabels.SetLabels(_trailLabelOrder);
                return;
            }
            var gunTrails = _simNow?.GunTrails;
            Func<ulong, ulong> trailOf = gunTrails != null ? gunTrails.TrailOf : (Func<ulong, ulong>)null;
            _trailFigureOrder.Clear();
            for (int i = 0; i < _trailLabelOrder.Count; i++)
            {
                var (name, spots) = _trailLabelOrder[i];
                string figure = i < _trailLabelOrderPieces.Count ? MountainPlanner.UI.Tools.SnowCards.TrailFigure(net, shown, _trailLabelOrderPieces[i], trailOf) : null;
                _trailFigureOrder.Add((figure == null ? name : name + " · " + figure, spots));
            }
            _trailLabels.SetLabels(_trailFigureOrder);
        }
        readonly List<(string Name, MapLabelSpot[] Spots)> _snowLabelSpots = new List<(string, MapLabelSpot[])>();

        /// <summary>
        /// The network's names on the map (plan: P#/J#/H#), with the other sets' and never over them: pump houses first, then
        /// each water line along its middle, then the inline pumps, the junctions and the hydrants, so a crowded view keeps
        /// the names that matter and drops the hydrants'. Rebuilt when the network changes, never per frame.
        /// </summary>
        void BuildSnowLabels(SnowNetwork net, SnowSolution sol = null, SnowMap map = SnowMap.None)
        {
            _snowLabelsNodes = net.Nodes;
            _snowLabelsPipes = net.Pipes;
            _snowLabelsHouses = net.Houses;
            _snowLabelsMap = map;
            _snowLabelsSol = sol;
            if (Hud == null) return;
            _snowLabelSpots.Clear();
            Vector3 Up(PointMm p, float up) { var v = SnowOnGround(p); v.y += up; return v; }
            string With(string name, SnowId id)
            {
                string figure = MountainPlanner.UI.Tools.SnowCards.MapFigure(net, sol, id, map);
                return figure == null ? name : name + " · " + figure;
            }
            foreach (var h in net.Houses) _snowLabelSpots.Add((With(h.Name, h.Id), new[] { MapLabelSpot.Upright(Up(h.Centre, 8)) }));
            foreach (var p in net.Pipes)
            {
                double len = SnowGeometry.Length(p.Route);
                if (len < 60_000 || string.IsNullOrEmpty(p.Name)) continue;   // under about 200 ft: its ends' names say enough
                double mid = len / 2, half = System.Math.Min(20_000, len / 4);
                _snowLabelSpots.Add((With(p.Name, p.Id), new[] { new MapLabelSpot(Up(SnowGeometry.At(p.Route, mid), 2), Up(SnowGeometry.At(p.Route, mid - half), 2), Up(SnowGeometry.At(p.Route, mid + half), 2)) }));
            }
            var ends = new Dictionary<SnowId, int>();
            foreach (var p in net.Pipes)
            {
                ends[p.From] = ends.TryGetValue(p.From, out int a) ? a + 1 : 1;
                ends[p.To] = ends.TryGetValue(p.To, out int b) ? b + 1 : 1;
            }
            foreach (var kind in new[] { SnowNodeKind.Pump, SnowNodeKind.Junction, SnowNodeKind.Hydrant })
                foreach (var n in net.Nodes)
                {
                    if (n.Kind != kind) continue;
                    if (kind == SnowNodeKind.Junction && !n.IsTap && ends.TryGetValue(n.Id, out int meet) && meet == 2) continue;   // a bend
                    // BB137 (snowmaking drawing is slow): hydrant and junction names only near the camera (owner, 2026-12-20);
                    // pumps, houses and lines at any distance.
                    float near = kind == SnowNodeKind.Pump ? 0 : SnowNearNameMetres;
                    _snowLabelSpots.Add((With(MountainPlanner.UI.Tools.SnowSnap.Label(net, n), n.Id), new[] { MapLabelSpot.Upright(Up(n.At, 3), near) }));
                }
            _snowLabels ??= new LandmarkLabelOverlay(Hud.ContourLabelLayer, _labelPlacement, LabelPlacement.Snowmaking,
                                                     nudges: new[] { Vector2.zero, new Vector2(0, -18), new Vector2(0, 18) },
                                                     sightEvery: 12);   // BB137: hundreds of names; a third of the ground tests
            _snowLabels.SetLabels(_snowLabelSpots);
        }

        /// <summary>BB137: how near the camera (metres along its view) a hydrant's or a junction's name shows.</summary>
        internal const float SnowNearNameMetres = 600;

        readonly List<double> _profileAt = new List<double>();

        /// <summary>Whether the ground hides a point of the network (resort metres) from the eye: the map names' own test
        /// (<see cref="UI.LabelSight"/>), to a point 3 m over the snow lying there, so a pipe under a whale still shows.</summary>
        bool SnowLineHidden(Vector3 eye, Vector3 at)
        {
            if (_resort == null) return false;
            var s = _resort.Surface;
            float top = World.TerrainSurfaces.SurfaceAt(s, at.x, at.z);
            at.y = (float.IsNaN(top) ? at.y : Mathf.Max(at.y, top)) + 3f;
            long from = UI.LabelSight.Ticks;
            bool hidden = UI.LabelSight.Hidden(_resort.Root.transform.InverseTransformPoint(eye), at, s);
            _snowSightTicks += UI.LabelSight.Ticks - from;   // BB137 round 2: the lap's split (zero unless timing)
            return hidden;
        }

        /// <summary>BB137 round 2: Stopwatch ticks the pipes' and pins' ground tests took while LabelSight was timing.</summary>
        long _snowSightTicks;

        /// <summary>BB104: a pipe's line as last laid on the ground: its sample spots along the route and their points.</summary>
        sealed class SnowPipeLine
        {
            public SnowPipe Pipe;
            public object Ground;
            public double[] At;
            public Vector3[] Points;
        }

        Dictionary<ulong, SnowPipeLine> _snowPipeLines = new Dictionary<ulong, SnowPipeLine>();

        void BuildSnowView(SnowNetwork net, SnowSolution sol, IGroundHeights ground, SnowMap map)
        {
            var pipes = new SnowNetworkView.Pipe[net.Pipes.Count];
            // BB104: a pipe is laid on the ground once and kept while it and the ground are the very same; a gun or a hydrant
            // added, or a new solve, lays no pipe again (this was every pipe, a point every 10 m, twice a click).
            var lines = new Dictionary<ulong, SnowPipeLine>(pipes.Length);
            for (int i = 0; i < pipes.Length; i++)
            {
                var p = net.Pipes[i];
                if (!_snowPipeLines.TryGetValue(p.Id.Value, out var line) || !ReferenceEquals(line.Pipe, p) || !ReferenceEquals(line.Ground, ground))
                {
                    _profileAt.Clear();
                    double len = SnowGeometry.Length(p.Route), run = 0;
                    // The route's own points and one every 10 m between them, so the colours follow the ground.
                    for (int k = 0; k < p.Route.Count; k++)
                    {
                        if (k > 0)
                        {
                            double seg = Math.Sqrt(p.Route[k - 1].DistanceSquared(p.Route[k]));
                            int steps = (int)Math.Ceiling(seg / ProfileStepMm);
                            for (int j = 1; j < steps; j++) _profileAt.Add(run + seg * j / steps);
                            run += seg;
                        }
                        _profileAt.Add(Math.Min(run, len));
                    }
                    var laid = new Vector3[_profileAt.Count];
                    for (int k = 0; k < laid.Length; k++) laid[k] = SnowOnGround(SnowGeometry.At(p.Route, _profileAt[k]));
                    line = new SnowPipeLine { Pipe = p, Ground = ground, At = _profileAt.ToArray(), Points = laid };
                }
                lines[p.Id.Value] = line;
                var pts = line.Points;
                // BB123 part 2: only the map that is on is worked out (switching it builds this again); the arrows on Friction
                // loss need the flow too.
                float[] psi = null, gpm = null, loss = null;
                if (map == SnowMap.Pressure)
                {
                    psi = new float[pts.Length];
                    if (sol != null && ground != null) SnowProfile.PressureAlong(sol, p, ground, line.At, psi);
                    else for (int k = 0; k < psi.Length; k++) psi[k] = float.NaN;
                }
                else if (map == SnowMap.Flow || map == SnowMap.Friction)
                {
                    gpm = new float[pts.Length];
                    if (map == SnowMap.Friction) loss = new float[pts.Length];
                    FlowAlong(sol, p, line.At, gpm, loss);
                }
                pipes[i] = new SnowNetworkView.Pipe { Id = p.Id.Value, Points = pts, Psi = psi, Gpm = gpm, Loss = loss, DiameterIn = p.DiameterIn };
            }
            _snowPipeLines = lines;
            var ends = new Dictionary<SnowId, int>();
            foreach (var p in net.Pipes)
            {
                ends[p.From] = ends.TryGetValue(p.From, out int a) ? a + 1 : 1;
                ends[p.To] = ends.TryGetValue(p.To, out int b) ? b + 1 : 1;
            }
            var marks = new List<SnowNetworkView.Mark>(net.Nodes.Count + net.Guns.Count + net.Houses.Count);
            foreach (var h in net.Houses)
            {
                float yaw = h.BearingCentideg / 100f * Mathf.Deg2Rad;
                marks.Add(new SnowNetworkView.Mark { Id = h.Id.Value, Kind = SnowNetworkView.MarkKind.House, At = SnowOnGround(h.Centre), Dir = new Vector2(Mathf.Sin(yaw), Mathf.Cos(yaw)) });
            }
            foreach (var n in net.Nodes)
            {
                SnowNetworkView.MarkKind kind;
                var dir = Vector2.zero;
                switch (n.Kind)
                {
                    case SnowNodeKind.Hydrant: kind = SnowNetworkView.MarkKind.Hydrant; break;
                    case SnowNodeKind.Intake: kind = SnowNetworkView.MarkKind.Intake; break;
                    case SnowNodeKind.Outlet: kind = SnowNetworkView.MarkKind.Outlet; break;
                    case SnowNodeKind.Pump:
                        kind = SnowNetworkView.MarkKind.Pump;
                        dir = PumpDirection(net, n);
                        break;
                    case SnowNodeKind.House: continue;   // drawn as its house
                    default:
                        // A junction where only two pipes meet end to end is just a bend in the line: no ring.
                        if (!n.IsTap && ends.TryGetValue(n.Id, out int meet) && meet == 2) continue;
                        kind = SnowNetworkView.MarkKind.Junction;
                        break;
                }
                marks.Add(new SnowNetworkView.Mark { Id = n.Id.Value, Kind = kind, At = SnowOnGround(n.At), Dir = dir });
            }
            foreach (var gun in net.Guns)
            {
                var hydrant = gun.Hydrant != SnowId.None ? net.FindNode(gun.Hydrant) : null;
                var look = SnowNetworkView.GunLook.Idle;
                int gi = sol != null ? sol.GunIndex(gun.Id) : -1;
                if (gi >= 0)
                {
                    var st = sol.GunStates[gi];
                    look = st == GunState.Running || st == GunState.RunningWarm ? SnowNetworkView.GunLook.Running
                         : st == GunState.ShortOfPressure || st == GunState.ShortOfAir || (st == GunState.NoWater || st == GunState.SourceLow) && gun.Override == GunOverride.On ? SnowNetworkView.GunLook.Short
                         : SnowNetworkView.GunLook.Idle;
                }
                marks.Add(new SnowNetworkView.Mark
                {
                    Id = gun.Id.Value, Kind = SnowNetworkView.MarkKind.Gun, At = SnowOnGround(gun.At),
                    Hooked = hydrant != null, Hydrant = hydrant != null ? SnowOnGround(hydrant.At) : default, Look = look,
                });
            }
            // BB131 (HY-06 v3): each booster's one-way valves, where the compile put them. A click on one opens its booster.
            if (sol != null)
                foreach (var v in SnowPumps.OneWays(net, sol.Graph))
                {
                    var d = new Vector2(v.Toward.X - v.At.X, v.Toward.Y - v.At.Y);
                    marks.Add(new SnowNetworkView.Mark
                    {
                        Id = v.Pump.Value, Kind = SnowNetworkView.MarkKind.OneWay, At = SnowOnGround(v.At),
                        Dir = d.sqrMagnitude > 0 ? d.normalized : Vector2.up,
                    });
                }
            _snowView.Set(pipes, marks.ToArray());
        }

        /// <summary>
        /// BB123 part 2: at each of <paramref name="atMm"/> along a pipe, the flow along its route (gpm, negative against it) and,
        /// when <paramref name="loss"/> is given, the friction loss there (psi per 1,000 ft, raised to High for water faster than
        /// 15 ft/s), from the solve's stretch there; NaN where no water reaches (no solve, no stretch, or neither end known).
        /// </summary>
        static void FlowAlong(SnowSolution sol, SnowPipe pipe, double[] atMm, float[] gpm, float[] loss)
        {
            var stretches = SnowProfile.Stretches(sol, pipe);
            int s = 0;
            for (int k = 0; k < atMm.Length; k++)
            {
                gpm[k] = float.NaN;
                if (loss != null) loss[k] = float.NaN;
                if (stretches.Count == 0) continue;
                // the points run along the route, and so do the stretches
                while (s + 1 < stretches.Count && atMm[k] > stretches[s].ToMm) s++;
                var st = stretches[s];
                if (double.IsNaN(st.FromPsi) && double.IsNaN(st.ToPsi)) continue;
                gpm[k] = (float)st.Gpm;
                if (loss != null)
                    loss[k] = Math.Abs(st.Gpm) < SnowMapColours.NoFlowGpm ? 0
                        : SnowMapColours.Loss(st.LengthFt > 0 ? (float)(st.FrictionPsi / st.LengthFt * 1000) : 0, (float)st.VelocityFtS);
            }
        }

        /// <summary>The way an inline pump pushes, on the ground: along its pipe's route, or against it.</summary>
        static Vector2 PumpDirection(SnowNetwork net, SnowNode pump)
        {
            var host = net.FindPipe(pump.Host);
            if (host == null || host.Route.Count < 2) return Vector2.up;
            var on = SnowGeometry.Project(host.Route, pump.At);
            var a = host.Route[on.Segment];
            var b = host.Route[Math.Min(on.Segment + 1, host.Route.Count - 1)];
            var d = new Vector2(b.X - a.X, b.Y - a.Y).normalized;
            return pump.Forward ? d : -d;
        }

        Vector3 SnowOnGround(PointMm p)
        {
            // Task 4.16 round 2: the real ground, where the pipe is buried (the line shows through the snow), not the snow's top.
            float x = (float)p.XMetres, z = (float)p.YMetres;
            var v = new Vector3(x, _resort.Surface.HeightAt(x, z), z);
            if (float.IsNaN(v.y)) v.y = 0;
            v.y += 0.3f;
            return v;
        }

        void DisposeSnowView()
        {
            _snowView?.Dispose();
            _snowView = null;
            _snowViewNet = null;
            _snowViewSol = null;
            _snowLabelsNodes = _snowLabelsPipes = _snowLabelsHouses = null;
            _snowLabelsSol = null;
            _snowPipeLines.Clear();
            _snowLabelSpots.Clear();
            _snowLabels?.SetLabels(_snowLabelSpots);
        }
    }
}
