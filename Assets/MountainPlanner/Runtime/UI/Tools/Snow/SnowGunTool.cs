using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation;
using MountainPlanner.Simulation;
using MountainPlanner.Presentation.Design;
using MountainPlanner.Presentation.Lifts;
using UnityEngine;

namespace MountainPlanner.UI.Tools
{
    /// <summary>
    /// Task 4.15's Snow gun tool (G; SG-01…04, SM-02; the approved mockup's snowgun and snowlasso), three ways:
    /// - **Place.** Each click puts a gun of the chosen model (SLE stick 10, 20 or 30 ft, or the SLE ground gun) and hooks
    ///   its 50 ft hose to the nearest free hydrant: a dashed line to it as you aim, or a red ring when none is in reach (it
    ///   is built unhooked, and the Check tool lists it).
    ///   With "Add hydrant" ticked (Bug Bash 2, owner 2026-12-15) a gun with none in reach brings its own: a new hydrant on
    ///   the nearest water line its hose reaches, in the same undo step. Holding the button and dragging past free hydrants
    ///   sweeps a gun onto each, on the side the pointer passed; the release is one undo step.
    /// - **Fill hydrants.** Click a water line: a gun beside every free hydrant on it, on the pointer's side, aimed away from the line.
    /// - **Select.** Drag a lasso round guns, then set them Auto, On or Off together (one undo step).
    /// - **Hydrant.** Click a water line to put a hydrant there; with a model picked under "Gun" (None by default) each new
    ///   hydrant comes with that gun beside it on the pointer's side.
    /// - **Move** (from a gun's card, as a building's Move, BP-09): the gun rides the pointer; a click stands it there and
    ///   hooks it to the nearest free hydrant in reach, its own included.
    /// New guns are set Auto by default (task 4.16 commit 3): they run by their trail's snowmaking schedule; On runs whenever it's cold enough.
    /// </summary>
    public sealed class SnowGunTool : IDesignTool
    {
        public const string ToolId = "gun";
        const int RingSlot = 0, HoseSlot = 1, LassoSlot = 2, PickSlots = 10, MaxPicks = 400;
        /// <summary>Task 4.16 round 2: the landing-patch outlines of the guns in hand, and how many show as models at most.</summary>
        const int OutlineSlots = PickSlots + MaxPicks + 10, MaxGhosts = 40, OutlinePoints = 24;
        internal const int FillOffsetMm = 3_048;   // 10 ft off the line
        static readonly string[] Models = { "10 ft", "20 ft", "30 ft", "Ground", "Fan", "Fan tower" };   // GunModel's order
        static readonly string[] Modes = { "Place", "Fill hydrants", "Select", "Hydrant" };
        static readonly string[] NewModes = { "Auto", "On" };   // commit 3: Auto first, the default
        internal static readonly string[] HydrantGuns = { "None", "10 ft", "20 ft", "30 ft", "Ground", "Fan", "Fan tower" };   // None, then GunModel's order
        const int HydrantMode = 3;
        /// <summary>A held press becomes a drag once the pointer has moved this far on screen (the area picker's map uses the same).</summary>
        const float DragPixels = 4;

        ToolContext _ctx;
        GunModel _model = GunModel.Stick20;
        int _mode;
        GunOverride _newOverride = GunOverride.Auto;
        Action<int> _setModel, _setMode, _setNew;
        /// <summary>Place's "Add hydrant" (off by default): a gun with no free hydrant in reach brings a new one.</summary>
        bool _addHydrant;
        Action<bool> _setAddHydrant;
        /// <summary>Do: Hydrant's "Gun": 0 none (the default), else a <see cref="GunModel"/> + 1 that each new hydrant gets.</summary>
        int _hydrantGun;
        ToolDropdown _hydrantGunMenu;
        /// <summary>A held press in Place (the gun goes in on its release), whether it has become a drag, the pointer's last
        /// point, the hydrants the drag has swept so far and the guns they get on release.</summary>
        bool _pressed, _dragging;
        Vector2 _pressScreen;
        PointMm _sweepFrom;
        readonly HashSet<SnowId> _swept = new HashSet<SnowId>();
        readonly List<PointMm> _sweepPoints = new List<PointMm>();
        readonly List<int> _sweepAims = new List<int>();
        /// <summary>The gun picked up from its card (Move), none otherwise; and whether it has been set down (the app then closes the tool).</summary>
        SnowId _moving;
        bool _moved;
        readonly List<Vector2> _lasso = new List<Vector2>();
        readonly List<SnowId> _picked = new List<SnowId>();
        Vector2[] _xz = new Vector2[256];
        readonly Vector2[] _two = new Vector2[2];
        readonly Vector2[] _outline = new Vector2[OutlinePoints];
        readonly List<PointMm> _fillPoints = new List<PointMm>();
        readonly List<int> _fillAims = new List<int>();
        int _ghostsShown;
        /// <summary>Task 4.16 (owner 2026-12-02: "rotate placing guns like buildings"): the turn the player has given the guns in
        /// hand, centidegrees clockwise from the aim each would get across its line (Ctrl+wheel 15°, Ctrl+Shift+wheel 1°, the
        /// turn keys 5° or 45°, as BP-03 turns a building). It holds while the tool is armed.</summary>
        int _turnCentideg;
        float _wheel;

