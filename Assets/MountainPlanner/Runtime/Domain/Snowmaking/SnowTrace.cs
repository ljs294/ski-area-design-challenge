using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;

namespace MountainPlanner.Domain.Snowmaking
{
    /// <summary>
    /// Bug Bash 2 BB123 (owner 2026-12-16: "it is very hard to see in game where water resources are actually going. The pipe
    /// pressure gradiants are also confusing"): why a place has the pressure it has. From a node of one solve, the way its
    /// water comes: at each node back along the link bringing the most water in; where nothing moves, along the open way
    /// that is nearest water (<see cref="HydraulicGraph.FromWaterFt"/>; a pump, intake or outlet only the way it passes
    /// water). A way back to a node already passed is not taken, and a dead end is backed out of (BB129: water a booster
    /// pushes round a loop). It ends at the pump house that feeds it (or the water itself, for a line fed by gravity).
    /// <para>What it adds up, in psi, exactly as the solve has it (each step is the head across that link):
    /// <c>Here = Source + pumps − climb − friction</c>. The source is what its pump house holds at its discharge; the climb
    /// is from that discharge's ground to the node's; friction is by line, source first.</para>
    /// Read-only over the solve; made when a card opens, never per frame.
    /// </summary>
    public sealed class SnowTrace
    {
        /// <summary>The walk got back to a source (false: the node has no pressure, or the way is cut).</summary>
        public bool Reached { get; private set; }
        /// <summary>The pump house (or intake) the water starts from, as the design names it.</summary>
        public SnowId Source { get; private set; }
        /// <summary>What the source holds where the walk ends, psi at grade.</summary>
        public double SourcePsi { get; private set; }
        /// <summary>From the source's discharge up to the node, ft (negative: the node is lower).</summary>
        public double ClimbFt { get; private set; }
        /// <summary>The friction on the way, psi (positive).</summary>
        public double FrictionPsi { get; private set; }
        /// <summary>The node's own pressure at grade.</summary>
        public double HerePsi { get; private set; }
        /// <summary>The inline pumps on the way and what each adds, source first.</summary>
        public readonly List<(SnowId Pump, double Psi)> Pumps = new List<(SnowId, double)>();
        /// <summary>The friction by line, source first.</summary>
        public readonly List<(SnowId Pipe, double Psi)> Friction = new List<(SnowId, double)>();
        /// <summary>The lines on the way, source first (for the map).</summary>
        public readonly List<SnowId> Pipes = new List<SnowId>();
        /// <summary>The graph node where the walk ended (the source's side when reached; the furthest it got when not).</summary>
        public int EndNode { get; private set; } = -1;

        public double ClimbPsi => ClimbFt / HydraulicGraph.FtPerPsi;
        /// <summary>Source + pumps − climb − friction: the node's pressure again.</summary>
        public double SumPsi
        {
            get
            {
                double s = SourcePsi - ClimbPsi - FrictionPsi;
                foreach (var p in Pumps) s += p.Psi;
                return s;
            }
        }

