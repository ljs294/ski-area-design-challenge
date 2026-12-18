using System;
using MountainPlanner.Domain.Design;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Design;
using UnityEngine;

namespace MountainPlanner.UI.Tools
{
    /// <summary>Task 4.14: the pond or dam under a design point: inside a pond's shoreline, within 30 ft of a dam's line, or
    /// on a reservoir's water (the fold's wet points). Ponds first, then dams, in ID order.</summary>
    public static class WaterPick
    {
        public const int DamReachMm = 9144;

        public static ulong Under(DesignDocument doc, IEarthworkHost host, PointMm p)
        {
            foreach (var pond in doc.Ponds)
                if (Inside(pond.Ring, p)) return pond.Id.Value;
            foreach (var dam in doc.Dams)
            {
                double d2 = RingDistance.SegmentDistanceSquared(p.XMetres, p.YMetres, dam.BankA.XMetres, dam.BankA.YMetres, dam.BankB.XMetres, dam.BankB.YMetres);
                if (d2 * 1e6 <= (double)DamReachMm * DamReachMm) return dam.Id.Value;
            }
            if (host == null || !host.Ready) return 0;
            var site = host.Earthwork.Site;
            site.PointOf(p, out double x, out double y);
            site.Lattice.CellAt(x, y, out int c, out int r);
            foreach (var dam in doc.Dams)
                if (host.Earthwork.DetailOf(dam.Id.Value) is DamBuild b && b.Wet != null && b.Wet.Has(c, r)) return dam.Id.Value;
            return 0;
        }

        // Even-odd, in whole mm, allocating nothing (a tool's tick, CF-09).
        static bool Inside(System.Collections.Generic.IReadOnlyList<PointMm> ring, PointMm p)
        {
            bool inside = false;
            for (int i = 0, j = ring.Count - 1; i < ring.Count; j = i++)
            {
                var a = ring[i];
                var b = ring[j];
                if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (double)(b.X - a.X) * (p.Y - a.Y) / ((double)b.Y - a.Y) + a.X) inside = !inside;
            }
            return inside;
        }

        public static string NameOf(DesignDocument doc, ulong id) =>
            doc.FindPond(new PondId(id))?.Name ?? doc.FindDam(new DamId(id))?.Name;

        /// <summary>Lights a pond's shoreline or a dam's line in <paramref name="ink"/> from preview slot <paramref name="slot"/>.</summary>
        public static void Draw(IToolPreview preview, DesignDocument doc, ulong id, int slot, PreviewInk ink, ref Vector2[] xz)
        {
            if (doc.FindPond(new PondId(id)) is Pond pond)
            {
                if (xz.Length < pond.Ring.Count) xz = new Vector2[pond.Ring.Count * 2];
                for (int i = 0; i < pond.Ring.Count; i++) xz[i] = Xz(pond.Ring[i]);
                preview.Line(slot, xz, pond.Ring.Count, ink, true);
                return;
            }
            if (doc.FindDam(new DamId(id)) is Dam dam)
            {
                xz[0] = Xz(dam.BankA);
                xz[1] = Xz(dam.BankB);
                preview.Line(slot, xz, 2, ink);
                return;
            }
            preview.Hide(slot);
        }

