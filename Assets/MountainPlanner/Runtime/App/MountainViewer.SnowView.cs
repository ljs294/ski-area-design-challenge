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
    /// Task 4.15: the snowmaking network on the map (<see cref="SnowNetworkView"/>), shown with the Snowmaking map layer or the
    /// Pipe pressure info layer. It draws the design's network at once and colours it from the game's last solve (the
    /// "every gun" check's while the Check tool has it on), greyed while a newer edit is still being solved. Rebuilt only when
    /// the network, the solve, the layers or the ground move (at most a few times a second), never per frame.
    /// </summary>
    public sealed partial class MountainViewer
    {
        SnowNetworkView _snowView;
        SnowNetwork _snowViewNet;
        SnowSolution _snowViewSol;
        bool _snowViewPressure;
        object _snowViewGround;
        const int ProfileStepMm = 10_000;

        void TickSnowView(Camera cam)
        {
            if (_resort == null || _layers == null) return;
            var net = Design?.Document?.Snow;
            bool any = net != null && !net.IsEmpty;
            bool pressure = _layers.Info == MapLayers.InfoView.Pressure;
            // Task 4.16 commit 3 (owner 2026-12-06): the buried network is its own map layer, Snow pipes (off by default), and
            // shows anyway while a snowmaking tool is in hand or with the Pipe pressure layer; the guns are models and icons.
            bool shown = any && (_layers.SnowPipesOn || pressure || SnowToolInHand);
            if (!shown)
            {
                if (_snowView != null) _snowView.Visible = false;
                _snowLabels?.Update(cam, _resort.Surface, false);
                return;
            }
            _snowView ??= new SnowNetworkView(_resort.Root.transform) { Sight = SnowLineHidden };
            _snowView.Visible = true;
            var s = _simNow;
            var sol = s?.SnowCheck ?? s?.Snowmaking;
            // A solve of another network (an edit still on its way) colours nothing: the shape shows greyed.
            if (sol != null && (_snowNetBuilt == null || !ReferenceEquals(sol.Graph, _snowNetBuilt.Graph))) sol = null;
            bool stale = _snowCompile != null || !_simSnowNetSent || (s?.SnowSolvePending ?? false) || (sol == null && pressure);
            _snowView.Stale = stale && pressure;
            _snowView.Pressure = pressure;
            var ground = _snowService?.Ground;
            if (!ReferenceEquals(net, _snowViewNet) || !ReferenceEquals(sol, _snowViewSol) || pressure != _snowViewPressure || !ReferenceEquals(ground, _snowViewGround))
            {
                // Keep the last colours until the new solve lands, so an edit greys the map instead of blanking it.
                if (sol != null || !ReferenceEquals(net, _snowViewNet)) BuildSnowView(net, sol ?? (ReferenceEquals(net, _snowViewNet) ? _snowViewSol : null), ground);
                _snowViewNet = net;
                if (sol != null) _snowViewSol = sol;
                _snowViewPressure = pressure;
                _snowViewGround = ground;
            }
            _snowView.Follow(cam);
            if (!ReferenceEquals(net, _snowLabelsFor)) BuildSnowLabels(net);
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
                    || id == MountainPlanner.UI.Tools.CheckNetworkTool.ToolId;
            }
        }

        LandmarkLabelOverlay _snowLabels;
        SnowNetwork _snowLabelsFor;
        readonly List<(string Name, MapLabelSpot[] Spots)> _snowLabelSpots = new List<(string, MapLabelSpot[])>();

        /// <summary>
        /// The network's names on the map (plan: P#/J#/H#), with the other sets' and never over them: pump houses first, then
        /// each water line along its middle, then the inline pumps, the junctions and the hydrants, so a crowded view keeps
        /// the names that matter and drops the hydrants'. Rebuilt when the network changes, never per frame.
        /// </summary>
        void BuildSnowLabels(SnowNetwork net)
        {
            _snowLabelsFor = net;
            if (Hud == null) return;
            _snowLabelSpots.Clear();
            Vector3 Up(PointMm p, float up) { var v = SnowOnGround(p); v.y += up; return v; }
            foreach (var h in net.Houses) _snowLabelSpots.Add((h.Name, new[] { MapLabelSpot.Upright(Up(h.Centre, 8)) }));
            foreach (var p in net.Pipes)
            {
                double len = SnowGeometry.Length(p.Route);
                if (len < 60_000 || string.IsNullOrEmpty(p.Name)) continue;   // under about 200 ft: its ends' names say enough
                double mid = len / 2, half = System.Math.Min(20_000, len / 4);
                _snowLabelSpots.Add((p.Name, new[] { new MapLabelSpot(Up(SnowGeometry.At(p.Route, mid), 2), Up(SnowGeometry.At(p.Route, mid - half), 2), Up(SnowGeometry.At(p.Route, mid + half), 2)) }));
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
                    _snowLabelSpots.Add((MountainPlanner.UI.Tools.SnowSnap.Label(net, n), new[] { MapLabelSpot.Upright(Up(n.At, 3)) }));
                }
            _snowLabels ??= new LandmarkLabelOverlay(Hud.ContourLabelLayer, _labelPlacement, LabelPlacement.Snowmaking,
                                                     nudges: new[] { Vector2.zero, new Vector2(0, -18), new Vector2(0, 18) });
            _snowLabels.SetLabels(_snowLabelSpots);
        }

        readonly List<double> _profileAt = new List<double>();

        /// <summary>Whether the ground hides a point of the network (resort metres) from the eye: the map names' own test
        /// (<see cref="UI.LabelSight"/>), to a point 3 m over the snow lying there, so a pipe under a whale still shows.</summary>
        bool SnowLineHidden(Vector3 eye, Vector3 at)
        {
            if (_resort == null) return false;
            var s = _resort.Surface;
            float top = World.TerrainSurfaces.SurfaceAt(s, at.x, at.z);
            at.y = (float.IsNaN(top) ? at.y : Mathf.Max(at.y, top)) + 3f;
            return UI.LabelSight.Hidden(_resort.Root.transform.InverseTransformPoint(eye), at, s);
        }

        void BuildSnowView(SnowNetwork net, SnowSolution sol, IGroundHeights ground)
        {
            var pipes = new SnowNetworkView.Pipe[net.Pipes.Count];
            for (int i = 0; i < pipes.Length; i++)
            {
                var p = net.Pipes[i];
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
                var pts = new Vector3[_profileAt.Count];
                for (int k = 0; k < pts.Length; k++) pts[k] = SnowOnGround(SnowGeometry.At(p.Route, _profileAt[k]));
                var psi = new float[pts.Length];
                if (sol != null && ground != null) SnowProfile.PressureAlong(sol, p, ground, _profileAt, psi);
                else for (int k = 0; k < psi.Length; k++) psi[k] = float.NaN;
                pipes[i] = new SnowNetworkView.Pipe { Id = p.Id.Value, Points = pts, Psi = psi, DiameterIn = p.DiameterIn };
            }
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
            _snowView.Set(pipes, marks.ToArray());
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
            _snowLabelsFor = null;
            _snowLabelSpots.Clear();
            _snowLabels?.SetLabels(_snowLabelSpots);
        }
    }
}
