using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;

namespace MountainPlanner.Domain.Snowmaking
{
    /// <summary>What keeps a pump under its setpoint in an answer (HY-07 v3).</summary>
    public enum PumpHeld : byte
    {
        /// <summary>Nothing: it adds its setpoint.</summary>
        Nothing,
        /// <summary>The pipe limit (HY-07): it adds what the limit leaves above its inlet.</summary>
        PipeLimit,
        /// <summary>Its power (HY-05): more water than its horsepower can lift by its setpoint.</summary>
        Power,
        Off,
        /// <summary>No water reaches its inlet.</summary>
        NoWater,
        /// <summary>Water reaches its outlet and not its inlet: it faces the wrong way.</summary>
        FacesAway,
        /// <summary>The water past it stands higher than it can push.</summary>
        NoForwardFlow,
    }

    /// <summary>One pump's figures in an answer, as its card and the booster tool read them (BB132).</summary>
    public readonly struct PumpReading
    {
        /// <summary>Both its ends have a pressure.</summary>
        public readonly bool Known;
        /// <summary>Pressure at grade at its inlet and outlet, psi (0 where unknown).</summary>
        public readonly double InPsi, OutPsi;
        /// <summary>Water through it, gpm (never negative).</summary>
        public readonly double Gpm;
        public readonly int SetPsi;
        public readonly PumpHeld Held;

        public PumpReading(bool known, double inPsi, double outPsi, double gpm, int setPsi, PumpHeld held)
        {
            Known = known; InPsi = inPsi; OutPsi = outPsi; Gpm = gpm; SetPsi = setPsi; Held = held;
        }

        public double AddsPsi => Known ? Math.Max(0, OutPsi - InPsi) : 0;
        /// <summary>It runs and adds less than its setpoint by more than a rounding.</summary>
        public bool Short => Known && (Held == PumpHeld.PipeLimit || Held == PumpHeld.Power) && SetPsi - AddsPsi > ShortByPsi;
        public const double ShortByPsi = 2;
    }

    /// <summary>
    /// One of a booster's one-way valves (HY-06 v3), placed on the design: on <see cref="Pipe"/> at <see cref="At"/>,
    /// letting water towards <see cref="Toward"/> only, for the pump <see cref="Pump"/>.
    /// </summary>
    public readonly struct OneWayValve
    {
        public readonly SnowId Pipe, Pump;
        public readonly PointMm At, Toward;
        public readonly int Link;

        public OneWayValve(SnowId pipe, SnowId pump, PointMm at, PointMm toward, int link)
        {
            Pipe = pipe; Pump = pump; At = at; Toward = toward; Link = link;
        }
    }

    /// <summary>What the screen reads about pumps from a compiled network and its answer. Made on request, never a frame.</summary>
    public static class SnowPumps
    {
        /// <summary>The most water a pump holds its setpoint for, gpm (HY-05: past it its power runs out and it adds less).</summary>
        public static double HoldsGpm(PumpSpec p) =>
            p.BoostPsi <= 0 ? 0 : 3960.0 * p.Hp * p.EfficiencyPermille / 1000.0 / (p.BoostPsi * HydraulicGraph.FtPerPsi);

        /// <summary>The pump link of a pump or pump-house node, or −1.</summary>
        public static int LinkOf(HydraulicGraph g, SnowId pump)
        {
            if (g == null) return -1;
            for (int k = 0; k < g.LinkCount; k++) if (g.LinkKind[k] == HLinkKind.Pump && g.LinkDesign[k] == pump) return k;
            return -1;
        }

        public static PumpReading Read(SnowSolution sol, int link)
        {
            if (sol == null || !sol.Solved || link < 0) return default;
            var g = sol.Graph;
            int a = g.A[link], b = g.B[link];
            var spec = g.Pump[link];
            bool known = sol.Known[a] && sol.Known[b];
            PumpHeld held;
            if (!spec.On) held = PumpHeld.Off;
            else if (!sol.Known[a]) held = sol.Known[b] ? PumpHeld.FacesAway : PumpHeld.NoWater;
            else
                switch (sol.PumpStates[link])
                {
                    case PumpState.Throttled: held = PumpHeld.PipeLimit; break;
                    case PumpState.PowerLimited: held = PumpHeld.Power; break;
                    case PumpState.NoForwardFlow: held = PumpHeld.NoForwardFlow; break;
                    default: held = PumpHeld.Nothing; break;
                }
            return new PumpReading(known, known ? sol.GradePsi[a] : 0, known ? sol.GradePsi[b] : 0, Math.Max(0, sol.LinkGpm[link]), spec.BoostPsi, held);
        }

        /// <summary>
        /// The one-way valves of <paramref name="pump"/> (of every pump when it is <see cref="SnowId.None"/>), each at the
        /// middle of its stretch of pipe, in link order. A valve of a switched-off pump is listed too: it works as plain
        /// pipe until the pump runs.
        /// </summary>
        public static List<OneWayValve> OneWays(SnowNetwork net, HydraulicGraph g, SnowId pump = default)
        {
            var list = new List<OneWayValve>();
            if (net == null || g == null || g.OneWayCount == 0) return list;
            for (int k = 0; k < g.LinkCount; k++)
            {
                if (g.OneWay[k] == 0 || g.OneWayPump[k] < 0) continue;
                var of = g.LinkDesign[g.OneWayPump[k]];
                if (pump != SnowId.None && of != pump) continue;
                var pipe = net.FindPipe(g.LinkDesign[k]);
                int from = g.OneWay[k] > 0 ? g.A[k] : g.B[k], to = g.OneWay[k] > 0 ? g.B[k] : g.A[k];
                PointMm at, toward = g.At[to];
                if (pipe != null && pipe.Route.Count >= 2)
                {
                    double ca = SnowGeometry.Project(pipe.Route, g.At[from]).ChainageMm, cb = SnowGeometry.Project(pipe.Route, g.At[to]).ChainageMm;
                    at = SnowGeometry.At(pipe.Route, (ca + cb) / 2);
                    // A step along the route its way, so a mark turns with the pipe and not with a far-off end.
                    toward = SnowGeometry.At(pipe.Route, (ca + cb) / 2 + Math.Sign(cb - ca) * Math.Min(Math.Abs(cb - ca) / 2, 1000));
                }
                else at = new PointMm((int)(((long)g.At[from].X + g.At[to].X) / 2), (int)(((long)g.At[from].Y + g.At[to].Y) / 2));
                list.Add(new OneWayValve(g.LinkDesign[k], of, at, toward, k));
            }
            return list;
        }
    }
}
