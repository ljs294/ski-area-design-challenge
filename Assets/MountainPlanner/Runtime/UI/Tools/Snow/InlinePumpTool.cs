using System;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Design;
using UnityEngine;

namespace MountainPlanner.UI.Tools
{
    /// <summary>
    /// Task 4.15's Inline pump tool (I; HY-05 v2; the approved mockup's snowpump): click a water line to put a 250 hp booster
    /// on it, adding 300 psi. It pushes away from the nearest pump house by default (<see cref="SnowRoutes.AwayFromSource"/>),
    /// shown as an arrow; Enter flips it before you click. Each click is its own command (one undo step).
    /// <para>
    /// BB132 (2026-12-16): the message says what a booster at the spot under the pointer would add ("Adds 300 psi here",
    /// or "Adds only 200 psi here" with what holds it back), from the network solved with the booster on it.
    /// </para>
    /// </summary>
    public sealed class InlinePumpTool : IDesignTool
    {
        public const string ToolId = "inline-pump";
        const int RingSlot = 0, ArrowSlot = 1;

        ToolContext _ctx;
        bool _flip;
        // Owner 2026-12-16: the horsepower and the direction are chosen before placing. The size stays for the next one.
        int _hp = PumpSpec.Booster.Hp;
        Action<int, string> _setHp;
        Action<int> _setDir;
        SnowSnapHit _hover;
        bool _forward;
        readonly Vector2[] _arrow = new Vector2[5];
        // What a booster at the spot under the pointer would add (BB132), worked out again only when the spot moves on.
        SnowId _givesPipe;
        long _givesAt = -1, _givesRevision = -1;
        bool _givesForward;
        int _givesHp;
        string _gives, _givesShown;

        public string Id => ToolId;
        public string Name => "Inline pump";
        public bool HasWork => false;   // each pump is its own command

        public void Arm(ToolContext context)
        {
            _ctx = context;
            var w = context.Window;
            w.SetName(null);
            w.SetSteps(new[] { "Place" });
            w.SetStep(0);
            w.SetPlanShown(false);
            w.SetCommit(false, false);
            w.SetNext(false, false);
            w.SetHint("Choose its horsepower and which way it pushes, then click a water line to put the booster on it; it is set to add 300 psi. The message says what it adds at the spot under the pointer, and the arrow shows which way it pushes.");
            w.SetKeys((GameAction.ToolNext, "flip"));
            w.SetMessage(null);
            w.RemoveOption("hp");
            w.RemoveOption("dir");
            _setHp = w.AddSlider("hp", "Horsepower", SnowRules.MinBoosterHp, SnowRules.MaxBoosterHp, SnowRules.BoosterHpStep, _hp,
                v => { _hp = v; _setHp(v, Hp(v)); Card(); }, "BB121: more horsepower holds the boost for more water; its card changes it later");
            _setHp(_hp, Hp(_hp));
            _setDir = w.AddSwitch("dir", "Pushes", new[] { "Away from the house", "Towards it" }, _flip ? 1 : 0,
                i => { _flip = i == 1; Card(); }, "HY-05: a booster passes water one way only. Enter flips it too.");
            Card();
        }

        static string Hp(int hp) => hp.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) + " hp";

        /// <summary>The booster the next click places: the chosen horsepower, the standard boost.</summary>
        public PumpSpec Spec => new PumpSpec(_hp, PumpSpec.Booster.EfficiencyPermille, PumpSpec.Booster.BoostPsi, true);

        /// <summary>For tests and captures: the horsepower the next booster gets (a step of the slider).</summary>
        public void SetHp(int hp)
        {
            _hp = Math.Max(SnowRules.MinBoosterHp, Math.Min(SnowRules.MaxBoosterHp, hp / SnowRules.BoosterHpStep * SnowRules.BoosterHpStep));
            _setHp?.Invoke(_hp, Hp(_hp));
            Card();
        }