        public string Id => ToolId;
        public string Name => "Snow gun";
        public bool HasWork => false;   // each click is its own command

        public void Arm(ToolContext context)
        {
            _ctx = context;
            var w = context.Window;
            w.SetName(null);
            w.SetSteps(new[] { "Place guns" });
            w.SetStep(0);
            w.SetPlanShown(false);
            w.SetCommit(false, false);
            w.SetNext(false, false);
            _turnCentideg = 0;
            _wheel = 0;
            _moving = SnowId.None;
            _moved = false;
            EndSweep();
            foreach (var o in new[] { "model", "mode", "new", "hydrant", "hgun" }) w.RemoveOption(o);
            _setModel = w.AddSwitch("model", "Model", Models, (int)_model, i => { _model = (GunModel)i; _setModel?.Invoke(i); Card(); },
                "SLE stick guns throw farther the taller they stand (10, 20, 30 ft); the ground gun is a low sled for narrow trails");
            _setMode = w.AddSwitch("mode", "Do", Modes, _mode, SetMode);
            _setNew = w.AddSwitch("new", "New guns", NewModes, _newOverride == GunOverride.On ? 1 : 0, i => { _newOverride = i == 0 ? GunOverride.Auto : GunOverride.On; Card(); },
                "SM-02 v4: Auto runs by its trail's snowmaking schedule (Make snow, cold enough, target not met); On runs whenever it's cold enough");
            _setAddHydrant = w.AddCheck("hydrant", "Add hydrant", "A new hydrant when none is in reach", _addHydrant, on => { _addHydrant = on; _setAddHydrant?.Invoke(on); },
                "On: a gun with no free hydrant in reach gets a new one on the nearest water line its 50 ft hose reaches, in the same undo step.").Set;
            _hydrantGunMenu = w.AddDropdown("hgun", "Gun", i => { _hydrantGun = i; SetMode(HydrantMode); },
                "A gun for each new hydrant, beside it on the pointer's side. None: the hydrant alone.");
            SetMode(_mode);
        }

        void SetMode(int mode)
        {
            _mode = mode;
            _setMode?.Invoke(mode);
            _lasso.Clear();
            _picked.Clear();
            _moving = SnowId.None;
            EndSweep();
            HideGuns(0);
            var w = _ctx.Window;
            bool withGun = mode == HydrantMode && _hydrantGun > 0;
            w.ShowOption("mode", true);
            w.ShowOption("model", mode < 2);
            w.ShowOption("new", mode < 2 || withGun);
            w.ShowOption("hydrant", mode == 0);
            w.ShowOption("hgun", mode == HydrantMode);
            _hydrantGunMenu?.Set(HydrantGuns, _hydrantGun);
            w.SetName(null);
            w.SetSteps(new[] { mode == 0 ? "Place guns" : mode == 1 ? "Fill a line" : mode == 2 ? "Select guns" : "Add hydrants" });
            w.SetStep(0);
            w.SetHint(mode == 0 ? "Click beside a hydrant: its 50 ft hose hooks to the nearest free one (a red ring: none in reach; tick Add hydrant and it brings one). Hold and drag past hydrants to sweep a gun onto each. Ctrl+wheel turns it 15°, Ctrl+Shift+wheel 1°."
                    : mode == 1 ? "Click a water line: a gun beside every free hydrant on it, on the pointer's side. Ctrl+wheel turns them all 15°, Ctrl+Shift+wheel 1°."
                    : mode == 2 ? "Drag round guns to select them, then set them Auto, On or Off, or remove them."
                    : withGun ? "Click a water line to put a hydrant there with its gun on the pointer's side: 10 ft from the line's ends and other hydrants. Ctrl+wheel turns the gun."
                    : "Click a water line to put a hydrant there: anywhere along it, 10 ft from its ends and other hydrants.");
            w.SetMessage(null);
            bool inHand = mode < 2 || withGun;   // guns in hand: Ctrl + wheel turns them, as it turns a building (BP-03)
            if (inHand) w.SetKeys((GameAction.TerminalTurnLeft, "turn"), (GameAction.TerminalTurnRight, "turn"));
            else w.SetKeys();
            _ctx.Claim(GameAction.TerminalTurnLeft, inHand);
            _ctx.Claim(GameAction.TerminalTurnRight, inHand);
            w.SetButtons();
            _ctx.Preview.Clear();
            Card();
        }

