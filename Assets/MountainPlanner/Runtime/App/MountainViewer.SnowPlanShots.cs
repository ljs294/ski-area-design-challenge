using System.Collections;
using System.IO;
using System.Linq;
using MountainPlanner.Presentation;
using MountainPlanner.Simulation;
using MountainPlanner.UI.Tools;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// -gunshots &lt;folder&gt; -snowplanshot (task 4.16 commit 3 review), with -gunline: the clock runs into the night until the
    /// branch lines' Auto guns make snow (or a face day passes), then Gun Run's card with its Snowmaking row and live line, a
    /// branch gun's card (its trail, why it waits or runs), the same card an hour after Gun Run's Make snow is turned off,
    /// and the Snow gun tool's New guns default. Every number in the log comes from the worker's snapshot.
    /// </summary>
    public sealed partial class MountainViewer
    {
        IEnumerator SnowPlanShots(string dir)
        {
            Directory.CreateDirectory(dir);
            StartCoroutine(QuitAfter(900));   // never hold the GPU past 15 minutes
            float give = Time.unscaledTime + 600;
            while (!_gunLineDone && Time.unscaledTime < give) yield return null;
            var guns = Design?.Document?.Snow?.Guns;
            if (!_gunLineDone || guns == null || _gunLineBranchGuns.Count == 0 || _gunLineRun == 0)
            {
                Debug.LogError("[SnowPlanShots] no test line with branches and a run");
                Application.Quit(1);
                yield break;
            }
            if (Camera != null) Camera.InputEnabled = false;
            _scriptedRun = true;

            // The pins by day (owner 2026-12-06): a loose ground gun out on the run (no hydrant in reach: red with "!"),
            // then the line from 250 m at noon, and the same with one pin hovered.
            var loose = _gunLineRunMid + _gunLineUp * 40;
            var added = Design.Submit(new Domain.Design.AddSnowGuns(Design.Revision, Domain.Design.GunModel.Ground,
                new[] { Domain.Design.PointMm.FromMetres(loose.x, loose.y) }), null);
            Debug.Log($"[SnowPlanShots] loose ground gun: {(added.Accepted ? "placed" : added.Reason)}");
            Hud.SetToolbox(false);
            LookAt(_gunLineRunMid, 250, Yaw(_gunLineUp) + 40, 35);
            for (int i = 0; i < 240; i++) yield return null;   // the worker's solve and the pins' next build
            yield return Shot(dir, "17-pins-by-day");
            _snowIconShotHover = guns.First(g => g.Id.Value == _gunLineBranchGuns[0]).Id;
            for (int i = 0; i < 10; i++) yield return null;
            yield return Shot(dir, "17b-pin-hovered-by-day");
            _snowIconShotHover = Domain.Design.SnowId.None;

            // Into the night until a branch gun (Auto) makes snow, or a face day goes by.
            SendSim(SimCommandKind.Resume);
            SendSim(SimCommandKind.SetSpeed, 4);
            long start = _simNow?.FaceMs ?? 0;
            float until = Time.unscaledTime + 420;
            while (Time.unscaledTime < until)
            {
                var f = _simNow?.GunFigures;
                int running = 0;
                if (f != null) for (int i = 0; i < f.Ids.Length; i++) if (_gunLineBranchGuns.Contains(f.Ids[i]) && f.SnowNowFt3[i] > 0) running++;
                if (running > 0) break;
                if (_simNow != null && _simNow.FaceMs - start > SimWorld.DayMs) break;
                yield return null;
            }
            SendSim(SimCommandKind.Pause);
            for (int i = 0; i < 60; i++) yield return null;
            LogAuto("night");
            // The branch gun to show: one whose snow lands on Gun Run (else the first branch gun).
            var figs = _simNow?.GunFigures;
            ulong pick = _gunLineBranchGuns[0];
            if (figs != null)
                for (int i = 0; i < figs.Ids.Length; i++)
                    if (_gunLineBranchGuns.Contains(figs.Ids[i]) && figs.Trail[i] == _gunLineRun) { pick = figs.Ids[i]; break; }
            var branch = guns.First(g => g.Id.Value == pick);

            // Gun Run's card, More details: the Snowmaking row and its live line.
            ulong row = TrailRowOf(_gunLineRun, 0);
            Hud.OpenTrailCardFor(row);
            Hud.SetTrailCardMoreForTest(true);
            FocusTrailRow(row);
            for (int i = 0; i < 30; i++) yield return null;
            Debug.Log($"[SnowPlanShots] Gun Run: {TrailSnowmakingNow(_gunLineRun)}; live: {TrailSnowmakingLiveLine(row) ?? "(none)"}; reset: {TrailGunResetLine(row) ?? "(none)"}");
            LookAt(_gunLineRunMid, 260, Yaw(_gunLineUp) + 40, 40);
            yield return Shot(dir, "18-trail-card-snowmaking");
            Hud.SetTrailCardMoreForTest(false);
            Hud.CloseTrailCardForCapture();

            // A branch gun's card: its trail and its Auto state.
            ShowWaterCardFor(UI.Tools.SnowCards.Key(branch.Id));
            LookAt(Xz(branch.At), 120, Yaw(_gunLineUp) + 30, 45);
            for (int i = 0; i < 180; i++) yield return null;   // the screen's solve answers ("Now")
            yield return Shot(dir, "19-branch-gun-card");
            Hud.CloseWaterCardIfOpen();

            // The map pins (owner 2026-12-06): the Snow guns layer on, Snow pipes off, from 250 m (pins whole past 152 m).
            Hud.SetToolbox(false);
            LookAt(_gunLineRunMid, 250, Yaw(_gunLineUp) + 40, 35);
            for (int i = 0; i < 60; i++) yield return null;
            yield return Shot(dir, "22-gun-icons-pipes-off");
            _layers.Set(MapLayers.SnowPipes, true);
            Hud.SetLayer(MapLayers.SnowPipes, true);
            for (int i = 0; i < 30; i++) yield return null;
            yield return Shot(dir, "23-gun-icons-pipes-on");
            // From a spot where a ridge stands between the camera and the line (searched on the ground, as the names' sight
            // test does): with the depth test on, then off, so the two pictures show what the ground hides.
            if (RidgeView(Xz(branch.At), out var eye, out float lookYaw, out float lookPitch))
            {
                Camera.FlyFrom(_resort.Root.transform.TransformPoint(eye), lookYaw, lookPitch);
                for (int i = 0; i < 60; i++) yield return null;
                yield return Shot(dir, "24-pipes-behind-terrain");
                _snowView.Occlude = false;
                _snowIcons.Occlude = false;
                for (int i = 0; i < 5; i++) yield return null;
                yield return Shot(dir, "24b-same-without-the-depth-test");
                _snowView.Occlude = true;
                _snowIcons.Occlude = true;
            }
            else Debug.LogWarning("[SnowPlanShots] no viewpoint with a ridge in front of the line");
            _layers.Set(MapLayers.SnowPipes, false);
            Hud.SetLayer(MapLayers.SnowPipes, false);

            // Make snow off on Gun Run (SM-02 v5): every gun on it goes Off in the same step (red, no plume).
            Debug.Log($"[SnowPlanShots] guns on Gun Run before: {GunsOnTrail(row).Count}");
            string refused = ChooseTrailSnowmaking(row, false, null, null);
            Debug.Log($"[SnowPlanShots] Make snow off: {refused ?? "done"}; " +
                      $"guns now {string.Join(", ", GunsOnTrail(row).Select(g => Design.Document.Snow.FindGun(g).Override))}");
            long hour = (_simNow?.FaceMs ?? 0) / SimWorld.HourMs;
            SendSim(SimCommandKind.Resume);
            float wait = Time.unscaledTime + 120;
            while (Time.unscaledTime < wait && (_simNow?.FaceMs ?? 0) / SimWorld.HourMs < hour + 2) yield return null;
            SendSim(SimCommandKind.Pause);
            for (int i = 0; i < 60; i++) yield return null;
            LogAuto("make snow off");
            ShowWaterCardFor(UI.Tools.SnowCards.Key(branch.Id));
            LookAt(Xz(branch.At), 120, Yaw(_gunLineUp) + 30, 45);
            for (int i = 0; i < 180; i++) yield return null;
            yield return Shot(dir, "20-branch-gun-make-snow-off");
            Hud.CloseWaterCardIfOpen();
            LookAt(_gunLineRunMid, 250, Yaw(_gunLineUp) + 40, 35);
            for (int i = 0; i < 60; i++) yield return null;
            yield return Shot(dir, "25-make-snow-off-icons");

            // One gun set back to Auto by hand: it runs by the weather; the trail card warns 1 was set by hand.
            var hand = Design.Submit(new Domain.Design.SetGunOverride(Design.Revision, new[] { branch.Id }, Domain.Design.GunOverride.Auto), null);
            Debug.Log($"[SnowPlanShots] hand Auto: {(hand.Accepted ? "done" : hand.Reason)}; reset: {TrailGunResetLine(row) ?? "(none)"}");
            hour = (_simNow?.FaceMs ?? 0) / SimWorld.HourMs;
            SendSim(SimCommandKind.Resume);
            wait = Time.unscaledTime + 120;
            while (Time.unscaledTime < wait && (_simNow?.FaceMs ?? 0) / SimWorld.HourMs < hour + 2) yield return null;
            SendSim(SimCommandKind.Pause);
            for (int i = 0; i < 60; i++) yield return null;
            LogAuto("hand auto");
            LookAt(Xz(branch.At), 250, Yaw(_gunLineUp) + 40, 35);
            for (int i = 0; i < 30; i++) yield return null;
            yield return Shot(dir, "26-hand-auto-icons");
            Hud.OpenTrailCardFor(row);
            Hud.SetTrailCardMoreForTest(true);
            for (int i = 0; i < 30; i++) yield return null;
            yield return Shot(dir, "27-trail-card-reset-warning");
            Hud.SetTrailCardMoreForTest(false);
            Hud.CloseTrailCardForCapture();

            // The Snow gun tool: New guns defaults to Auto.
            Hud.SetToolbox(true);
            Hud.SetToolboxTab("snow");
            _toolScripted = true;
            _tools.Choose(SnowGunTool.ToolId);
            for (int i = 0; i < 45; i++) yield return null;
            yield return Shot(dir, "21-gun-tool-new-guns-auto");   // pipes show with the tool in hand
            _tools.Close();
            _toolScripted = false;
            Hud.SetToolbox(false);
            Debug.Log("[SnowPlanShots] done");
            Application.Quit(0);
        }

        /// <summary>The camera spot 35 m over the ground (clear of the trees), 400 to 2,400 m from <paramref name="at"/>, from
        /// which the ground hides the most snow guns with its ridge well in front of them (160 m or more: past the slack the
        /// pipes' depth test allows); false unless it hides at least half. Local to the resort, with the yaw and pitch that
        /// look at <paramref name="at"/>.</summary>
        bool RidgeView(Vector2 at, out Vector3 eye, out float yaw, out float pitch)
        {
            var s = _resort.Surface;
            var guns = Design.Document.Snow.Guns;
            var tops = new Vector3[guns.Count];
            for (int i = 0; i < tops.Length; i++)
            {
                float x = (float)guns[i].At.XMetres, z = (float)guns[i].At.YMetres;
                tops[i] = new Vector3(x, s.HeightAt(x, z) + 6, z);
            }
            int best = 0;
            float bestD = 0, bestA = 0;
            eye = default;
            foreach (float d in new[] { 400f, 600f, 900f, 1300f, 1800f, 2400f })
                for (int a = 0; a < 360; a += 10)
                {
                    var xz = at + new Vector2(Mathf.Sin(a * Mathf.Deg2Rad), Mathf.Cos(a * Mathf.Deg2Rad)) * d;
                    float g = s.HeightAt(xz.x, xz.y);
                    if (float.IsNaN(g)) continue;
                    var from = new Vector3(xz.x, g + 35, xz.y);
                    int hidden = 0;
                    foreach (var top in tops)
                        if (UI.LabelSight.Hidden(from, top, s) && RidgeInFront(from, top, s) >= 160f) hidden++;
                    if (hidden <= best) continue;
                    best = hidden; bestD = d; bestA = a; eye = from;
                }
            yaw = pitch = 0;
            if (best * 2 < tops.Length) return false;
            var target = new Vector3(at.x, s.HeightAt(at.x, at.y) + 2, at.y);
            var to = target - eye;
            yaw = Yaw(new Vector2(to.x, to.z));
            pitch = -Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
            Debug.Log($"[SnowPlanShots] ridge view: {bestD:F0} m out at {bestA:F0} degrees, eye {eye}, pitch {pitch:F1}, " +
                      $"the ground hides {best} of {tops.Length} guns");
            return true;
        }

        /// <summary>How far in front of <paramref name="target"/> the ground first cuts the sight line from
        /// <paramref name="eye"/> (metres; 0 when it never does).</summary>
        static float RidgeInFront(Vector3 eye, Vector3 target, World.ITerrainSurface s)
        {
            float length = Vector3.Distance(eye, target);
            for (int k = 1; k < 64; k++)
            {
                var p = Vector3.Lerp(eye, target, k / 64f);
                float ground = s.HeightAt(p.x, p.z);
                if (!float.IsNaN(ground) && ground > p.y + 2) return length * (1 - k / 64f);
            }
            return 0;
        }

        void LogAuto(string when)
        {
            var f = _simNow?.GunFigures;
            if (f == null) { Debug.Log($"[SnowPlanShots] {when}: no gun figures"); return; }
            for (int i = 0; i < f.Ids.Length; i++)
                Debug.Log($"[SnowPlanShots] {when}: gun {f.Ids[i]}{(_gunLineBranchGuns.Contains(f.Ids[i]) ? " (branch, Auto)" : "")} trail {f.Trail[i]} " +
                          $"auto {(SimWorld.AutoWhy)f.AutoWhy[i]} step {f.Step[i]} {f.SnowNowFt3[i]:F0} ft3/h, {f.RunHours[i]} h");
            var t = _simNow.TrailSnowmaking;
            if (t != null)
                for (int k = 0; k < t.TrailIds.Length; k++)
                    Debug.Log($"[SnowPlanShots] {when}: trail {t.TrailIds[k]} {t.Guns[k]} guns, {t.AutoRunning[k]} Auto running, " +
                              $"{t.AtTargetPermille[k] / 10} % at {t.TargetIn[k]} in{(t.Measured[k] ? "" : " (not measured)")}");
        }
    }
}
