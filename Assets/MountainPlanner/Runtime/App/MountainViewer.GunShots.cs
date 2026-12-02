using System;
using System.Collections;
using System.IO;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation;
using MountainPlanner.Simulation;
using MountainPlanner.UI.Tools;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// -gunshots &lt;folder&gt; (task 4.16 round 2 review), with -gunline: once the test line is built, the clock runs until its
    /// guns make snow and the plumes are shot close up; then a night (to the next morning) and two more, with the whales
    /// from above and from the side, the pipes with the Toolbox shut and open on its Snow tab, a gun's card with its patch
    /// and the Snow gun tool's ghost. Every number in the log comes from the worker's snapshot.
    /// </summary>
    public sealed partial class MountainViewer
    {
        bool _gunLineDone;

        void StartGunShots(string[] args)
        {
            int i = Array.IndexOf(args, "-gunshots");
            if (i >= 0 && i + 1 < args.Length) StartCoroutine(GunShots(args[i + 1]));
        }

        IEnumerator GunShots(string dir)
        {
            Directory.CreateDirectory(dir);
            StartCoroutine(QuitAfter(1500));   // never hold the GPU past 25 minutes
            float give = Time.unscaledTime + 900;
            while (!_gunLineDone && Time.unscaledTime < give) yield return null;
            var guns = Design?.Document?.Snow?.Guns;
            if (!_gunLineDone || guns == null || guns.Count == 0) { Debug.LogError("[GunShots] no test line"); Application.Quit(1); yield break; }
            if (Camera != null) Camera.InputEnabled = false;
            _scriptedRun = true;
            var gun = guns.FirstOrDefault(g => g.Model == GunModel.Stick20) ?? guns[0];
            var at = Xz(gun.At);
            float aim = gun.AimCentideg / 100f;
            float reach = (float)(GunCatalog.Spec(gun.Model).ThrowFt * 0.3048 * GunStencil.PeakShare);
            var patch = at + new Vector2(Mathf.Sin(aim * Mathf.Deg2Rad), Mathf.Cos(aim * Mathf.Deg2Rad)) * reach;
            var line = (at + Xz(guns[guns.Count - 1].At)) / 2;

            // 1. Running: the clock goes until most guns make snow.
            SendSim(SimCommandKind.Resume);
            SendSim(SimCommandKind.SetSpeed, 4);
            float until = Time.unscaledTime + 420;
            while (Time.unscaledTime < until)
            {
                var f = _simNow?.GunFigures;
                int making = 0;
                if (f != null) for (int i = 0; i < f.Ids.Length; i++) if (f.SnowNowFt3[i] > 0) making++;
                if (making * 2 > guns.Count) break;
                yield return null;
            }
            SendSim(SimCommandKind.Pause);
            for (int i = 0; i < 60; i++) yield return null;
            LogGuns("running");
            LookAt(at, 45, aim + 90, 12);
            yield return Shot(dir, "01-plume-side");
            // The fan guns (4.33's models): the carriage and the tower, side on.
            foreach (var (model, tag) in new[] { (GunModel.SuperLynx, "02-fan-carriage"), (GunModel.SuperLynxTower, "02-fan-tower") })
            {
                var fan = guns.FirstOrDefault(g => g.Model == model);
                if (fan == null) continue;
                float fanAim = fan.AimCentideg / 100f;
                LookAt(Xz(fan.At), 40, fanAim + 75, 14);
                yield return Shot(dir, tag);
            }

            // 2. One night, then two more: the whales.
            for (int night = 1; night <= 3; night++)
            {
                long before = _simNow.Tick;
                SendSim(SimCommandKind.Resume);
                SendSim(SimCommandKind.SkipToMorning);
                while (_simNow.Tick == before || _simNow.Skip != SkipKind.None) yield return null;
                SendSim(SimCommandKind.Pause);
                for (int i = 0; i < 120; i++) yield return null;
                LogGuns($"morning {night}");
                if (night == 2) continue;
                // On to midday for the light (the guns may run on through a cold morning).
                SendSim(SimCommandKind.Resume);
                SendSim(SimCommandKind.SetSpeed, 4);
                float noon = Time.unscaledTime + 240;
                while (_simNow.FaceMs % SimWorld.DayMs < 12 * 3_600_000L && Time.unscaledTime < noon) yield return null;
                SendSim(SimCommandKind.Pause);
                for (int i = 0; i < 60; i++) yield return null;
                string n = night == 1 ? "03" : "06";
                LookAt(line, 260, aim + 30, 45);
                yield return Shot(dir, $"{n}-line-night{night}");
                LookAt(patch, 70, aim + 90, 10);
                yield return Shot(dir, $"{(night == 1 ? "04" : "07")}-whale-side-night{night}");
                SetLayerForCapture(MapLayers.SnowDepth, true);
                LookAt(line, 260, aim + 30, 45);
                yield return Shot(dir, $"{(night == 1 ? "05" : "08")}-line-depth-night{night}");
                SetLayerForCapture(MapLayers.SnowDepth, false);
            }

            // 3. The pipes: none with the Toolbox shut (above), on the ground with it open on its Snow tab.
            Hud.SetToolbox(true);
            Hud.SetToolboxTab("snow");
            LookAt(line, 200, aim + 30, 40);
            yield return Shot(dir, "09-pipes-snow-tab");
            Hud.SetToolbox(false);

            // 4. A gun's card and its patch.
            ShowWaterCardFor(SnowCards.Key(gun.Id));
            LookAt(patch, 120, aim + 30, 45);
            yield return Shot(dir, "10-gun-card-patch");
            Hud.CloseWaterCardIfOpen();

            // 5. Placing: the ghost beside the line, on the open side.
            Hud.SetToolbox(true);
            Hud.SetToolboxTab("snow");
            _toolScripted = true;
            _tools.Choose(SnowGunTool.ToolId);
            var side = new Vector2(Mathf.Sin((aim + 180) * Mathf.Deg2Rad), Mathf.Cos((aim + 180) * Mathf.Deg2Rad));
            var hover = (at + Xz(guns[1].At)) / 2 + side * 6;
            for (int i = 0; i < 30; i++) { _tools.Tick(GroundInput(hover)); yield return null; }
            LookAt(hover, 60, aim + 150, 30);
            for (int i = 0; i < 45; i++) { _tools.Tick(GroundInput(hover)); yield return null; }
            yield return Shot(dir, "11-placing-ghost");
            _tools.Close();
            _toolScripted = false;
            Hud.SetToolbox(false);
            Debug.Log("[GunShots] done");
            Application.Quit(0);
        }

        void LogGuns(string when)
        {
            var f = _simNow?.GunFigures;
            if (f == null) { Debug.Log($"[GunShots] {when}: no gun figures"); return; }
            for (int i = 0; i < f.Ids.Length; i++)
                Debug.Log($"[GunShots] {when}: gun {f.Ids[i]} step {f.Step[i]} why {f.Why[i]} {f.GpmNow[i]} gpm, {f.SnowNowFt3[i]:F0} ft3/h now, " +
                          $"tonight {f.TonightFt3[i]:F0} ft3, season {f.SeasonFt3[i]:F0} ft3, {f.RunHours[i]} h");
        }
    }
}