        /// <summary>This frame's turn of the guns in hand (BP-03's keys and wheel); a turn left is anticlockwise from above.</summary>
        void TakeTurn(in ToolInput input)
        {
            int turn = PlaceBuildingTool.TurnOf(input, ref _wheel);
            if (turn != 0) _turnCentideg = Wrap(_turnCentideg - turn);
        }

        static int Wrap(int centideg) => ((centideg % 36_000) + 36_000) % 36_000;

        /// <summary>The turn given to the guns in hand, centidegrees clockwise from their automatic aim (tests).</summary>
        public int TurnCentideg => _turnCentideg;

        public void Tick(in ToolInput input)
        {
            var p = _ctx.Preview;
            if (!_moving.IsNone) { MoveTick(input); return; }
            if (_mode == 2) { HideGuns(0); LassoTick(input); return; }
            if (_mode < 2 || _mode == HydrantMode && _hydrantGun > 0) TakeTurn(input);
            // A held press in Place ends when the button comes up: the guns a drag swept go in, else the one in hand.
            bool released = _pressed && (input.Release || !input.Drag);
            if (!input.HasGround || input.OverPanel)
            {
                if (released) FinishSweep();   // let go off the map: what was swept still goes in
                p.Hide(RingSlot); p.Hide(HoseSlot); HideGuns(0);
                return;
            }
            var net = _ctx.History.Document.Snow;
            if (_mode == HydrantMode) { HydrantTick(input, net); return; }
            if (_mode == 0)
            {
                if (_pressed && !_dragging && (input.Screen - _pressScreen).sqrMagnitude >= DragPixels * DragPixels) _dragging = true;
                if (_dragging) SweepTick(input, net);
                if (_sweepPoints.Count > 0)
                {
                    if (released) FinishSweep();
                    return;
                }
                var h = NearestFreeHydrant(net, input.Point);
                // Add hydrant: with none in reach, the spot a new one can take on the nearest water line the hose reaches.
                var spotPipe = SnowId.None;
                PointMm spot = default;
                bool brings = h == null && _addHydrant && AddSnowTap.NearestSpot(net, input.Point, SnowRules.HoseMm, out spotPipe, out spot);
                int across = 0;
                if (h != null)
                {
                    _two[0] = SnowSnap.Xz(input.Point); _two[1] = SnowSnap.Xz(h.At);
                    p.Line(HoseSlot, _two, 2, PreviewInk.Snap);
                    p.Ring(RingSlot, SnowSnap.Xz(h.At), 3, PreviewInk.Ok);
                    across = AimAcross(net, h, input.Point);
                }
                else if (brings)
                {
                    _two[0] = SnowSnap.Xz(input.Point); _two[1] = SnowSnap.Xz(spot);
                    p.Line(HoseSlot, _two, 2, PreviewInk.Snap);
                    p.Ring(RingSlot, SnowSnap.Xz(spot), 3, PreviewInk.Ok);
                    AddSnowGuns.Beside(net.FindPipe(spotPipe), spot, input.Point, 0, out _, out across);
                }
                else { p.Hide(HoseSlot); p.Hide(RingSlot); }
                int aim = Wrap(across + _turnCentideg);
                // The gun itself, see-through, turned to the aim it will get, its landing patch outlined (green: it hooks).
                // BB105: red on another gun's spot, where a click places nothing (so a double click leaves one gun).
                bool stacked = SnowRules.GunTooClose(net, input.Point);
                ShowGun(0, input.Point, aim, (h != null || brings) && input.InCore && !stacked, _model);
                HideGuns(1);
                // A held press may be the start of a drag (the hydrants the pointer then passes each get a gun), so its gun
                // goes in when the button comes up; a click that isn't held (a script's) goes in at once.
                if (input.Click && input.Drag)
                {
                    _pressed = true;
                    _dragging = false;
                    _pressScreen = input.Screen;
                    _sweepFrom = input.Point;
                    return;
                }
                if (!input.Click && !released) return;
                EndSweep();
                if (!input.InCore) { _ctx.Window.SetMessage("Keep guns inside the core.", true); return; }
                if (stacked) { _ctx.Window.SetMessage(SnowRules.GunTooCloseText + " Do: Select removes guns; so does the Remove tool (X).", true); return; }
                string off = _ctx.OffTrailUnderGun?.Invoke(input.Point, aim, _model);
                var over = off != null ? GunOverride.Off : _newOverride;
                string offText = off != null ? $" · Off: {off} has Make snow off" : "";
                if (brings)
                {
                    var onPipe = net.FindPipe(spotPipe);
                    Submit(new AddSnowTap(_ctx.History.Revision, SnowNodeKind.Hydrant, spotPipe, spot, gun: new NewGun(_model, input.Point, aim, over)),
                           "Gun placed with a new hydrant on " + SnowSnap.Name(onPipe) + offText);
                    return;
                }
                Submit(new AddSnowGuns(_ctx.History.Revision, _model, new[] { input.Point }, new[] { aim }, over),
                       (h != null ? "Gun hooked to " + SnowSnap.Label(net, h) : "Gun placed with no hydrant in reach") + offText);
                return;
            }
            // Fill hydrants.
            var pipe = SnowSnap.Pipe(net, input.Point, _ctx.SnapReachMm);
            if (!pipe.Any) { p.Ring(RingSlot, SnowSnap.Xz(input.Point), 4, PreviewInk.Bad); HideGuns(0); return; }
            p.Ring(RingSlot, SnowSnap.Xz(pipe.At), 4, PreviewInk.Snap);
            // Every gun it would add, as it will stand (task 4.16 round 2), on the pointer's side of the line.
            _fillPoints.Clear(); _fillAims.Clear();
            AddSnowGuns.FillPoints(net, pipe.Id, FillOffsetMm, _fillPoints, _fillAims, OnTheRight(net.FindPipe(pipe.Id), input.Point));
            if (_turnCentideg != 0) for (int i = 0; i < _fillAims.Count; i++) _fillAims[i] = Wrap(_fillAims[i] + _turnCentideg);
            int shown = Math.Min(_fillPoints.Count, MaxGhosts);
            for (int i = 0; i < shown; i++) ShowGun(i, _fillPoints[i], _fillAims[i], true, _model);
            HideGuns(shown);
            if (!input.Click) return;
            if (_fillPoints.Count == 0) { _ctx.Window.SetMessage("Every hydrant on " + pipe.Label + " has a gun (or it has none).", true); return; }
            SubmitGuns(_fillPoints, _fillAims, " on " + pipe.Label);
        }

