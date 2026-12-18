using System;
using System.Collections;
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
    /// Bug Bash 2 BB105, a review flag: <c>-snowremoveshots &lt;folder&gt;</c> takes snowmaking parts out by script on whatever
    /// game opens with a network (<c>-drawnresort -gunline</c>, or a save with <c>-continue</c>), a picture at each step: a
    /// water line's card with its two Remove buttons, a gun's card, the gun gone by its card's Remove, the Remove tool with
    /// a gun lit, a line selected with what goes with it, the line and its guns gone, and one undo putting them back. Each
    /// log line beside a picture counts the network as the design holds it. Nothing is saved.
    /// </summary>
    public sealed partial class MountainViewer
    {
        /// <summary>The part "under the pointer" for a scripted Remove tool (there is no mouse in a scripted run).</summary>
        SnowId _scriptedSnowUnder;

        void StartSnowRemoveShots(string[] args)
        {
            int i = Array.IndexOf(args, "-snowremoveshots");
            if (i >= 0 && i + 1 < args.Length) StartCoroutine(SnowRemoveShots(args[i + 1], args));
        }

        void LogSnowCount(string shot)
        {
            var net = Design.Document.Snow;
            int hydrants = net.Nodes.Count(n => n.Kind == SnowNodeKind.Hydrant);
            Debug.Log($"[SnowRemoveShots] {shot}: {net.Pipes.Count} water lines, {hydrants} hydrants, {net.Guns.Count} guns "
                      + $"({net.Guns.Count(g => g.Hydrant.IsNone)} unhooked), {net.Houses.Count} pump houses; revision {Design.Revision}");
        }

        IEnumerator SnowRemoveShots(string dir, string[] args)
        {
            Directory.CreateDirectory(dir);
            StartCoroutine(QuitAfter(1200));
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _tools == null || Design == null) yield return null;
            Ground.Start();
            float give = Time.unscaledTime + 300;
            while (!Ground.Ready && Time.unscaledTime < give) yield return null;
            if (!Ground.Ready) { Debug.LogError("[SnowRemoveShots] the ground lattice never came ready"); Application.Quit(1); yield break; }
            if (Array.IndexOf(args, "-gunline") >= 0) while (!_gunLineDone) yield return null;
            while (_simToRunning) yield return null;
            Lighting.SetTime(Lighting.Clock.Now.WithSecondOfDay(11 * 3600 + 30 * 60));
            if (Camera != null) Camera.InputEnabled = false;
            for (int i = 0; i < 120; i++) yield return null;

            // The water line with the most guns on its hydrants.
            var net = Design.Document.Snow;
            SnowPipe pipe = null;
            SnowRemoval takes = default;
            foreach (var p in net.Pipes)
            {
                var t = SnowRemoval.Of(net, p.Id);
                if (pipe == null || t.Guns.Count > takes.Guns.Count) { pipe = p; takes = t; }
            }
            if (pipe == null || takes.Guns.Count < 3) { Debug.LogError("[SnowRemoveShots] no water line with three guns in this game"); Application.Quit(1); yield break; }
            double length = SnowGeometry.Length(pipe.Route);
            var mid = Xz(SnowGeometry.At(pipe.Route, length / 2));
            var up = (Xz(pipe.Route[pipe.Route.Count - 1]) - Xz(pipe.Route[0])).normalized;
            float view = Mathf.Clamp((float)(length / 1000) * 0.9f, 150, 700);
            LogSnowCount("00-start");
            Debug.Log($"[SnowRemoveShots] the line: {takes.Name}, {length / 304.8:N0} ft; removing it {takes.Takes(true)} (or: {takes.Takes(false)})");

            // 01: the line's card: Remove keeping its guns, or with them.
            SetLayerForCapture(MapLayers.SnowPipes, true);
            SetLayerForCapture(MapLayers.SnowGuns, true);
            LookAt(mid, view, Yaw(up) + 30, 50);
            _snowCardAtMm = length / 2;
            ShowWaterCardFor(SnowCards.Key(pipe.Id));
            yield return Shot(dir, "01-line-card");

            // 02, 03: a gun's card, and the gun gone by its Remove.
            var gun = net.FindGun(takes.Guns[0]);
            LookAt(Xz(gun.At), 70, Yaw(up) + 30, 40);
            ShowWaterCardFor(SnowCards.Key(gun.Id));
            yield return Shot(dir, "02-gun-card");
            SnowCardAction(SnowCards.Key(gun.Id), gun.Id.Value, SnowCards.RemoveAction);
            LogSnowCount("03-gun-removed-by-its-card");
            yield return Shot(dir, "03-gun-removed-by-its-card");

            // 04: the Remove tool (Snowmaking tab, X) with a gun under the pointer, lit red; a click takes it.
            Hud.SetToolboxTab("snow");
            Hud.SetToolbox(true);
            if (!_tools.Choose(RemoveWaterTool.ToolId)) { Debug.LogError("[SnowRemoveShots] the Remove tool didn't open"); Application.Quit(1); yield break; }
            _toolScripted = true;
            var second = Design.Document.Snow.FindGun(takes.Guns[1]);
            _scriptedSnowUnder = second.Id;
            LookAt(Xz(second.At), 70, Yaw(up) + 30, 40);
            for (int i = 0; i < 5; i++) { _tools.Tick(GroundInput(Xz(second.At))); yield return null; }
            yield return Shot(dir, "04-remove-tool-gun-lit");
            ClickAt(Xz(second.At));
            LogSnowCount("04b-gun-removed-by-the-tool");

            // 05: a click on the line selects it: it and what goes with it lit, the window saying so.
            _scriptedSnowUnder = pipe.Id;
            LookAt(mid, view, Yaw(up) + 30, 50);
            ClickAt(mid);
            for (int i = 0; i < 5; i++) { _tools.Tick(GroundInput(mid)); yield return null; }
            LogSnowCount("05-line-selected");
            yield return Shot(dir, "05-line-selected");

            // 06: the second click takes it, its hydrants and its guns, as one step.
            long before = Design.Revision;
            ClickAt(mid);
            _scriptedSnowUnder = SnowId.None;
            for (int i = 0; i < 5; i++) { _tools.Tick(default); yield return null; }
            LogSnowCount($"06-line-removed ({Design.Revision - before} step)");
            for (int i = 0; i < 240 && !SnowBenchSettled(); i++) yield return null;
            yield return Shot(dir, "06-line-removed");
            _toolScripted = false;
            _tools.Close();
            Hud.SetToolbox(false);

            // 07: one undo puts the line, its hydrants and its guns back.
            Design.Undo();
            for (int i = 0; i < 240 && !SnowBenchSettled(); i++) yield return null;
            LogSnowCount("07-one-undo");
            yield return Shot(dir, "07-one-undo");
            Debug.Log("[SnowRemoveShots] done");
            Application.Quit(0);
        }
    }
}