        /// <summary>The way to <paramref name="node"/> (a graph node of <paramref name="sol"/>'s network).</summary>
        public static SnowTrace To(SnowSolution sol, int node)
        {
            var t = new SnowTrace();
            if (sol == null || !sol.Solved) return t;
            var g = sol.Graph;
            if (node < 0 || node >= g.NodeCount || !sol.Known[node]) return t;
            t.HerePsi = sol.GradePsi[node];
            t.EndNode = node;
            // A walk back from the node with backing up (BB129): at each node the ways in, best first; a way to a node
            // already on the walk or passed is not taken, and a node with no way left is backed out of. Water circling a
            // loop (a booster on it) is then left for the way into the loop.
            var seen = new bool[g.NodeCount];
            var path = new List<(int At, List<(int Link, int From)> Ways, int Next)>();
            seen[node] = true;
            path.Add((node, Ways(sol, node), 0));
            int endLink = -1, deepest = 0;
            while (path.Count > 0)
            {
                var top = path[path.Count - 1];
                if (top.Next >= top.Ways.Count) { path.RemoveAt(path.Count - 1); continue; }
                var (k, from) = top.Ways[top.Next];
                path[path.Count - 1] = (top.At, top.Ways, top.Next + 1);
                if (seen[from]) continue;
                bool known = sol.Known[from] && g.Kind[from] != HNodeKind.Water;
                if (g.LinkKind[k] == HLinkKind.Pipe) { if (!known) continue; }
                else if (!known || g.Kind[top.At] == HNodeKind.HouseDischarge) { endLink = k; break; }
                seen[from] = true;
                path.Add((from, Ways(sol, from), 0));
                if (path.Count > deepest) { deepest = path.Count; t.EndNode = from; }
            }
            if (endLink < 0) return t;
            // The sums along the walk, node first (each step is the head across that link, as the solve has it).
            for (int i = 0; i < path.Count; i++)
            {
                int at = path[i].At;
                if (i == path.Count - 1)
                {
                    t.Reached = true;
                    t.EndNode = at;
                    t.Source = g.LinkDesign[endLink];
                    t.SourcePsi = sol.GradePsi[at];
                    t.ClimbFt = g.GradeFt[node] - g.GradeFt[at];
                    break;
                }
                int link = path[i].Ways[path[i].Next - 1].Link, from = path[i + 1].At;
                if (g.LinkKind[link] == HLinkKind.Pipe)
                {
                    double f = (Head(sol, from) - Head(sol, at)) / HydraulicGraph.FtPerPsi;
                    var id = g.LinkDesign[link];
                    int last = t.Friction.Count - 1;
                    if (last >= 0 && t.Friction[last].Pipe == id) t.Friction[last] = (id, t.Friction[last].Psi + f);
                    else { t.Friction.Add((id, f)); t.Pipes.Add(id); }
                    t.FrictionPsi += f;
                }
                else t.Pumps.Add((g.LinkDesign[link], (Head(sol, at) - Head(sol, from)) / HydraulicGraph.FtPerPsi));
            }
            t.Pumps.Reverse();
            t.Friction.Reverse();
            t.Pipes.Reverse();
            return t;
        }

        /// <summary>
        /// The ways water can come into <paramref name="at"/>, best first: the links bringing water in, most first; then the
        /// open ways with nothing coming in, nearest water first (a pump or intake only from its inlet side, never an outlet,
        /// never a pipe carrying water away).
        /// </summary>
        static List<(int Link, int From)> Ways(SnowSolution sol, int at)
        {
            var g = sol.Graph;
            var flowing = new List<(double Gpm, int Link, int From)>();
            var still = new List<(double Ft, bool Pipe, int Link, int From)>();
            for (int k = 0; k < g.LinkCount; k++)
            {
                int other;
                double into;
                if (g.B[k] == at) { other = g.A[k]; into = sol.LinkGpm[k]; }
                else if (g.A[k] == at) { other = g.B[k]; into = -sol.LinkGpm[k]; }
                else continue;
                if (into > 0.5) { flowing.Add((into, k, other)); continue; }   // gpm: less than this is no flow
                if (into < -0.5) continue;
                // A one-way valve that is shut is no way in: the pressures either side of it are not one water's (HY-06 v3).
                if (g.OneWay[k] != 0 && sol.LinkShut[k]) continue;
                // A pump or an intake passes water from A to B only; an outlet never brings any.
                if (g.LinkKind[k] == HLinkKind.Outlet || (g.LinkKind[k] != HLinkKind.Pipe && g.B[k] != at)) continue;
                still.Add((Finite(g.FromWaterFt[other]), g.LinkKind[k] == HLinkKind.Pipe, k, other));
            }
            flowing.Sort((x, y) => x.Gpm != y.Gpm ? y.Gpm.CompareTo(x.Gpm) : x.Link.CompareTo(y.Link));
            // A pump or intake has no length: on a tie its far side is the way.
            still.Sort((x, y) => x.Ft != y.Ft ? x.Ft.CompareTo(y.Ft) : x.Pipe != y.Pipe ? (x.Pipe ? 1 : -1) : x.Link.CompareTo(y.Link));
            var ways = new List<(int, int)>(flowing.Count + still.Count);
            foreach (var w in flowing) ways.Add((w.Link, w.From));
            foreach (var w in still) ways.Add((w.Link, w.From));
            return ways;
        }

        static double Head(SnowSolution sol, int node) => sol.Graph.GradeFt[node] + sol.GradePsi[node] * HydraulicGraph.FtPerPsi;
        static double Finite(double d) => double.IsNaN(d) || double.IsInfinity(d) ? double.MaxValue : d;
    }
}