        /// <summary>Many guns as one step (Fill, a sweep). SM-02 v5: one whose snow lands on a trail with Make snow off starts Off.</summary>
        void SubmitGuns(List<PointMm> from, List<int> fromAims, string where)
        {
            var points = new List<PointMm>(from);
            var aims = new List<int>(fromAims);
            var overs = new List<GunOverride>(points.Count);
            int offCount = 0;
            for (int i = 0; i < points.Count; i++)
            {
                bool off = _ctx.OffTrailUnderGun?.Invoke(points[i], aims[i], _model) != null;
                if (off) offCount++;
                overs.Add(off ? GunOverride.Off : _newOverride);
            }
            Submit(new AddSnowGuns(_ctx.History.Revision, _model, points, aims, _newOverride, overs),
                   SnowSnap.Count(points.Count, "gun") + where + (offCount > 0 ? $" · {offCount} Off: their trail has Make snow off" : ""));
        }

        /// <summary>Whether <paramref name="at"/> is on the right of a water line, looking along its route (on it: the left).</summary>
        static bool OnTheRight(SnowPipe pipe, PointMm at)
        {
            if (pipe == null || pipe.Route.Count < 2) return false;
            var on = SnowGeometry.Project(pipe.Route, at);
            int seg = Math.Min(on.Segment, pipe.Route.Count - 2);
            var a = pipe.Route[seg];
            var b = pipe.Route[seg + 1];
            return ((double)b.X - a.X) * ((double)at.Y - a.Y) - ((double)b.Y - a.Y) * ((double)at.X - a.X) < 0;
        }

        // ---------- a drag in Place: a gun onto each free hydrant the pointer passes, one undo step on release ----------

        void SweepTick(in ToolInput input, SnowNetwork net)
        {
            var p = _ctx.Preview;
            int before = _sweepPoints.Count;
            AddSnowGuns.Passed(net, _sweepFrom, input.Point, FillOffsetMm, _swept, _sweepPoints, _sweepAims);
            _sweepFrom = input.Point;
            for (int i = before; i < _sweepAims.Count; i++) _sweepAims[i] = Wrap(_sweepAims[i] + _turnCentideg);
            if (_sweepPoints.Count == 0) return;   // nothing passed yet: the gun in hand still shows
            p.Hide(HoseSlot);
            p.Ring(RingSlot, SnowSnap.Xz(input.Point), 3, PreviewInk.Snap);
            int shown = Math.Min(_sweepPoints.Count, MaxGhosts);
            for (int i = 0; i < shown; i++) ShowGun(i, _sweepPoints[i], _sweepAims[i], true, _model);
            HideGuns(shown);
            if (_sweepPoints.Count != before)
                _ctx.Window.SetMessage(SnowSnap.Count(_sweepPoints.Count, "gun") + " so far: let go to place them.");
        }

        void FinishSweep()
        {
            if (_sweepPoints.Count > 0) SubmitGuns(_sweepPoints, _sweepAims, " swept onto hydrants");
            EndSweep();
        }

        void EndSweep()
        {
            _pressed = false;
            _dragging = false;
            _swept.Clear();
            _sweepPoints.Clear();
            _sweepAims.Clear();
        }

        /// <summary>The guns a drag has swept so far (tests).</summary>
        public int Swept => _sweepPoints.Count;

