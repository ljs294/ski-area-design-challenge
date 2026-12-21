using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation.Design;
using MountainPlanner.Simulation;
using MountainPlanner.UI;
using MountainPlanner.UI.Tools;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.15's cards on the map (the approved mockup): with no tool armed and the Snowmaking layer (or Pipe pressure) on,
    /// the part under the pointer lights (a gun, then a node or pump house, then a water line within 8 pixels) and a click
    /// opens its card in the water card's panel (<see cref="SnowCards"/>). The open card follows the design and each new
    /// solve, so its figures stay live; it picks before water, after lifts and trails.
    /// </summary>
    public sealed partial class MountainViewer
    {
        const float SnowPickPx = 8f;
        SnowId _snowHover, _snowPress;
        Vector2 _snowPressAt;
        bool _snowPressed;
        double _snowCardAtMm;
        SnowSolution _snowCardSol;
        SimGunFigures _snowCardFigures;
        bool _snowCardPending;
        long _snowCardRevision = -1;
        readonly List<SnowId> _snowHoverLit = new List<SnowId>(2);
        SnowId _snowLitHover, _snowLitCard;

        // BB137: the last pick and what it was made for.
        const int SnowPickEvery = 8, SnowPickGliding = 4;
        SnowId _snowPickHit;
        double _snowPickAtMm;
        Vector2 _snowPickPos;
        Vector3 _snowPickEye;
        Quaternion _snowPickTurn;
        long _snowPickRev;
        SnowNetwork _snowPickNet;
        int _snowPickFrame = int.MinValue / 2;
        /// <summary>Picks made so far (tests: a still pointer and camera pick no more).</summary>
        internal int SnowPicks { get; private set; }

        void UpdateSnowHover()
        {
            if (Hud == null || _resort == null) return;
            WireWaterCard();
            var cam = Camera != null ? Camera.GetComponent<UnityEngine.Camera>() : null;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var net = Design?.Document?.Snow;
            bool armed = _tools != null && _tools.Armed;
            bool picking = cam != null && mouse != null && !_scriptedRun && net != null && !net.IsEmpty
                           && ((_snowView != null && _snowView.Visible) || net.Guns.Count > 0) && !_networkOn && !PhotoOpen && !armed && _hoveredId == 0 && _hoveredTrailRow == 0;
            Vector2 pos = mouse != null ? mouse.position.ReadValue() : default;
            var hit = SnowId.None;
            double atMm = 0;
            if (picking && !PointerOverUi(pos))
            {
                // BB137 (snowmaking drawing is slow): the pick projects every pin, mark and pipe point; it runs again only
                // when the pointer, the camera or the design moved, or every few frames for the pins' sight answers.
                var t = cam.transform;
                long rev = Design?.Revision ?? -1;
                int age = Time.frameCount - _snowPickFrame;
                bool eyeStill = t.position == _snowPickEye && t.rotation == _snowPickTurn;
                // While only the camera glides (the pointer still), a pick every few frames: the light lags a moment.
                bool same = pos == _snowPickPos && rev == _snowPickRev && ReferenceEquals(net, _snowPickNet)
                            && (eyeStill ? age < SnowPickEvery : age < SnowPickGliding);
                if (!same)
                {
                    _snowPickHit = SnowUnder(cam, pos, net, out _snowPickAtMm);
                    _snowPickPos = pos;
                    _snowPickEye = t.position;
                    _snowPickTurn = t.rotation;
                    _snowPickRev = rev;
                    _snowPickNet = net;
                    _snowPickFrame = Time.frameCount;
                    SnowPicks++;
                }
                hit = _snowPickHit;
                atMm = _snowPickAtMm;
            }
            else _snowPickFrame = int.MinValue / 2;   // picking again: fresh
            _snowHover = hit;

            SnowCardDeleteKey(UnityEngine.InputSystem.Keyboard.current);
            // The card follows the design and each solve.
            string card = Hud.WaterCardKey;
            bool snowCard = SnowCards.TryParse(card, out var cardId);
            if (snowCard)
            {
                var s = _simNow;
                var sol = s?.SnowCheck ?? s?.Snowmaking;
                bool pending = _snowCompile != null || !_simSnowNetSent || (s?.SnowSolvePending ?? false);
                if (!ReferenceEquals(sol, _snowCardSol) || !ReferenceEquals(s?.GunFigures, _snowCardFigures) || pending != _snowCardPending || (Design?.Revision ?? -1) != _snowCardRevision) ShowWaterCardFor(card);
            }
            if (!_snowPathFor.IsNone && (!snowCard || cardId != _snowPathFor)) ClearSnowPath();   // BB123: the path goes with its card
            // The light: the hovered part and the open card's, only while no tool owns it (Check's Show me does).
            if (!armed)
            {
                var c = snowCard ? cardId : SnowId.None;
                var lit = hit.IsNone ? _snowTabPart : hit;   // task 4.16 commit 4: a pump's row under the pointer in Analysis › Snowmaking
                if (lit != _snowLitHover || c != _snowLitCard)
                {
                    _snowLitHover = lit;
                    _snowLitCard = c;
                    _snowHoverLit.Clear();
                    if (!lit.IsNone) _snowHoverLit.Add(lit);
                    if (!c.IsNone && c != lit) _snowHoverLit.Add(c);
                    _snowView?.Light(_snowHoverLit);
                }
            }
            else { _snowLitHover = SnowId.None; _snowLitCard = SnowId.None; }
            ShowCardGunPatch(snowCard && !armed ? cardId : SnowId.None);

            if (!picking) { _snowPressed = false; return; }
            if (mouse.leftButton.wasPressedThisFrame && !PointerOverUi(pos) && !SkierTookPress)
            {
                _snowPressed = !hit.IsNone;
                _snowPressAt = pos;
                _snowPress = hit;
            }
            if (!_snowPressed || !mouse.leftButton.wasReleasedThisFrame) return;
            _snowPressed = false;
            if ((pos - _snowPressAt).sqrMagnitude <= 36 && hit == _snowPress)
            {
                _snowCardAtMm = atMm;
                ShowWaterCardFor(SnowCards.Key(hit));
            }
        }

        // Task 4.16 round 2: an open gun card outlines where its snow lands, in a preview slot past every tool's.
        const int CardPatchSlot = 2047;
        readonly Vector2[] _cardPatch = new Vector2[24];
        SnowId _cardPatchGun;
        DesignDocument _cardPatchDoc;

        void ShowCardGunPatch(SnowId id)
        {
            if (_preview == null) return;
            var doc = Design?.Document;
            if (id == _cardPatchGun && ReferenceEquals(doc, _cardPatchDoc)) return;
            _cardPatchGun = id;
            _cardPatchDoc = doc;
            var gun = !id.IsNone ? doc?.Snow.FindGun(id) : null;
            if (gun == null) { _preview.Hide(CardPatchSlot); return; }
            int n = SnowGunTool.OutlineXz(gun.Model, gun.At, gun.AimCentideg, _cardPatch);
            _preview.Line(CardPatchSlot, _cardPatch, n, PreviewInk.Snap, closed: true);
        }

        /// <summary>The snowmaking part under a screen point: a gun or a node first, then a water line (and how far along it).</summary>
        SnowId SnowUnder(UnityEngine.Camera cam, Vector2 screen, SnowNetwork net, out double atMm)
        {
            atMm = 0;
            ulong icon = _snowIcons?.IconAt(cam, screen, 4) ?? 0;   // task 4.16 commit 3: a gun's status pin picks first
            if (icon != 0) return new SnowId(icon);
            if (_snowView == null || !_snowView.Visible)   // task 4.16 round 2: the lines hidden, the guns' models still pick
            {
                ulong gun = SnowGunUnder(cam, screen);
                return gun != 0 ? new SnowId(gun) : SnowId.None;
            }
            ulong mark = _snowView.MarkAt(cam, screen, SnowPickPx, out _);
            if (mark == 0) mark = SnowGunUnder(cam, screen);
            if (mark != 0) return new SnowId(mark);
            ulong pipe = _snowView.PipeAt(cam, screen, SnowPickPx, out _);
            if (pipe == 0) return SnowId.None;
            var id = new SnowId(pipe);
            var p = net.FindPipe(id);
            var ray = cam.ScreenPointToRay(screen);
            float along = Camera.GroundAlong(ray, 30000);
            if (p != null && !float.IsNaN(along))
            {
                var g = ray.GetPoint(along);
                atMm = SnowGeometry.Project(p.Route, PointMm.FromMetres(g.x, g.z)).ChainageMm;
            }
            return id;
        }

        /// <summary>The water card's model for a snowmaking part (the "snow:" keys).</summary>
        WaterCardModel? SnowCardFor(DesignDocument doc, ulong id)
        {
            var s = _simNow;
            var sol = s?.SnowCheck ?? s?.Snowmaking;
            bool pending = _snowCompile != null || !_simSnowNetSent || (s?.SnowSolvePending ?? false);
            _snowCardSol = sol;
            _snowCardFigures = s?.GunFigures;
            _snowCardPending = pending;
            _snowCardRevision = Design?.Revision ?? -1;
            // A solve of another network (an edit on its way) shows no figures until the new one lands.
            if (sol != null && (_snowNetBuilt == null || !ReferenceEquals(sol.Graph, _snowNetBuilt.Graph))) { sol = null; pending = true; }
            var model = SnowCards.For(doc.Snow, sol, new SnowId(id), _snowCardAtMm, SnowSourceName, pending, s?.GunFigures, SnowTrailName, s?.GunTrails, TrailMakeOfRun);
            // Bug Bash 2 BB123: the card's path stays lit, and follows each new answer, while its Show path is on.
            if (_snowPathFor.Value == id)
            {
                var path = SnowCards.Path(doc.Snow, sol, _snowPathFor, _snowCardAtMm);
                if (model is WaterCardModel m && m.Actions != null && path.Count > 0)
                {
                    for (int i = 0; i < m.Actions.Length; i++)
                        if (m.Actions[i].Id == SnowCards.PathAction) m.Actions[i].On = true;
                    model = m;
                    _snowView?.Path(path);
                }
                else if (sol != null) ClearSnowPath();   // the part is gone, or no water reaches it any more
            }
            return model;
        }

        /// <summary>The part whose card has Show path on (none: no path lit).</summary>
        SnowId _snowPathFor;

        void ClearSnowPath()
        {
            if (_snowPathFor.IsNone) return;
            _snowPathFor = SnowId.None;
            _snowView?.Path(null);
        }

        string SnowSourceName(ulong source)
        {
            var doc = Design?.Document;
            if (doc == null) return null;
            string n = WaterPick.NameOf(doc, source);
            if (!string.IsNullOrEmpty(n)) return n;
            n = doc.FindLake(source).Name;
            return !string.IsNullOrEmpty(n) ? n : OsmLakeName(source) is string o && o.Length > 0 ? o : "Lake";
        }

        string RenameSnow(ulong id, string name)
        {
            var history = Design;
            var cmd = SnowCards.Rename(history?.Document?.Snow, history?.Revision ?? 0, new SnowId(id), name);
            if (cmd == null) return "That can't be renamed";
            var r = history.Submit(cmd);
            return r.Accepted ? null : r.Reason;
        }

        void SnowCardAction(string key, ulong id, string action)
        {
            var history = Design;
            if (history == null) return;
            if (action == SnowCards.PathAction)
            {
                // BB123: the game's own button, no design change: the way this part's water comes, lit on the map.
                if (_snowPathFor.Value == id) ClearSnowPath();
                else { _snowView?.Path(null); _snowPathFor = new SnowId(id); }
                ShowWaterCardFor(key);
                return;
            }
            if (action == SnowCards.MoveAction)
            {
                // A gun's Move, as a building's (BP-09): its own tool, its ghost back on the pointer at its aim.
                Hud.CloseWaterCardIfOpen();
                Hud.SetToolboxTab("snow");
                Hud.SetToolbox(true);
                // (Choose closes a tool that is already the one in hand, so one already open is used as it is.)
                var gunTool = _tools?.Active as SnowGunTool;
                if (gunTool == null && _tools != null && _tools.Choose(SnowGunTool.ToolId)) gunTool = _tools.Active as SnowGunTool;
                gunTool?.Move(new SnowId(id));
                return;
            }
            var cmd = SnowCards.Action(history.Document.Snow, history.Revision, new SnowId(id), action, out string done);
            if (cmd == null) { if (done != null) Hud.Toast(done); return; }
            bool remove = cmd is RemoveSnow;
            // BB105: a removal that takes a pad with it (a pump house, an inline pump) puts its ground back in the same step.
            DesignEarthwork.Result pads = null;
            DesignDocument triedOn = null;
            CommandResult tried = null;
            var terrain = remove ? ToolHost.PadsFor(Ground, history, cmd, null, out pads, out triedOn, out tried) : null;
            var r = history.Submit(cmd, terrain, triedOn, tried);
            if (pads != null && r.Accepted && ReferenceEquals(history.Terrain, pads.Edits)) Ground?.Earthwork?.Accept(pads);
            if (!r.Accepted) Hud.Toast(r.Reason);
            else if (done != null) Hud.Toast(remove ? done + " · Ctrl+Z puts it back" : done);
            if (remove && r.Accepted) Hud.CloseWaterCardIfOpen();
            else ShowWaterCardFor(key);
        }

        /// <summary>BB105: Delete takes out the part whose card is open (no tool in hand), its guns staying as the card's
        /// first Remove button does.</summary>
        void SnowCardDeleteKey(UnityEngine.InputSystem.Keyboard keys)
        {
            if (keys == null || Hud == null || (_tools != null && _tools.Armed) || UiHasKeyboard()) return;
            if (!MountainPlanner.Presentation.KeyBindings.Pressed(keys, MountainPlanner.Presentation.GameAction.DeleteSelected)) return;
            string key = Hud.WaterCardKey;
            if (!SnowCards.TryParse(key, out var id)) return;
            SnowCardAction(key, id.Value, SnowCards.RemoveAction);
        }
    }
}