        static Vector2 Xz(PointMm p) => new Vector2((float)p.XMetres, (float)p.YMetres);
    }

    /// <summary>
    /// Task 4.14's Edit (the Snowmaking tab's Water group, M; MapLibre's ponds and dams were fixed once built): click a
    /// pond or dam, and its own tool opens on it in this window: a pond's shoreline points drag and its pool, dig and name
    /// change; a dam's pool moves (both banks re-snap), its spillway flips and its channel width changes. Regrade builds it.
    /// Esc goes back to picking.
    /// </summary>
    public sealed class EditWaterTool : IDesignTool, IKeepsWork
    {
        public const string ToolId = "edit-water";
        ToolContext _ctx;
        IDesignTool _inner;
        Vector2[] _xz = new Vector2[16];

        public string Id => ToolId;
        public string Name => "Edit pond or dam";
        public bool HasWork => _inner?.HasWork ?? false;

        public void Arm(ToolContext context)
        {
            _ctx = context;
            _ctx.Earthwork?.Start();
            Picking();
        }

        void Picking()
        {
            var w = _ctx.Window;
            w.SetName(null);
            w.SetSteps(new[] { "Pick" });
            w.SetStep(0);
            w.SetHint("Click a pond or a dam to change it.");
            w.SetMessage(null);
            w.SetKeys();
            w.SetNext(false, false);
            w.SetCommit(false, false);
            w.SetPlanShown(false);
            w.RemoveOption("spill");
            w.ShowReview(null);
            _ctx.Preview.HideFrom(0);
        }

        public void Tick(in ToolInput input)
        {
            if (_inner != null) { _inner.Tick(input); return; }
            var doc = _ctx.History.Document;
            ulong under = input.HasGround && !input.OverPanel ? WaterPick.Under(doc, _ctx.Earthwork, input.Point) : 0;
            WaterPick.Draw(_ctx.Preview, doc, under, 0, PreviewInk.Line, ref _xz);
            if (input.Click && under != 0) Choose(under);
        }

        /// <summary>Opens a pond or dam (a click on it, or its card).</summary>
        public void Choose(ulong id)
        {
            var doc = _ctx?.History.Document;
            if (doc == null) return;
            _ctx.Preview.HideFrom(0);
            if (doc.FindPond(new PondId(id)) is Pond p) _inner = new PondTool(p);
            else if (doc.FindDam(new DamId(id)) is Dam d) _inner = new DamTool(d);
            else return;
            _inner.Arm(_ctx);
        }

        public ToolBackOut Escape()
        {
            if (_inner == null) return ToolBackOut.Close;
            if (_inner.Escape() == ToolBackOut.Stepped) return ToolBackOut.Stepped;
            Back();
            return ToolBackOut.Stepped;
        }

        void Back()
        {
            _ctx.Earthwork?.ClearPending();
            _ctx.PendingTerrain = null;
            _ctx.Preview.Clear();
            _inner = null;   // not disarmed: that would end the shared context
            Picking();
        }

        public DesignCommand Commit(WorkStage stage, long baseRevision) => _inner?.Commit(stage, baseRevision);
        public void Committed(CommandResult result) => _inner?.Committed(result);

        public void AskBeforeLeaving(Action then)
        {
            if (_inner is IKeepsWork k) k.AskBeforeLeaving(then);
            else then();
        }

        public void Disarm()
        {
            _inner?.Disarm();
            _inner = null;
            _ctx = null;
        }

        // For tests.
        public IDesignTool Inner => _inner;
    }

    /// <summary>
    /// Task 4.14's Remove (the Water group, X; PD-08): click a pond or dam to select it ("Click again to remove"), a second
    /// click or Enter takes it out in one undoable command. Its berm or embankment and clearing go with it when built since
    /// the last save (the ground back byte for byte); built ground the game has saved stays (BB36). Esc keeps it. MapLibre removed a dam without asking and left the berm in the ground.
    /// <para>
    /// Bug Bash 2 BB105 (owner: "I just need a delete option", as Cities: Skylines' bulldozer): the same tool takes out any
    /// snowmaking part under the pointer, which lights red. A gun, a hydrant or an inline pump goes on the click. A water
    /// line or a pump house is selected first, with what goes with it lit and said, and a second click or Enter removes it.
    /// "Guns too" (on by default) takes the guns on a line's or a hydrant's hydrants with it; off, they stay, unhooked.
    /// Each removal is one undo step (<see cref="SnowRemoval"/>).
    /// </para>
    /// </summary>
    public sealed class RemoveWaterTool : IDesignTool
    {
        public const string ToolId = "remove-water";
        const int WaterSlot = 0, SnowSlot = 1;
        ToolContext _ctx;
        ulong _armed;
        string _armedName;
        DesignEarthwork.Result _rebuild;
        bool _working, _removeWhenReady;
        Vector2[] _xz = new Vector2[16];
        // The snowmaking part under the pointer, and the water line or pump house selected for a second click.
        SnowId _snowHover, _snowArmed, _snowLit;
        SnowRemoval _snowTakes;
        bool _withGuns = true;
        Action<bool> _setGuns;
        Vector2[] _snowXz = new Vector2[64];

        public string Id => ToolId;
        public string Name => "Remove";
        public bool HasWork => false;

        public void Arm(ToolContext context)
        {
            _ctx = context;
            _ctx.Earthwork?.Start();
            _ctx.Window.SetName(null);
            _ctx.Window.RemoveOption("guns");
            _setGuns = _ctx.Window.AddCheck("guns", "Guns too", "Take a line's or a hydrant's guns with it", _withGuns, SetWithGuns,
                "On: the guns on the hydrants that go are removed too. Off: they stay where they stand, unhooked.").Set;
            _snowHover = _snowArmed = _snowLit = SnowId.None;
            Idle();
        }

        void SetWithGuns(bool on)
        {
            _withGuns = on;
            _setGuns?.Invoke(on);
            if (!_snowArmed.IsNone) ArmSnow(_snowArmed);   // the selected line's words follow the box
        }

        void Idle()
        {
            _armed = 0;
            _armedName = null;
            _rebuild = null;
            _working = _removeWhenReady = false;
            _ctx.Preview.HideFrom(0);
            var w = _ctx.Window;
            _snowArmed = SnowId.None;
            _snowTakes = default;
            w.SetHint("Click what goes: a gun, hydrant or inline pump at once; a water line, pump house, pond or dam asks for a second click. "
                      + "A pond's or dam's built ground stays once saved. Ctrl+Z puts each back once the tool is closed.");
            w.SetMessage(null);
            w.SetKeys();
            w.SetNext(false, false);
            w.SetCommit(false, false);
            w.ShowReview(null);
        }

        public void Tick(in ToolInput input)
        {
            var doc = _ctx.History.Document;
            if (_armed != 0 && WaterPick.NameOf(doc, _armed) == null) Idle();
            if (!_snowArmed.IsNone && !doc.Snow.Contains(_snowArmed.Value)) Idle();
            bool pointing = input.HasGround && !input.OverPanel;
            // A snowmaking part first: they are small, and a pump house stands at a pond's edge.
            _snowHover = pointing && _ctx.SnowUnderPointer != null ? _ctx.SnowUnderPointer() : SnowId.None;
            ulong under = pointing && _snowHover.IsNone ? WaterPick.Under(doc, _ctx.Earthwork, input.Point) : 0;
            WaterPick.Draw(_ctx.Preview, doc, _armed != 0 ? _armed : under, WaterSlot, _armed != 0 ? PreviewInk.Bad : PreviewInk.Line, ref _xz);
            DrawSnow(doc.Snow, !_snowArmed.IsNone ? _snowArmed : _snowHover);
            if (input.Pressed(ToolKeys.Next) || input.Pressed(ToolKeys.Delete))
            {
                if (_armed != 0) { Remove(); return; }
                if (!_snowArmed.IsNone) { RemoveSnowArmed(); return; }
            }
            if (!input.Click || input.OverPanel) return;
            if (!_snowHover.IsNone) { ClickSnow(_snowHover); return; }
            if (under == 0) { if (_armed != 0 || !_snowArmed.IsNone) { _ctx.Window.SetName(null); Idle(); } return; }
            if (under == _armed) { Remove(); return; }
            Choose(under);
        }

        // ---------- snowmaking parts (BB105) ----------

        /// <summary>The part lit red: its ring, line or footprint on the ground, and the map's own light on it and what goes with it.</summary>
        void DrawSnow(SnowNetwork net, SnowId id)
        {
            var p = _ctx.Preview;
            if (id.IsNone) { p.Hide(SnowSlot); Light(SnowId.None, default); return; }
            if (net.FindGun(id) is SnowGun gun) p.Ring(SnowSlot, SnowSnap.Xz(gun.At), 3.5f, PreviewInk.Bad);
            else if (net.FindPipe(id) is SnowPipe pipe)
            {
                int n = pipe.Route.Count;
                if (_snowXz.Length < n) _snowXz = new Vector2[n * 2];
                for (int i = 0; i < n; i++) _snowXz[i] = SnowSnap.Xz(pipe.Route[i]);
                p.Line(SnowSlot, _snowXz, n, PreviewInk.Bad);
            }
            else if (HouseOf(net, id) is PumpHouse house) p.Line(SnowSlot, _snowXz, SnowSnap.Footprint(house.Centre, house.BearingCentideg, _snowXz), PreviewInk.Bad, true);
            else if (net.FindNode(id) is SnowNode node) p.Ring(SnowSlot, SnowSnap.Xz(node.At), 3f, PreviewInk.Bad);
            else { p.Hide(SnowSlot); Light(SnowId.None, default); return; }
            if (id != _snowLit) Light(id, id == _snowArmed ? _snowTakes : SnowRemoval.Of(net, id));
        }

        void Light(SnowId id, SnowRemoval takes)
        {
            if (id == _snowLit) return;
            _snowLit = id;
            _ctx.ShowSnowGoing?.Invoke(id.IsNone || !takes.Any ? Array.Empty<SnowId>() : takes.Lit);
        }

        static PumpHouse HouseOf(SnowNetwork net, SnowId id) =>
            net.FindHouse(id) ?? (net.FindNode(id) is SnowNode n && n.Kind == SnowNodeKind.House ? net.FindHouse(n.House) : null);

        void ClickSnow(SnowId id)
        {
            var net = _ctx.History.Document.Snow;
            var takes = SnowRemoval.Of(net, id);
            if (!takes.Any) return;
            if (!takes.Allowed) { _ctx.Window.SetMessage(takes.Problem, true); return; }
            if (takes.Big && takes.Part != _snowArmed) { ArmSnow(takes.Part); return; }
            if (_armed != 0) { _ctx.Window.SetName(null); Idle(); }
            _snowTakes = takes;
            SubmitSnow();
        }

        /// <summary>Selects a water line or a pump house as a first click on it does: what goes with it lit and said.</summary>
        public void ArmSnow(SnowId id)
        {
            var takes = SnowRemoval.Of(_ctx.History.Document.Snow, id);
            if (!takes.Allowed) return;
            Idle();
            _snowArmed = takes.Part;
            _snowTakes = takes;
            _snowLit = SnowId.None;   // lit again, with what goes with it
            var w = _ctx.Window;
            w.SetName(takes.Name);
            string with = takes.Takes(_withGuns);
            w.SetHint($"Click {takes.Name} again to remove it" + (with.Length > 0 ? $": it {with}" : "")
                      + (takes.Kind == "Pump house" ? ". Its lines stay, joined where it stood" : "") + ". Esc keeps it.");
            w.SetKeys((GameAction.ToolNext, "remove"));
        }

        void RemoveSnowArmed()
        {
            if (_snowArmed.IsNone) return;
            _snowTakes = SnowRemoval.Of(_ctx.History.Document.Snow, _snowArmed);   // as the network is now
            SubmitSnow();
        }

        void SubmitSnow()
        {
            var cmd = _snowTakes.Command(_ctx.History.Revision, _withGuns);
            if (cmd == null) return;
            string done = _snowTakes.Done(_withGuns);
            var result = _ctx.Submit?.Invoke(cmd, null);   // the host grades a pump's pad away in the same step
            if (result == null) return;
            if (!result.Accepted) { _ctx.Window.SetMessage(result.Reason, true); return; }
            _ctx.Notice?.Invoke(done);
            _ctx.Window.SetName(null);
            Idle();
        }

        /// <summary>Selects a pond or dam as a first click on it would (its card).</summary>
        public void Choose(ulong id)
        {
            var doc = _ctx?.History.Document;
            string name = doc != null ? WaterPick.NameOf(doc, id) : null;
            if (name == null) return;
            Idle();
            _armed = id;
            _armedName = name;
            var w = _ctx.Window;
            w.SetName(name);
            w.SetHint($"Click {name} again to remove it: the ground goes back as it was. Esc keeps it.");
            w.SetKeys((GameAction.ToolNext, "remove"));
            var host = _ctx.Earthwork;
            if (host == null || !host.Ready) return;   // no ground session (tests): the ground stays
            _working = true;
            var fold = host.Earthwork;
            var committed = _ctx.History.Terrain;
            long revision = _ctx.History.Revision;
            _ctx.Analyse(() => fold.Rebuild(new RemoveWater(revision, id).Apply(doc).Document, committed), r =>
            {
                _working = false;
                if (_armed != id) return;
                _rebuild = r;
                if (_removeWhenReady) Remove();
            });
        }

        void Remove()
        {
            if (_armed == 0) return;
            if (_working) { _removeWhenReady = true; _ctx.Window.SetMessage("Working out the ground without it…", true); return; }
            var result = _ctx.Submit?.Invoke(new RemoveWater(_ctx.History.Revision, _armed), _rebuild?.Edits);
            if (result == null || !result.Accepted) return;
            if (_rebuild != null && _ctx.History.Terrain == _rebuild.Edits) _ctx.Earthwork?.Earthwork?.Accept(_rebuild);
            _ctx.Notice?.Invoke(_armedName + " removed");
            _ctx.Window.SetName(null);
            Idle();
        }

        public ToolBackOut Escape()
        {
            if (_armed == 0 && _snowArmed.IsNone) return ToolBackOut.Close;
            _ctx.Window.SetName(null);
            Idle();
            return ToolBackOut.Stepped;
        }

        public DesignCommand Commit(WorkStage stage, long baseRevision) => null;   // the second click removes
        public void Committed(CommandResult result) { }

        public void Disarm()
        {
            if (_ctx == null) return;
            _ctx.ShowSnow?.Invoke(Array.Empty<SnowId>(), null);
            _ctx.Preview.Clear();
            _ctx = null;
        }

        // For tests.
        public ulong Armed => _armed;
        public bool Working => _working;
        public SnowId SnowArmed => _snowArmed;
        public bool WithGuns { get => _withGuns; set => SetWithGuns(value); }
    }
}