        // Do: Hydrant (owner 2026-11-19: hydrants wherever the player likes): one on the line under the pointer, one undo step.
        void HydrantTick(in ToolInput input, SnowNetwork net)
        {
            var p = _ctx.Preview;
            p.Hide(HoseSlot);
            var hit = SnowSnap.Pipe(net, input.Point, _ctx.SnapReachMm);
            if (!hit.Any) { p.Ring(RingSlot, SnowSnap.Xz(input.Point), 4, PreviewInk.Bad); HideGuns(0); return; }
            var pipe = net.FindPipe(hit.Id);
            string problem = SnowSnap.TapProblem(net, pipe, SnowGeometry.Project(pipe.Route, hit.At).ChainageMm);
            // "Gun": the hydrant's own gun, beside it on the pointer's side, aimed straight away from the line.
            var gun = default(NewGun);
            if (_hydrantGun > 0 && AddSnowGuns.Beside(pipe, hit.At, input.Point, FillOffsetMm, out var gunAt, out int across))
            {
                var model = (GunModel)(_hydrantGun - 1);
                int aim = Wrap(across + _turnCentideg);
                if (problem == null && SnowRules.GunTooClose(net, gunAt)) problem = SnowRules.GunTooCloseText;
                if (problem == null && !input.InCore) problem = "Keep guns inside the core.";
                string off = _ctx.OffTrailUnderGun?.Invoke(gunAt, aim, model);
                gun = new NewGun(model, gunAt, aim, off != null ? GunOverride.Off : _newOverride);
                ShowGun(0, gunAt, aim, problem == null, model);
                HideGuns(1);
            }
            else HideGuns(0);
            p.Ring(RingSlot, SnowSnap.Xz(hit.At), 3, problem == null ? PreviewInk.Ok : PreviewInk.Bad);
            if (!input.Click) return;
            if (problem != null) { _ctx.Window.SetMessage(problem, true); return; }
            Submit(new AddSnowTap(_ctx.History.Revision, SnowNodeKind.Hydrant, pipe.Id, hit.At, gun: gun),
                   (gun.Any ? "Hydrant and gun added to " : "Hydrant added to ") + SnowSnap.Name(pipe));
        }

        // ---------- Move (a gun's card; BP-09's relocate) ----------

        /// <summary>
        /// After <see cref="Arm"/>, picks up <paramref name="gun"/> from its card: its ghost rides the pointer at its own
        /// aim; a click stands it there, hooked to the nearest free hydrant in reach (its own included), and the tool is
        /// done; Esc leaves it where it was.
        /// </summary>
        public void Move(SnowId gun)
        {
            var g = _ctx?.History.Document.Snow.FindGun(gun);
            if (g == null) return;
            SetMode(0);   // out of a lasso or a sweep; the Do switch hides below
            _moving = gun;
            _moved = false;
            _turnCentideg = 0;
            var w = _ctx.Window;
            foreach (var o in new[] { "model", "mode", "new", "hydrant", "hgun" }) w.ShowOption(o, false);
            w.SetSteps(new[] { "Move" });
            w.SetStep(0);
            var on = g.Hydrant.IsNone ? null : _ctx.History.Document.Snow.FindNode(g.Hydrant);
            w.SetName(on != null ? "Gun at " + SnowSnap.Label(_ctx.History.Document.Snow, on) : "Gun");
            w.SetHint("Click where it goes: its hose hooks to the nearest free hydrant in reach, its own included. Ctrl+wheel turns it 15°, Ctrl+Shift+wheel 1°. Esc leaves it where it was.");
            w.SetKeys((GameAction.TerminalTurnLeft, "turn"), (GameAction.TerminalTurnRight, "turn"));
            _ctx.Claim(GameAction.TerminalTurnLeft, true);
            _ctx.Claim(GameAction.TerminalTurnRight, true);
            _ctx.ShowSnow?.Invoke(new[] { gun }, null);
            Card();
        }

        void MoveTick(in ToolInput input)
        {
            var p = _ctx.Preview;
            if (_moved) return;
            var net = _ctx.History.Document.Snow;
            var gun = net.FindGun(_moving);
            if (gun == null) { _moved = true; return; }   // gone meanwhile (an undo): done
            TakeTurn(input);
            if (!input.HasGround || input.OverPanel) { p.Hide(RingSlot); p.Hide(HoseSlot); HideGuns(0); return; }
            var h = NearestFreeHydrant(net, input.Point, gun.Hydrant);
            if (h != null)
            {
                _two[0] = SnowSnap.Xz(input.Point); _two[1] = SnowSnap.Xz(h.At);
                p.Line(HoseSlot, _two, 2, PreviewInk.Snap);
                p.Ring(RingSlot, SnowSnap.Xz(h.At), 3, PreviewInk.Ok);
            }
            else { p.Hide(HoseSlot); p.Hide(RingSlot); }
            int aim = Wrap(gun.AimCentideg + _turnCentideg);
            bool stacked = SnowRules.GunTooClose(net, input.Point, gun.Id);
            ShowGun(0, input.Point, aim, h != null && input.InCore && !stacked, gun.Model);
            HideGuns(1);
            if (!input.Click) return;
            if (!input.InCore) { _ctx.Window.SetMessage("Keep guns inside the core.", true); return; }
            if (stacked) { _ctx.Window.SetMessage(SnowRules.GunTooCloseText, true); return; }
            var r = _ctx.Submit?.Invoke(new MoveSnowGun(_ctx.History.Revision, gun.Id, input.Point, aim), null);
            if (r == null) return;
            if (!r.Accepted) { _ctx.Window.SetMessage(r.Reason, true); return; }
            _ctx.Notice?.Invoke(h != null ? "Gun moved, hooked to " + SnowSnap.Label(net, h) : "Gun moved; no hydrant in reach");
            _moved = true;   // done: the app closes the tool (MoveDone)
            HideGuns(0);
            p.Clear();
        }