        public void Tick(in ToolInput input)
        {
            if (input.Pressed(ToolKeys.Next)) { _flip = !_flip; _setDir?.Invoke(_flip ? 1 : 0); Card(); }
            var p = _ctx.Preview;
            if (!input.HasGround || input.OverPanel) { p.Hide(RingSlot); p.Hide(ArrowSlot); return; }
            var net = _ctx.History.Document.Snow;
            _hover = SnowSnap.Pipe(net, input.Point, _ctx.SnapReachMm);
            if (!_hover.Any) { p.Ring(RingSlot, SnowSnap.Xz(input.Point), 4, PreviewInk.Bad); p.Hide(ArrowSlot); return; }
            var pipe = net.FindPipe(_hover.Id);
            var on = SnowGeometry.Project(pipe.Route, _hover.At);
            string problem = SnowSnap.TapProblem(net, pipe, on.ChainageMm);
            _forward = SnowRoutes.AwayFromSource(net, pipe.Id, on.ChainageMm) ^ _flip;
            p.Ring(RingSlot, SnowSnap.Xz(_hover.At), 4, problem == null ? PreviewInk.Ok : PreviewInk.Bad);
            DrawArrow(pipe, on);
            string gives = problem == null ? GivesHere(pipe, (long)on.ChainageMm) : null;
            if (!input.Click)
            {
                // Only when it changes: a refused click's reason stays up until the pointer moves on to another answer.
                if (gives != _givesShown) { _ctx.Window.SetMessage(gives, false); _givesShown = gives; }
                return;
            }
            if (problem != null) { _ctx.Window.SetMessage(problem, true); return; }
            var r = _ctx.Submit?.Invoke(new AddSnowTap(_ctx.History.Revision, SnowNodeKind.Pump, pipe.Id, _hover.At, _forward, Spec), null);
            if (r != null && !r.Accepted) { _ctx.Window.SetMessage(r.Reason, true); return; }
            _ctx.Window.SetMessage(null);
            _ctx.Notice?.Invoke("Booster placed on " + SnowSnap.Name(pipe));
            _flip = false;
            _setDir?.Invoke(0);
            _givesRevision = -1;
            _givesShown = null;
            Card();
        }

        /// <summary>
        /// BB132: what a booster here would add, before it is placed. The network is built and solved with the booster on
        /// it (the guns as they are set) and the new pump read; the answer holds for 10 m of line, a direction and a design.
        /// </summary>
        string GivesHere(SnowPipe pipe, long chainageMm)
        {
            long at = chainageMm / 10_000;
            long revision = _ctx.History.Revision;
            if (pipe.Id == _givesPipe && at == _givesAt && _forward == _givesForward && _hp == _givesHp && revision == _givesRevision) return _gives;
            _givesPipe = pipe.Id; _givesAt = at; _givesForward = _forward; _givesHp = _hp; _givesRevision = revision;
            _gives = null;
            var service = _ctx.Snow?.Invoke();
            if (service == null) return null;
            var doc = _ctx.History.Document;
            var tried = new AddSnowTap(revision, SnowNodeKind.Pump, pipe.Id, _hover.At, _forward, Spec).Apply(doc);
            if (!tried.Accepted) return null;
            var draft = tried.Document.Snow;
            SnowNode added = null;
            foreach (var n in draft.Nodes)
                if (n.Kind == SnowNodeKind.Pump && doc.Snow.FindNode(n.Id) == null) { added = n; break; }
            if (added == null) return null;
            var graph = service.Compile(draft);
            bool loop = false;
            foreach (var d in graph.Diagnostics) if (d.Code == 24 && d.On == added.Id) loop = true;
            var sol = service.Solve(graph, false);
            _gives = Gives(SnowPumps.Read(sol, SnowPumps.LinkOf(graph, added.Id)), sol.PipeLimitPsi, loop);
            return _gives;
        }

