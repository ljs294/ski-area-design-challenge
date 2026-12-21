using System;
using System.Collections;
using System.IO;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Snowmaking;
using MountainPlanner.Simulation;
using MountainPlanner.UI.Tools;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Bug Bash 2 BB123, a review flag: <c>-snowreadshots &lt;folder&gt;</c> on whatever game opens with a snowmaking network
    /// (a save with <c>-continue</c>, or <c>-drawnresort -gunline</c>). It puts the pointer on the busiest stretch of pipe
    /// and logs the readout line (and checks its flow and pressure against the answer) with the Snow pipes layer; then
    /// (part 2) opens Analysis › Snowmaking and checks what it locks (Snow depth, the pipes and guns, the weather off), shows
    /// the whole network plain with the guns' patches, then each map with the readout on that stretch, Water pressure again
    /// with All Guns, and checks that closing the tab puts the layers back; opens the card of the gun furthest from its pump
    /// house, logs its "Why this pressure" rows and that they add up, and presses Show path; shows the snow guns as dots and
    /// as pins (and a gun over the pipe limit, if any, with its "!"); and last the Lifts row off over a lift (BB127: the
    /// lift stays, its map line goes). The gun-icon choice is made for the run only (never written to the settings, which
    /// every build on this PC shares), and the run fails if the setting's key was written. Nothing is saved.
    /// </summary>
    public sealed partial class MountainViewer
    {
        void StartSnowReadShots(string[] args)
        {
            int i = Array.IndexOf(args, "-snowreadshots");
            if (i >= 0 && i + 1 < args.Length) StartCoroutine(SnowReadShots(args[i + 1], args));
        }

        /// <summary>The pointer onto a world point, as the fixed pointer of a picture run (a fraction of the screen).</summary>
        bool PointAtForCapture(Vector3 world)
        {
            var cam = Camera != null ? Camera.GetComponent<UnityEngine.Camera>() : null;
            if (cam == null) return false;
            var s = cam.WorldToScreenPoint(world);
            if (s.z <= 0) return false;
            _pointer = new Vector2(s.x / Screen.width, s.y / Screen.height);
            return true;
        }

        IEnumerator SnowReadShots(string dir, string[] args)
        {
            Directory.CreateDirectory(dir);
            StartCoroutine(QuitAfter(900));
            bool hadKey = SettingsStore.Has("SnowGunDots");
            bool dotsBefore = MapOptions.GunDots;
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _tools == null || Design == null || Hud == null) yield return null;
            Ground.Start();
            float give = Time.unscaledTime + 300;
            while (!Ground.Ready && Time.unscaledTime < give) yield return null;
            if (!Ground.Ready) { Debug.LogError("[SnowReadShots] the ground lattice never came ready"); Application.Quit(1); yield break; }
            if (Array.IndexOf(args, "-gunline") >= 0) while (!_gunLineDone) yield return null;
            while (_simToRunning) yield return null;
            if (Camera != null) Camera.InputEnabled = false;
            for (int i = 0; i < 120; i++) yield return null;
            var net = Design.Document.Snow;
            if (net.IsEmpty) { Debug.LogError("[SnowReadShots] this game has no snowmaking network"); Application.Quit(1); yield break; }

            SendSim(SimCommandKind.Pause);
            yield return PumpCheckSettle("as the game opened (paused)");
            var sol = _simNow?.Snowmaking;
            if (sol == null || !sol.Solved) { Debug.LogError("[SnowReadShots] no solved answer"); Application.Quit(1); yield break; }
            bool ok = true;
            // With no gun running nothing moves: the tab's All Guns answer (the Guns dropdown, shared with Check network),
            // asked for while the tab shows it, so every picture is taken in the tab.
            bool idle = sol.DemandGpm < 1;
            if (idle)
            {
                SetSnowAllGuns(true);
                SetSnowMapForCapture(SnowMap.None);
                float until = Time.unscaledTime + 30;
                while (_simNow?.SnowCheck == null && Time.unscaledTime < until) yield return null;
                sol = _simNow?.SnowCheck ?? sol;
                Debug.Log($"[SnowReadShots] no gun was running: the every-gun answer, {sol.DemandGpm:0} gpm");
            }
            {
                // BB122: what the every-gun answer (or the plan's) does with the guns: running, waiting their turn, short.
                int run = 0, turn = 0, shortP = 0, problems = 0;
                foreach (var st in sol.GunStates)
                {
                    if (st == GunState.Running || st == GunState.RunningWarm) run++;
                    else if (st == GunState.Waiting) turn++;
                    else if (st == GunState.ShortOfPressure) shortP++;
                }
                foreach (var d in sol.Diagnostics) if (!d.IsWarning) problems++;
                Debug.Log($"[SnowReadShots] guns: {sol.GunStates.Length}, running {run}, waiting their turn {turn}, short of pressure {shortP}; {problems} problems, {sol.Diagnostics.Length} diagnostics");
            }

            // A spot on a line with water moving, as far as can be from any gun or node, so the pointer is on the line and
            // not on a gun's pin (the tab shows the guns): every stretch over 30 m carrying 50 gpm or more, sampled.
            SnowPipe busy = null;
            SnowProfile.Stretch most = default;
            double atMm = 0, clearest = -1;
            foreach (var p in net.Pipes.OrderBy(p => p.Id.Value))
                foreach (var st in SnowProfile.Stretches(sol, p))
                {
                    if (st.ToMm - st.FromMm <= 30000 || Math.Abs(st.Gpm) < 50) continue;
                    for (int k = 1; k < 20; k++)
                    {
                        double m = st.FromMm + (st.ToMm - st.FromMm) * k / 20.0;
                        var at = SnowGeometry.At(p.Route, m);
                        double near = double.MaxValue;
                        foreach (var gun in net.Guns) near = Math.Min(near, Math.Sqrt(at.DistanceSquared(gun.At)));
                        foreach (var nd in net.Nodes) near = Math.Min(near, Math.Sqrt(at.DistanceSquared(nd.At)));
                        if (near > clearest) { clearest = near; atMm = m; busy = p; most = st; }
                    }
                }
            if (busy == null) { Debug.LogError("[SnowReadShots] no stretch of pipe 30 m long with water moving"); Application.Quit(1); yield break; }
            Debug.Log($"[SnowReadShots] the spot: {atMm / 1000:0} m along {SnowSnap.Name(busy)}, {clearest / 1000:0} m from the nearest gun or node");
            var spot = SnowOnGround(SnowGeometry.At(busy.Route, atMm));

            string infoBefore = _layers.InfoLayerId;
            if (idle) SetSnowMapForCapture(SnowMap.None, open: false);
            SetLayerForCapture(MapLayers.SnowPipes, true);
            SetLayerForCapture(MapLayers.SnowGuns, false);
            Hud.SetToolbox(false);
            if (idle) SetSnowMapForCapture(SnowMap.None);   // the readout reads the All Guns answer in the tab
            Camera.Frame(spot, 450);
            for (int i = 0; i < 60; i++) yield return null;

            // The readout under the pointer, its words checked against the answer at that spot.
            bool ReadsTheSpot(string view)
            {
                PointAtForCapture(spot);
                var cam = Camera.GetComponent<UnityEngine.Camera>();
                var under = SnowUnder(cam, new Vector2(_pointer.Value.x * Screen.width, _pointer.Value.y * Screen.height), net, out double pickedMm);
                Debug.Log($"[SnowReadShots] {view}: pointer on {SnowSnap.Name(busy)} at {atMm / 1000:0} m; picked {(under == busy.Id ? "that line" : under.IsNone ? "nothing" : "another part")} at {pickedMm / 1000:0} m; "
                          + $"readout shown {_snowReadoutKey != 0}: \"{_snowReadoutName}\" | \"{_snowReadoutFigures}\" chip #{ColorUtility.ToHtmlStringRGB(_snowReadoutSwatch)}; "
                          + $"the answer there: {Math.Abs(most.Gpm):0} gpm, {most.FromPsi:0} to {most.ToPsi:0} psi across the stretch");
                bool good = under == busy.Id && _snowReadoutKey != 0 && _snowReadoutFigures != null
                            && _snowReadoutFigures.Contains(ToolFormat.Gpm(Math.Abs(most.Gpm))) && _snowReadoutFigures.Contains(" psi · ");
                if (!good) Debug.Log($"[SnowReadShots] FAIL: the readout on {view} does not give that stretch's flow and a pressure");
                return good;
            }
            PointAtForCapture(spot);
            for (int i = 0; i < 40; i++) yield return null;
            ok &= ReadsTheSpot(idle ? "the tab, All Guns" : "Snow pipes layer");
            yield return Shot(dir, "01-readout-snow-pipes");
            _pointer = null;

            // Part 2: Analysis › Snowmaking. It locks the ground at Snow depth, shows the pipes and guns, turns the weather off.
            SetLayerForCapture(MapLayers.SnowPipes, false);
            SetSnowMapForCapture(SnowMap.None);
            for (int i = 0; i < 30; i++) yield return null;
            bool locked = _snowTabOn && _layers.Shown == MapLayers.InfoView.SnowDepth && _layers.SnowPipesShown && _layers.SnowGunsShown
                          && !_weatherView.Enabled && _snowView != null && _snowView.Visible && _snowView.PlumesOn && _snowView.PlumeCount == net.Guns.Count
                          && _layers.InfoLayerId == infoBefore && !_layers.SnowPipesOn;
            Debug.Log($"[SnowReadShots] tab open: ground {_layers.Shown} (the player's own: {infoBefore ?? "none"}), pipes shown {_layers.SnowPipesShown}, guns shown {_layers.SnowGunsShown}, "
                      + $"weather on screen {_weatherView.Enabled}, patches {_snowView?.PlumeCount ?? 0} of {net.Guns.Count} guns, legend \"{Hud.LegendTitleForCapture}\"");
            if (!locked) Debug.Log("[SnowReadShots] FAIL: the tab does not lock what it should");
            ok &= locked;
            // The whole network in view.
            var lo = new Vector3(float.MaxValue, 0, float.MaxValue);
            var hi = new Vector3(float.MinValue, 0, float.MinValue);
            foreach (var p in net.Pipes)
                foreach (var pt in p.Route)
                {
                    var v = SnowOnGround(pt);
                    lo = Vector3.Min(lo, v);
                    hi = Vector3.Max(hi, v);
                }
            var mid = (lo + hi) * 0.5f;
            mid.y = SnowOnGround(SnowGeometry.At(busy.Route, atMm)).y;
            float span = Mathf.Clamp(Mathf.Max(hi.x - lo.x, hi.z - lo.z) * 1.15f, 600, 9000);
            Camera.Frame(mid, span);
            for (int i = 0; i < 60; i++) yield return null;
            yield return Shot(dir, "02-tab-open-plain-pipes-patches");

            // Each map, with the readout on the busy stretch.
            Camera.Frame(spot, 700);
            foreach (var (map, name) in new[] { (SnowMap.Flow, "03-water-flow"), (SnowMap.Pressure, "04-water-pressure"), (SnowMap.Friction, "05-friction-loss") })
            {
                SetSnowMapForCapture(map);
                // The camera eases to the frame: keep the pointer on the spot until the readout shows (at most 3 s).
                float until = Time.unscaledTime + 3;
                for (int i = 0; i < 40 || (_snowReadoutKey == 0 && Time.unscaledTime < until); i++)
                {
                    PointAtForCapture(spot);
                    yield return null;
                }
                bool shows = _snowView.Map == map && Hud.SnowMapShown == map;
                if (!shows) Debug.Log($"[SnowReadShots] FAIL: {map} is not on the pipes and in the HUD");
                ok &= shows & ReadsTheSpot(map.ToString());
                Debug.Log($"[SnowReadShots] {map}: legend \"{Hud.LegendTitleForCapture}\"");
                yield return Shot(dir, name);
            }
            // Water pressure with the other Guns choice: All Guns (the one choice the Check tool shares), or with no gun
            // running Current Plan, whose legend says to try All Guns.
            SetSnowMapForCapture(SnowMap.Pressure);
            SetSnowAllGuns(!idle);
            float wait = Time.unscaledTime + 30;
            while (!idle && _simNow?.SnowCheck == null && Time.unscaledTime < wait) yield return null;
            for (int i = 0; i < 40; i++) yield return null;
            bool other = idle ? !_snowCheckOn && !Hud.SnowAllGunsShown && Hud.SnowIdleShown
                              : _snowCheckOn && _simNow?.SnowCheck != null && Hud.SnowAllGunsShown;
            Debug.Log($"[SnowReadShots] {(idle ? "Current Plan" : "All Guns")}: the every-gun answer asked {_snowCheckOn}, here {_simNow?.SnowCheck != null} ({_simNow?.SnowCheck?.DemandGpm ?? 0:0} gpm), "
                      + $"HUD shows All Guns {Hud.SnowAllGunsShown}, the no-guns note {Hud.SnowIdleShown}");
            if (!other) Debug.Log("[SnowReadShots] FAIL: the Guns choice did not show its answer");
            ok &= other;
            yield return Shot(dir, idle ? "06-water-pressure-current-plan" : "06-water-pressure-all-guns");
            SetSnowAllGuns(false);
            _pointer = null;

            // Closing the tab puts the player's layers back and the weather on.
            SetSnowMapForCapture(SnowMap.None, open: false);
            for (int i = 0; i < 10; i++) yield return null;
            bool back = !_snowTabOn && _layers.InfoLayerId == infoBefore && _layers.Shown == _layers.Info && !_snowCheckOn
                        && (_snowView == null || !_snowView.Visible || _layers.SnowPipesOn);
            Debug.Log($"[SnowReadShots] tab closed: ground {_layers.Shown}, the every-gun answer asked {_snowCheckOn}, pipes shown {_snowView?.Visible ?? false}");
            if (!back) Debug.Log("[SnowReadShots] FAIL: closing the tab did not put the layers back");
            ok &= back;

            // The gun furthest from water that has a pressure: its card, why, and the path.
            var g = sol.Graph;
            SnowGun far = null;
            double farFt = -1;
            foreach (var gun in net.Guns.OrderBy(x => x.Id.Value))
            {
                int gi = sol.GunIndex(gun.Id);
                int node = gi >= 0 ? g.GunNode[gi] : -1;
                if (node < 0 || !sol.Known[node] || double.IsInfinity(g.FromWaterFt[node])) continue;
                if (g.FromWaterFt[node] > farFt) { farFt = g.FromWaterFt[node]; far = gun; }
            }
            if (far == null) { Debug.Log("[SnowReadShots] FAIL: no gun with a pressure"); ok = false; }
            else
            {
                int node = g.GunNode[sol.GunIndex(far.Id)];
                var t = SnowTrace.To(sol, node);
                var path = SnowCards.Path(net, sol, far.Id, 0);
                Debug.Log($"[SnowReadShots] the furthest gun ({farFt:0} ft of pipe from water): reached {t.Reached}, source +{t.SourcePsi:0} psi, {t.Pumps.Count} booster(s) +{t.Pumps.Sum(x => x.Psi):0} psi, "
                          + $"climb {t.ClimbFt:0} ft ({-t.ClimbPsi:0} psi), friction -{t.FrictionPsi:0.0} psi over {t.Friction.Count} line(s); sum {t.SumPsi:0.0} psi, here {t.HerePsi:0.0} psi; path {path.Count} line(s)");
                bool adds = t.Reached && Math.Abs(t.SumPsi - t.HerePsi) < 0.5 && path.Count > 0;
                if (!adds) Debug.Log("[SnowReadShots] FAIL: the rows do not add up to the pressure there, or there is no path");
                ok &= adds;
                // The card reads the plan's answer: the same trace there (an Off gun's water does not move).
                var planNow = _simNow?.Snowmaking;
                int pgi = planNow != null ? planNow.GunIndex(far.Id) : -1;
                int pnode = pgi >= 0 ? planNow.Graph.GunNode[pgi] : -1;
                var pt = SnowTrace.To(planNow, pnode);
                Debug.Log($"[SnowReadShots] the same gun on Current Plan: in the solve {pgi >= 0}, node {pnode}, known {(pnode >= 0 && planNow.Known[pnode])}, reached {pt.Reached}, "
                          + $"{pt.Pipes.Count} line(s) walked (last {(pt.Pipes.Count > 0 ? SnowSnap.Name(net.FindPipe(pt.Pipes[pt.Pipes.Count - 1])) : "none")}), {pt.Pumps.Count} booster(s), here {pt.HerePsi:0} psi");
                if (!pt.Reached && pt.EndNode >= 0)
                {
                    // Where the walk stopped, and each way out of there (BB129's diagnosis).
                    var pg = planNow.Graph;
                    int e = pt.EndNode;
                    var ways = new System.Text.StringBuilder();
                    for (int k = 0; k < pg.LinkCount; k++)
                    {
                        if (pg.A[k] != e && pg.B[k] != e) continue;
                        int o = pg.A[k] == e ? pg.B[k] : pg.A[k];
                        ways.Append($" [{pg.LinkKind[k]} {(pg.A[k] == e ? "out to" : "in from")} {pg.Kind[o]} {o}: known {planNow.Known[o]}, {planNow.LinkGpm[k]:0.##} gpm, to water {pg.FromWaterFt[o]:0} ft]");
                    }
                    Debug.Log($"[SnowReadShots] the walk stopped at node {e} ({pg.Kind[e]}, to water {pg.FromWaterFt[e]:0} ft, {planNow.GradePsi[e]:0} psi):{ways}");
                }
                string key = SnowCards.Key(far.Id);
                SetLayerForCapture(MapLayers.SnowPipes, true);   // the path lights the pipes the layer shows
                _snowCardAtMm = 0;
                ShowWaterCardFor(key);
                SnowCardAction(key, far.Id.Value, SnowCards.PathAction);
                for (int i = 0; i < 10; i++) yield return null;
                // The card reads the plan's answer: its path is the Current Plan trace's (BB129: through a loop too).
                var planPath = SnowCards.Path(net, planNow, far.Id, 0);
                bool lit = _snowView != null && planPath.Count > 0 && _snowView.PathCount == planPath.Count && Hud.WaterCardKey == key;
                Debug.Log($"[SnowReadShots] Show path pressed: card open {Hud.WaterCardKey == key}, lines lit on the map {_snowView?.PathCount ?? 0} of {planPath.Count} (All Guns: {path.Count})");
                if (!lit) Debug.Log("[SnowReadShots] FAIL: the path is not lit");
                ok &= lit;
                // The whole way in view: from the path's first line's start to the gun.
                var a = SnowOnGround(far.At);
                var first = net.FindPipe(path[0]);
                var b = first != null ? SnowOnGround(first.Route[0]) : a;
                Camera.Frame((a + b) * 0.5f, Mathf.Clamp((a - b).magnitude * 1.1f, 500, 6000));
                yield return Shot(dir, "07-why-this-pressure-and-path");
                SnowCardAction(key, far.Id.Value, SnowCards.PathAction);
                for (int i = 0; i < 5; i++) yield return null;
                bool off = _snowView.PathCount == 0;
                if (!off) Debug.Log("[SnowReadShots] FAIL: pressing Show path again left the path lit");
                ok &= off;
                Hud.CloseWaterCardIfOpen();

                // Dots, then pins, from the same place: a gun's own neighbourhood, one gun under the pointer.
                SetLayerForCapture(MapLayers.SnowGuns, true);
                Camera.Frame(a, 350);
                MapOptions.SetGunDots(true, remember: false);
                _snowIconShotHover = far.Id;
                yield return Shot(dir, "08-gun-icons-dots");
                MapOptions.SetGunDots(false, remember: false);
                yield return Shot(dir, "09-gun-icons-pins");
                _snowIconShotHover = SnowId.None;
            }

            // A gun over the pipe limit, if this network has one: its "!" on any light, and its card's row.
            var plan = _simNow?.Snowmaking ?? sol;
            var over = net.Guns.OrderBy(x => x.Id.Value).FirstOrDefault(x => GunStatus.OverLimit(plan, x, out _));
            if (over == null) Debug.Log("[SnowReadShots] no gun stands over the pipe limit in this game");
            else
            {
                GunStatus.OverLimit(plan, over, out double overPsi);
                var card = SnowCards.For(net, plan, over.Id, 0, null, false);
                string row = card?.Rows.FirstOrDefault(r => r.K == "Pipe limit").V;
                Debug.Log($"[SnowReadShots] a gun over the pipe limit: its hydrant's pipe {overPsi:0} psi; card row \"Pipe limit\" = \"{row}\"");
                bool flagged = row != null && row.Contains("over by");
                if (!flagged) Debug.Log("[SnowReadShots] FAIL: the over-limit gun's card has no Pipe limit row");
                ok &= flagged;
                SetLayerForCapture(MapLayers.SnowGuns, true);
                Camera.Frame(SnowOnGround(over.At), 350);
                for (int i = 0; i < 30; i++) yield return null;
                yield return Shot(dir, "10-gun-over-pipe-limit");
            }

            // BB127: the Lifts row off hides the lifts' map lines and names, never the lifts.
            var lift = _liftViews.OrderBy(kv => kv.Key.Value).Select(kv => kv.Value.View).FirstOrDefault(v => v?.Root != null);
            if (lift == null) Debug.Log("[SnowReadShots] no lift in this game: the Lifts row is not pictured");
            else
            {
                // Its bottom station, close: the terminal, its chairs and the first towers.
                var bottom = _liftViews.OrderBy(kv => kv.Key.Value).First(kv => kv.Value.View?.Root != null).Value.Lift.Bottom;
                Camera.Frame(SnowOnGround(bottom), 260);
                bool liftsBefore = _layers.LiftsOn;
                SetLayerForCapture(MapLayers.Lifts, false);
                for (int i = 0; i < 30; i++) yield return null;
                bool stays = lift.Root.activeInHierarchy;
                Debug.Log($"[SnowReadShots] Lifts row off: the lift's model shown {stays}, map lines hidden {!_liftsShown}");
                if (!stays) Debug.Log("[SnowReadShots] FAIL: the Lifts row hid the lift itself");
                ok &= stays;
                yield return Shot(dir, "11-lifts-row-off");
                SetLayerForCapture(MapLayers.Lifts, liftsBefore);
            }

            // The owner's settings are shared by every build: the run must leave them as it found them.
            MapOptions.SetGunDots(dotsBefore, remember: false);
            bool untouched = SettingsStore.Has("SnowGunDots") == hadKey;
            Debug.Log($"[SnowReadShots] the gun-icon setting was {(hadKey ? "set" : "never set")} before the run and is {(SettingsStore.Has("SnowGunDots") ? "set" : "not set")} after: {(untouched ? "untouched" : "CHANGED")}");
            ok &= untouched;
            Debug.Log($"[SnowReadShots] {(ok ? "PASS" : "FAIL")}");
            if (Flow.AppFlow.Instance != null) Flow.AppFlow.Instance.QuitScripted(ok ? 0 : 1);
            else Application.Quit(ok ? 0 : 1);
        }
    }
}