        /// <summary>The gun in hand for a Move, 0 with none; and whether it has been set down (the app then closes the tool).</summary>
        public ulong MovingKey => _moved ? 0 : _moving.Value;
        public bool MoveDone => _moved;

        void Submit(DesignCommand cmd, string done)
        {
            var r = _ctx.Submit?.Invoke(cmd, null);
            if (r == null) return;   // BB104: not taken (a second click in the same tick): nothing was built, so nothing is said
            if (!r.Accepted) { _ctx.Window.SetMessage(r.Reason, true); return; }
            _ctx.Window.SetMessage(null);
            _ctx.Notice?.Invoke(done);
            Card();
        }

        static SnowNode NearestFreeHydrant(SnowNetwork net, PointMm at, SnowId own = default)
        {
            SnowNode best = null;
            long bestD = (long)SnowRules.HoseMm * SnowRules.HoseMm + 1;
            foreach (var n in net.Nodes)
            {
                if (n.Kind != SnowNodeKind.Hydrant) continue;
                long d = n.At.DistanceSquared(at);
                if (d > bestD || d == bestD && (best == null || n.Id.Value >= best.Id.Value)) continue;   // the distance first (BB104)
                if (n.Id != own && net.GunOn(n.Id) != null) continue;   // a gun being moved may hook to its own again
                bestD = d; best = n;
            }
            return best;
        }

        /// <summary>Aimed across the hydrant's line, away from it on the click's side (SG-03's aim).</summary>
        static int AimAcross(SnowNetwork net, SnowNode hydrant, PointMm at)
        {
            var host = net.FindPipe(hydrant.Host);
            double dx = at.X - hydrant.At.X, dy = at.Y - hydrant.At.Y;
            if (host != null && host.Route.Count >= 2)
            {
                var on = SnowGeometry.Project(host.Route, hydrant.At);
                var a = host.Route[on.Segment];
                var b = host.Route[Math.Min(on.Segment + 1, host.Route.Count - 1)];
                double ux = b.X - a.X, uy = b.Y - a.Y, len = Math.Sqrt(ux * ux + uy * uy);
                if (len > 0)
                {
                    double nx = -uy / len, ny = ux / len;
                    if (nx * dx + ny * dy < 0) { nx = -nx; ny = -ny; }
                    dx = nx; dy = ny;
                }
            }
            if (dx == 0 && dy == 0) return 0;
            double deg = Math.Atan2(dx, dy) * 180 / Math.PI;
            return ((int)Math.Round(deg * 100) % 36000 + 36000) % 36000;
        }

        // ---------- the lasso ----------

        void LassoTick(in ToolInput input)
        {
            var p = _ctx.Preview;
            if (input.Click && input.HasGround && !input.OverPanel) { _lasso.Clear(); _picked.Clear(); _ctx.Window.SetButtons(); DrawPicks(); }
            if (input.Drag && input.HasGround)
            {
                var at = SnowSnap.Xz(input.Point);
                if (_lasso.Count == 0 || (_lasso[_lasso.Count - 1] - at).sqrMagnitude > 4f) _lasso.Add(at);
                if (_xz.Length < _lasso.Count + 1) _xz = new Vector2[_lasso.Count * 2];
                for (int i = 0; i < _lasso.Count; i++) _xz[i] = _lasso[i];
                if (_lasso.Count >= 2) p.Line(LassoSlot, _xz, _lasso.Count, PreviewInk.Snap, true);
            }
            if (input.Release && _lasso.Count >= 3)
            {
                _picked.Clear();
                foreach (var g in _ctx.History.Document.Snow.Guns)
                    if (Inside(_lasso, SnowSnap.Xz(g.At))) _picked.Add(g.Id);
                _lasso.Clear();
                p.Hide(LassoSlot);
                DrawPicks();
                var w = _ctx.Window;
                if (_picked.Count == 0) { w.SetMessage("No guns inside.", true); w.SetButtons(); Card(); return; }
                w.SetMessage(null);
                Card();
                w.SetButtons(("auto", "Set Auto", () => SetPicked(GunOverride.Auto)), ("on", "On", () => SetPicked(GunOverride.On)),
                             ("off", "Off", () => SetPicked(GunOverride.Off)), ("remove", "Remove", RemovePicked), ("clear", "Clear", () => SetMode(2)));
                _ctx.ShowSnow?.Invoke(_picked, null);
            }
        }