        /// <summary>
        /// The tool's line for a spot: what a booster there adds and, when that is under its setpoint, what holds it back
        /// (null: nothing to say, the solve gave no figures). <paramref name="loop"/>: no one-way valve could be placed for
        /// it (HY-09 24), so its water runs round to its own inlet.
        /// </summary>
        public static string Gives(PumpReading r, double pipeLimitPsi, bool loop)
        {
            switch (r.Held)
            {
                case PumpHeld.NoWater: return "No water reaches this spot: a booster here adds nothing.";
                case PumpHeld.FacesAway: return "A booster here faces away from the water: Enter flips it.";
                case PumpHeld.NoForwardFlow: return "A booster here can't push: the water past it stands higher.";
            }
            if (!r.Known) return null;
            string adds = SnowSnap.Psi(r.AddsPsi);
            if (loop) return $"Adds only {adds} here: its water runs round a loop back to its own inlet.";
            if (r.Short && r.Held == PumpHeld.PipeLimit)
                return $"Adds only {adds} here: the line already carries {SnowSnap.Psi(r.InPsi)} and the pipe limit is {SnowSnap.Psi(pipeLimitPsi)}.";
            if (r.Short) return $"Adds only {adds} here: it is at its power limit with the guns that are running.";
            return $"Adds {adds} here: {SnowSnap.Psi(r.InPsi)} in, {SnowSnap.Psi(r.OutPsi)} out.";
        }

        void DrawArrow(SnowPipe pipe, SnowGeometry.OnRoute on)
        {
            var a = pipe.Route[on.Segment];
            var b = pipe.Route[Math.Min(on.Segment + 1, pipe.Route.Count - 1)];
            var d = new Vector2(b.X - a.X, b.Y - a.Y).normalized * (_forward ? 1 : -1);
            var s = new Vector2(d.y, -d.x);
            var c = SnowSnap.Xz(on.Point);
            float len = 14f;   // metres: readable from the usual building height
            _arrow[0] = c - d * len;
            _arrow[1] = c + d * len;
            _arrow[2] = c + d * len * 0.45f + s * len * 0.4f;
            _arrow[3] = c + d * len;
            _arrow[4] = c + d * len * 0.45f - s * len * 0.4f;
            _ctx.Preview.Line(ArrowSlot, _arrow, 5, PreviewInk.Snap);
        }

        void Card()
        {
            var spec = Spec;
            var r = new ReviewModel();
            r.Add("Pump", $"{spec.Hp:N0} hp at {spec.EfficiencyPermille / 10}% · adds {spec.BoostPsi} psi", "HY-05 v2: it holds its boost up to its power; its card sets the boost and the horsepower");
            r.Add("Holds it to", ToolFormat.Gpm(SnowPumps.HoldsGpm(spec)), "BB121: past this much water its power runs out and it adds less");
            r.Add("Direction", _flip ? "towards the pump house (flipped)" : "away from the pump house", "Enter flips it");
            r.Add("Check valve", "water passes one way only, also when it's off", "plan Q2");
            r.Add("One-way valves", "placed by themselves where its water could run back to its inlet", "HY-06 v3: marked on the lines, listed on its card");
            r.Ready(false, false);
            _ctx.Window.ShowReview(r);
        }

        public ToolBackOut Escape() => ToolBackOut.Close;
        public DesignCommand Commit(WorkStage stage, long baseRevision) => null;   // each click submits
        public void Committed(CommandResult result) { }

        public void Disarm()
        {
            if (_ctx == null) return;
            _ctx.Window.RemoveOption("hp");
            _ctx.Window.RemoveOption("dir");
            _setHp = null; _setDir = null;
            _ctx.Preview.Clear();
            _ctx = null;
        }

        public bool Forward => _forward;
        /// <summary>The message on show for the spot under the pointer (null: none), for a picture run's log.</summary>
        public string Message => _givesShown;
    }
}
