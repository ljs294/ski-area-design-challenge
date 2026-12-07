using System;
using System.Collections;
using System.IO;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation;
using MountainPlanner.Simulation;
using MountainPlanner.UI.Hud;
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
            if (i >= 0 && i + 1 < args.Length)
                StartCoroutine(Array.IndexOf(args, "-snowplanshot") >= 0 ? SnowPlanShots(args[i + 1]) : GunShots(args[i + 1], Array.IndexOf(args, "-menushot") >= 0));
        }

        IEnumerator GunShots(string dir, bool menuOnly)
        {
            Directory.CreateDirectory(dir);
            StartCoroutine(QuitAfter(1500));   // never hold the GPU past 25 minutes
            float give = Time.unscaledTime + 900;
            while (!_gunLineDone && Time.unscaledTime < give) yield return null;
            var guns = Design?.Document?.Snow?.Guns;
            if (!_gunLineDone || guns == null || guns.Count == 0) { Debug.LogError("[GunShots] no test line"); Application.Quit(1); yield break; }
            if (Camera != null) Camera.InputEnabled = false;
            _scriptedRun = true;
            if (menuOnly)
            {
                // Finding F2 alone, for a window as small as the owner's: the Grooming row's menu, then quit.
                for (int i = 0; i < 120; i++) yield return null;
                yield return GroomMenuShot(dir, "14-grooming-menu-small-window");
                Debug.Log("[GunShots] done");
                Application.Quit(0);
                yield break;
            }
            guns = guns.Where(g => !_gunLineBranchGuns.Contains(g.Id.Value)).ToList();   // the main line's (round 3 added branches)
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
                LogRun($"morning {night}");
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

            // Round 3 (the owner's findings, 2026-12-02).
            // F7: the two branch lines and their guns, the pipes shown.
            {
                var f = _simNow?.GunFigures;
                int made = 0;
                if (f != null) for (int i = 0; i < f.Ids.Length; i++) if (_gunLineBranchGuns.Contains(f.Ids[i]) && f.SeasonFt3[i] > 0) made++;
                Debug.Log($"[GunShots] branches: {made} of {_gunLineBranchGuns.Count} branch guns have made snow");
                Hud.SetToolbox(true);
                Hud.SetToolboxTab("snow");
                LookAt(_gunLineBranchAt, 200, Yaw(_gunLineUp) + 20, 50);
                yield return Shot(dir, "12-branch-lines");
                Hud.SetToolbox(false);
            }
            // F3: the run's line in focus, seen along the run across the guns' piles.
            if (_gunLineRun != 0)
            {
                ulong row = TrailRowOf(_gunLineRun, 0);
                Hud.OpenTrailCardFor(row);
                FocusTrailRow(row);
                for (int i = 0; i < 30; i++) yield return null;
                LookAt(_gunLineRunMid, 230, Yaw(_gunLineUp) + 8, 14);
                yield return Shot(dir, "13-trail-line-across-whales");
                LookAt(_gunLineRunMid, 320, Yaw(_gunLineUp) + 60, 40);
                yield return Shot(dir, "13b-trail-line-from-above");
                Hud.CloseTrailCardForCapture();
            }
            // F2: the Grooming row's menu.
            yield return GroomMenuShot(dir, "14-grooming-menu");
            // F4, F6: the run the crews pushed into a ribbon, along it and from above; then the Grooming tab's rows and
            // its Equipment table (F5: the Day column).
            LogRun("pictures");
            LookAt(_gunLineRunMid, 230, Yaw(_gunLineUp) + 8, 14);
            yield return Shot(dir, "15-run-after-the-push");
            LookAt(_gunLineRunMid, 330, Yaw(_gunLineUp) + 60, 42);
            yield return Shot(dir, "15b-run-after-the-push-above");
            Hud.SetAnalysis(true);
            Hud.SetAnalysisTab("grooming");
            Hud.ShowGroomingForCapture(false, false, GroomFilter.All);
            for (int i = 0; i < 60; i++) yield return null;
            yield return Shot(dir, "16-grooming-rows");
            Hud.ShowGroomingForCapture(true, false, GroomFilter.All);
            for (int i = 0; i < 60; i++) yield return null;
            yield return Shot(dir, "17-grooming-equipment");
            Hud.SetAnalysis(false);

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

        /// <summary>Analysis › Grooming with the first row's Grooming menu open, where it sits logged first (finding F2).</summary>
        IEnumerator GroomMenuShot(string dir, string name)
        {
            Hud.SetAnalysis(true);
            Hud.SetAnalysisTab("grooming");
            Hud.ShowGroomingForCapture(false, false, GroomFilter.All);
            for (int i = 0; i < 60; i++) yield return null;
            string opened = Hud.GroomMenuForCapture(true);
            for (int i = 0; i < 20; i++) yield return null;
            Debug.Log($"[GunShots] grooming menu: {(opened == null ? "no trail row" : Hud.GroomMenuForCapture(false))}");
            yield return Shot(dir, name);
            Hud.SetAnalysis(false);
        }

        /// <summary>The run under the guns as the worker has it: its label, cover, whether it is open, and its grooming row.</summary>
        void LogRun(string when)
        {
            var s = _simNow;
            if (s == null || _gunLineRun == 0) return;
            for (int k = 0; k < s.TrailCount; k++)
            {
                if (s.TrailIds[k] != _gunLineRun) continue;
                var g = s.Grooming;
                Debug.Log($"[GunShots] {when}: Gun Run {s.TrailLabelAt(k)}, cover {s.TrailCoverPct[k]} %, walk {s.TrailWalkFtAt(k)} ft; " +
                          $"grooming {g.Job[k]} {g.State[k]} (last night {g.LastState[k]}), need {g.NeedMin[k]} min; day crews {g.CrewsDay}, any closed {g.AnyClosed}");
            }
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