        void SetPicked(GunOverride over)
        {
            var still = new List<SnowId>();
            foreach (var id in _picked) if (_ctx.History.Document.Snow.FindGun(id) != null) still.Add(id);
            if (still.Count == 0) return;
            Submit(new SetGunOverride(_ctx.History.Revision, still, over), SnowSnap.Count(still.Count, "gun") + " set " + over);
        }

        /// <summary>BB105: the lasso's guns taken out together (one undo step); their hydrants stay, free.</summary>
        public void RemovePicked()
        {
            var still = new List<SnowId>();
            foreach (var id in _picked) if (_ctx.History.Document.Snow.FindGun(id) != null) still.Add(id);
            if (still.Count == 0) return;
            var r = _ctx.Submit?.Invoke(new RemoveSnow(_ctx.History.Revision, still), null);
            if (r == null) return;
            if (!r.Accepted) { _ctx.Window.SetMessage(r.Reason, true); return; }
            _ctx.Notice?.Invoke(SnowSnap.Count(still.Count, "gun") + " removed");
            SetMode(2);
        }

        void DrawPicks()
        {
            var p = _ctx.Preview;
            var net = _ctx.History.Document.Snow;
            int n = 0;
            foreach (var id in _picked)
            {
                if (n >= MaxPicks) break;
                var g = net.FindGun(id);
                if (g != null) p.Ring(PickSlots + n++, SnowSnap.Xz(g.At), 3.5f, PreviewInk.Snap);
            }
            for (int i = PickSlots + n; i < PickSlots + MaxPicks; i++) p.Hide(i);
            if (_picked.Count == 0) _ctx.ShowSnow?.Invoke(Array.Empty<SnowId>(), null);
        }

        static bool Inside(List<Vector2> poly, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
                if ((poly[i].y > p.y) != (poly[j].y > p.y) && p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x) inside = !inside;
            return inside;
        }

        // The panel: the model's throw and water, and the guns so far.
        void Card()
        {
            var net = _ctx.History.Document.Snow;
            // The model the rows are about: the one in hand; Do: Hydrant's own "Gun"; the gun being moved.
            var moving = _moving.IsNone ? null : net.FindGun(_moving);
            bool withGun = _mode == HydrantMode && _hydrantGun > 0;
            var spec = GunCatalog.Spec(moving != null ? moving.Model : withGun ? (GunModel)(_hydrantGun - 1) : _model);
            int hooked = 0, on = 0;
            foreach (var g in net.Guns) { if (!g.Hydrant.IsNone) hooked++; if (g.Override == GunOverride.On) on++; }
            var r = new ReviewModel();
            if (_mode < 2 || withGun || moving != null)
            {
                r.Add("Model", $"{spec.Name} · throws {ToolFormat.Feet(spec.ThrowFt)} · starts at {spec.StartTenthsF / 10.0:0.#}°F", "SG-03 v2");
                r.Add("Steps", Steps(spec), "SG-01 v2: colder wet bulb, higher step, more water");
                r.Add("Snow", Snow(spec), "SG-05 v2: water drawn less its loss, at 400 kg/m³, per game hour");
            }
            if (_mode == HydrantMode && moving == null)
            {
                int hydrants = 0, free = 0;
                foreach (var n in net.Nodes) if (n.Kind == SnowNodeKind.Hydrant) { hydrants++; if (net.GunOn(n.Id) == null) free++; }
                r.Add("Hydrants", hydrants == 0 ? "none yet" : $"{hydrants} · {free} free");
            }
            if (_mode == 2) r.Add("Selected", _picked.Count == 0 ? "none: drag round guns" : SnowSnap.Count(_picked.Count, "gun"));
            if (_mode != HydrantMode || withGun || moving != null) r.Add("Needs", $"{spec.MinPsi} psi at its hydrant · up to {spec.Top.WaterGpm} gpm" + (spec.HillAir ? $" · {spec.Top.AirCfm} cfm of air" : ""), "SG-01 v2, SG-02 v2");
            r.Add("Guns", net.Guns.Count == 0 ? "none yet" : $"{net.Guns.Count} · {hooked} on hydrants · {on} on");
            r.Ready(false, false);
            _ctx.Window.ShowReview(r);
        }

