using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation;
using MountainPlanner.UI.Tools;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Bug Bash 2, faster gun placement, a review flag: <c>-snowplaceshots &lt;folder&gt;</c> drives the Snow gun tool by
    /// script on whatever game opens with a network (<c>-drawnresort -gunline</c>, or a save with <c>-continue</c>), a
    /// picture at each step: a drag sweeping guns onto the hydrants it passes (held, then built), a gun that brings its own
    /// hydrant, a hydrant that brings its gun, and a gun in hand from its card's Move. Each log line beside a picture
    /// counts the network as the design holds it. Nothing is saved.
    /// </summary>
    public sealed partial class MountainViewer
    {
        void StartSnowPlaceShots(string[] args)
        {
            int i = Array.IndexOf(args, "-snowplaceshots");
            if (i >= 0 && i + 1 < args.Length) StartCoroutine(SnowPlaceShots(args[i + 1], args));
        }

        IEnumerator SnowPlaceShots(string dir, string[] args)
        {
            Directory.CreateDirectory(dir);
            StartCoroutine(QuitAfter(1200));
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _tools == null || Design == null) yield return null;
            Ground.Start();
            float give = Time.unscaledTime + 300;
            while (!Ground.Ready && Time.unscaledTime < give) yield return null;
            if (!Ground.Ready) { Debug.LogError("[SnowPlaceShots] the ground lattice never came ready"); Application.Quit(1); yield break; }
            if (Array.IndexOf(args, "-gunline") >= 0) while (!_gunLineDone) yield return null;
            while (_simToRunning) yield return null;
            if (Camera != null) Camera.InputEnabled = false;
            for (int i = 0; i < 120; i++) yield return null;

            // The water line with the most hydrants; its guns out, so its hydrants are free.
            var net = Design.Document.Snow;
            var pipe = net.Pipes.OrderByDescending(p => net.HydrantsOn(p.Id).Count).ThenBy(p => p.Id.Value).FirstOrDefault();
            if (pipe == null || net.HydrantsOn(pipe.Id).Count < 8) { Debug.LogError("[SnowPlaceShots] no water line with eight hydrants in this game"); Application.Quit(1); yield break; }
            var guns = net.HydrantsOn(pipe.Id).Select(h => net.GunOn(h.Id)).Where(g => g != null).Select(g => g.Id).ToList();
            if (guns.Count > 0) Design.Submit(new RemoveSnow(Design.Revision, guns));
            net = Design.Document.Snow;
            var hs = net.HydrantsOn(pipe.Id).OrderBy(h => SnowGeometry.Project(pipe.Route, h.At).ChainageMm).ToList();
            double Chain(SnowNode h) => SnowGeometry.Project(pipe.Route, h.At).ChainageMm;
            // A point beside the line: a chainage, and metres to its left (looking along the route).
            Vector2 Beside(double chainageMm, float left)
            {
                var a = Xz(SnowGeometry.At(pipe.Route, Math.Max(0, chainageMm - 1000)));
                var b = Xz(SnowGeometry.At(pipe.Route, chainageMm + 1000));
                var along = (b - a).normalized;
                return Xz(SnowGeometry.At(pipe.Route, chainageMm)) + new Vector2(-along.y, along.x) * left;
            }
            float yaw = Yaw((Xz(pipe.Route[pipe.Route.Count - 1]) - Xz(pipe.Route[0])).normalized) + 30;
            LogSnowCount("00-start (the line's guns out)");

            SetLayerForCapture(MapLayers.SnowPipes, true);
            SetLayerForCapture(MapLayers.SnowGuns, true);
            Hud.SetToolboxTab("snow");
            Hud.SetToolbox(true);
            if (!_tools.Choose(SnowGunTool.ToolId) || !(_tools.Active is SnowGunTool tool)) { Debug.LogError("[SnowPlaceShots] the Snow gun tool didn't open"); Application.Quit(1); yield break; }
            _toolScripted = true;
            tool.Choose(GunModel.Stick20, 0);

            // 01, 02: a held drag past four hydrants (nothing built yet), then the release (four guns, one step).
            double from = Chain(hs[1]) - 3000, to = Chain(hs[4]) + 3000;
            LookAt(Beside((from + to) / 2, 0), (float)((to - from) / 1000) * 0.75f, yaw, 50);
            ToolInput Held(Vector2 xz, float screen, bool press)
            {
                var i = GroundInput(xz, click: press, drag: true);
                i.Screen = new Vector2(screen, 0);
                return i;
            }
            _tools.Tick(Held(Beside(from, 5), 0, true));
            for (int k = 1; k <= 30; k++) _tools.Tick(Held(Beside(from + (to - from) * k / 30.0, 5), k * 20, false));
            var end = Beside(to, 5);
            for (int k = 0; k < 5; k++) { _tools.Tick(Held(end, 600, false)); yield return null; }
            Debug.Log($"[SnowPlaceShots] 01-sweep-held: {tool.Swept} guns swept, {Design.Document.Snow.Guns.Count} built so far");
            StartCoroutine(HoldSweep(tool, end));
            yield return Shot(dir, "01-sweep-held");
            _holdSweep = false;
            long before = Design.Revision;
            _tools.Tick(GroundInput(end, release: true));
            _tools.Tick(GroundInput(end));
            LogSnowCount($"02-sweep-built ({Design.Revision - before} step)");
            yield return Shot(dir, "02-sweep-built");

            // 03: Add hydrant ticked: a gun between two taken hydrants shows the new hydrant it will bring; a click builds both.
            tool.SetAddHydrant(true);
            var between = Beside((Chain(hs[2]) + Chain(hs[3])) / 2, -6);
            LookAt(between, 70, yaw, 45);
            for (int k = 0; k < 5; k++) { _tools.Tick(GroundInput(between)); yield return null; }
            yield return Shot(dir, "03-add-hydrant-in-hand");
            before = Design.Revision;
            ClickAt(between);
            LogSnowCount($"03b-gun-with-its-hydrant ({Design.Revision - before} step)");

            // 04: Do: Hydrant with a gun picked: the hydrant and its gun in hand on the pointer's side; a click builds both.
            tool.SetHydrantGun(GunModel.Stick30);
            var onLine = Beside((Chain(hs[5]) + Chain(hs[6])) / 2, 1);
            LookAt(onLine, 70, yaw, 45);
            for (int k = 0; k < 5; k++) { _tools.Tick(GroundInput(onLine)); yield return null; }
            yield return Shot(dir, "04-hydrant-with-its-gun-in-hand");
            before = Design.Revision;
            ClickAt(onLine);
            LogSnowCount($"04b-hydrant-with-its-gun ({Design.Revision - before} step)");
            _tools.Close();

            // 05: Move from a gun's card: the gun in hand by another free hydrant; a click moves it and the tool closes.
            net = Design.Document.Snow;
            var mover = net.GunOn(hs[1].Id);
            if (mover == null) { Debug.LogError("[SnowPlaceShots] the sweep left hydrant 1 without a gun"); Application.Quit(1); yield break; }
            SnowCardAction(SnowCards.Key(mover.Id), mover.Id.Value, SnowCards.MoveAction);
            if (!(_tools.Active is SnowGunTool move) || move.MovingKey != mover.Id.Value) { Debug.LogError("[SnowPlaceShots] Move didn't pick the gun up"); Application.Quit(1); yield break; }
            var target = Beside(Chain(hs[7]), 5);
            LookAt(target, 70, yaw, 45);
            for (int k = 0; k < 5; k++) { _tools.Tick(GroundInput(target)); yield return null; }
            yield return Shot(dir, "05-move-in-hand");
            before = Design.Revision;
            ClickAt(target);
            for (int k = 0; k < 5; k++) yield return null;
            var moved = Design.Document.Snow.FindGun(mover.Id);
            Debug.Log($"[SnowPlaceShots] 05b-moved ({Design.Revision - before} step): hooked to hydrant 7 {moved != null && moved.Hydrant == hs[7].Id}; "
                      + $"hydrant 1 free {Design.Document.Snow.GunOn(hs[1].Id) == null}; the tool closed {_tools.Active == null}");
            LogSnowCount("05b-moved");
            _toolScripted = false;
            Debug.Log("[SnowPlaceShots] done");
            Application.Quit(0);
        }

        bool _holdSweep;

        /// <summary>Keeps the button "held" while a picture is taken, so the swept guns stay in hand.</summary>
        IEnumerator HoldSweep(SnowGunTool tool, Vector2 at)
        {
            _holdSweep = true;
            while (_holdSweep)
            {
                var i = GroundInput(at, drag: true);
                i.Screen = new Vector2(600, 0);
                _tools.Tick(i);
                yield return null;
            }
        }
    }
}