        /// <summary>"28°F 12 · 25°F 22 · … gpm".</summary>
        static string Steps(GunSpec spec)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var st in spec.Steps) sb.Append(sb.Length == 0 ? "" : " · ").Append($"{st.WetBulbTenthsF / 10.0:0.#}°F {st.WaterGpm}");
            return sb.Append(" gpm").ToString();
        }

        /// <summary>The first and the top step's snow a game hour.</summary>
        string Snow(GunSpec spec)
        {
            var p = Pacing.Default;
            int seconds = (int)Domain.Weather.WeatherMath.DivRound(p.SeasonCalendarDays * 3600L, p.SeasonDays);
            double lo = GunYield.SnowFt3PerFaceHour(spec, spec.Steps[0], seconds, p.GunSnowDensityKg);
            double hi = GunYield.SnowFt3PerFaceHour(spec, spec.Top, seconds, p.GunSnowDensityKg);
            return $"{lo:#,0} to {hi:#,0} ft³ a game hour · loses {spec.LossPermille / 10}%";
        }

        public ToolBackOut Escape()
        {
            if (_mode == 2 && _picked.Count > 0) { SetMode(2); return ToolBackOut.Stepped; }
            if (_pressed && _sweepPoints.Count > 0) { EndSweep(); HideGuns(0); _ctx.Window.SetMessage(null); return ToolBackOut.Stepped; }
            return ToolBackOut.Close;   // a gun in hand for a Move stays where it was
        }

        public DesignCommand Commit(WorkStage stage, long baseRevision) => null;   // each click submits
        public void Committed(CommandResult result) { }

        /// <summary>Gun <paramref name="i"/> in hand: its model at <paramref name="at"/> turned to <paramref name="aim"/>, and its patch outline.</summary>
        void ShowGun(int i, PointMm at, int aim, bool ok, GunModel model)
        {
            var xz = SnowSnap.Xz(at);
            float y = _ctx.HeightAt(xz);
            if (float.IsNaN(y)) y = 0;
            double a = aim / 18_000.0 * Math.PI;
            var ghost = _ctx.GunGhost?.Invoke(i);
            ghost?.Show(GunCatalog.Spec(model).AssetId, new Vector3(xz.x, y, xz.y), y, new Vector3((float)Math.Sin(a), 0, (float)Math.Cos(a)),
                        ok ? GhostTint.Ok : GhostTint.Bad);
            int n = OutlineXz(model, at, aim, _outline);
            _ctx.Preview.Line(OutlineSlots + i, _outline, n, ok ? PreviewInk.Ok : PreviewInk.Bad, closed: true);
            _ghostsShown = Math.Max(_ghostsShown, i + 1);
        }

        /// <summary>Hides the guns in hand from <paramref name="from"/> on.</summary>
        void HideGuns(int from)
        {
            if (_ctx == null) return;
            for (int i = from; i < _ghostsShown; i++)
            {
                _ctx.GunGhost?.Invoke(i)?.Hide();
                _ctx.Preview.Hide(OutlineSlots + i);
            }
            _ghostsShown = Math.Min(_ghostsShown, from);
        }

        /// <summary>
        /// SG-03 v3: a <paramref name="model"/> gun's landing patch at <paramref name="at"/> aimed <paramref name="aim"/>, as
        /// local metres (x east, y north) into <paramref name="into"/>; the point count. For the tool's ghost and a gun's card.
        /// </summary>
        public static int OutlineXz(GunModel model, PointMm at, int aim, Vector2[] into)
        {
            var o = GunStencil.Outline(GunCatalog.Spec(model), aim, into.Length);
            var c = SnowSnap.Xz(at);
            int n = Math.Min(o.Length, into.Length);
            for (int k = 0; k < n; k++) into[k] = c + new Vector2((float)(o[k].x * 0.3048), (float)(o[k].y * 0.3048));
            return n;
        }

        public void Disarm()
        {
            if (_ctx == null) return;
            HideGuns(0);
            _ctx.ShowSnow?.Invoke(Array.Empty<SnowId>(), null);
            _ctx.Preview.Clear();
            _ctx = null;
        }

        // For tests and scripted captures.
        public void Choose(GunModel model, int mode) { _model = model; _setModel?.Invoke((int)model); SetMode(mode); }
        public void SetAddHydrant(bool on) { _addHydrant = on; _setAddHydrant?.Invoke(on); }
        /// <summary>Do: Hydrant's "Gun": null for None.</summary>
        public void SetHydrantGun(GunModel? model) { _hydrantGun = model.HasValue ? (int)model.Value + 1 : 0; SetMode(HydrantMode); }
        public IReadOnlyList<SnowId> Picked => _picked;
        public void Pick(IEnumerable<SnowId> guns)
        {
            _picked.Clear();
            _picked.AddRange(guns);
            DrawPicks();
            _ctx.ShowSnow?.Invoke(_picked, null);
            _ctx.Window.SetButtons(("auto", "Set Auto", () => SetPicked(GunOverride.Auto)), ("on", "On", () => SetPicked(GunOverride.On)),
                                   ("off", "Off", () => SetPicked(GunOverride.Off)), ("remove", "Remove", RemovePicked), ("clear", "Clear", () => SetMode(2)));
            _ctx.Window.SetMessage(null);
            Card();
        }
    }
}
