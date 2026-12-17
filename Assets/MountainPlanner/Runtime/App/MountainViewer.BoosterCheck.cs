using System;
using System.Collections;
using System.IO;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation.Snowmaking;
using MountainPlanner.Simulation;
using MountainPlanner.UI.Tools;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Bug Bash 2 BB131 and BB132, a review flag: <c>-boostercheck &lt;folder&gt;</c> reads the boosters of whatever game opens
    /// with a snowmaking network (a save with <c>-continue</c>) and takes pictures of what the player sees of them. The
    /// log gets, with the guns as they are set: the water drawn and the most water in any pipe (none may circle with no gun
    /// running), each pump's in, out, what it adds and what holds it, its one-way valves by their lines (HY-06 v3), the
    /// highest gun's pressure, and any "pump on a loop" left (HY-09 24). Pictures: the valve marks on the Water flow map,
    /// a valved booster's card, a valve close up, the Water pressure map with the highest gun's card, and the Inline pump
    /// tool's message at spots up a line (HY-05 v3). It changes nothing in the design and saves nothing.
    /// </summary>
    public sealed partial class MountainViewer
    {
        void StartBoosterCheck(string[] args)
        {
            int i = Array.IndexOf(args, "-boostercheck");
            if (i >= 0 && i + 1 < args.Length) StartCoroutine(BoosterCheck(args[i + 1]));
        }

        IEnumerator BoosterCheck(string dir)
        {
            Directory.CreateDirectory(dir);
            StartCoroutine(QuitAfter(900));
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _tools == null || Design == null || Hud == null) yield return null;
            Ground.Start();
            float give = Time.unscaledTime + 300;
            while (!Ground.Ready && Time.unscaledTime < give) yield return null;
            if (!Ground.Ready) { Debug.LogError("[BoosterCheck] the ground lattice never came ready"); Application.Quit(1); yield break; }
            while (_simToRunning) yield return null;
            if (Camera != null) Camera.InputEnabled = false;
            for (int i = 0; i < 120; i++) yield return null;
            var net = Design.Document.Snow;
            if (net.IsEmpty) { Debug.LogError("[BoosterCheck] this game has no snowmaking network"); Application.Quit(1); yield break; }
            Debug.Log($"[BoosterCheck] game open: {net.Pipes.Count} lines, {net.Guns.Count} guns, {net.Nodes.Count(n => n.Kind == SnowNodeKind.Pump)} boosters, {net.Houses.Count} pump houses, revision {Design.Revision}");

            SendSim(SimCommandKind.Pause);
            yield return PumpCheckSettle("as the game opened (paused)");
            var sol = _simNow?.Snowmaking;
            if (sol == null || !sol.Solved) { Debug.LogError("[BoosterCheck] no solved answer"); Application.Quit(1); yield break; }
            var g = sol.Graph;
            bool ok = true;

            // 1. The figures, as the game solved them.
            double most = 0, drawn = 0;
            for (int k = 0; k < g.LinkCount; k++)
            {
                if (g.LinkKind[k] == HLinkKind.Pipe) most = Math.Max(most, Math.Abs(sol.LinkGpm[k]));
                if (g.Kind[g.A[k]] == HNodeKind.Water) drawn += sol.LinkGpm[k];
            }
            Debug.Log($"[BoosterCheck] guns ask {sol.DemandGpm:0} gpm; water drawn {drawn:0} gpm; most water in any pipe {most:0} gpm; pipe limit {sol.PipeLimitPsi:0} psi; {sol.Resolves} re-solves");
            if (most > Math.Max(5, sol.DemandGpm * 1.02)) { ok = false; Debug.Log($"[BoosterCheck] FAIL: a pipe carries {most:0} gpm where the guns ask only {sol.DemandGpm:0}: water circles"); }
            foreach (var n in net.Nodes.Where(x => x.Kind == SnowNodeKind.Pump || x.Kind == SnowNodeKind.House).OrderBy(x => x.Id.Value))
            {
                var r = SnowPumps.Read(sol, SnowPumps.LinkOf(g, n.Id));
                Debug.Log($"[BoosterCheck] {(n.Kind == SnowNodeKind.House ? "pump house" : "booster")} {n.Label}: on {n.Pump.On}, in {r.InPsi:0} psi, out {r.OutPsi:0} psi, adds {r.AddsPsi:0} of {r.SetPsi}, {r.Gpm:0} gpm, held by {r.Held}");
            }
            var valves = SnowPumps.OneWays(net, g);
            foreach (var v in valves)
                Debug.Log($"[BoosterCheck] one-way valve on {(net.FindPipe(v.Pipe) is SnowPipe vp ? SnowSnap.Name(vp) : "?")} for booster {net.FindNode(v.Pump)?.Label}: shut {sol.LinkShut[v.Link]}, {sol.LinkGpm[v.Link]:0} gpm");
            Debug.Log($"[BoosterCheck] {valves.Count} one-way valves; pumps on a loop with no valve (diagnostic 24): {g.Diagnostics.Count(d => d.Code == 24)}");
            int top = -1;
            for (int i = 0; i < g.Guns.Length; i++)
                if (g.GunNode[i] >= 0 && (top < 0 || g.ElevFt[g.GunNode[i]] > g.ElevFt[g.GunNode[top]])) top = i;
            int enough = 0, known = 0;
            for (int i = 0; i < g.Guns.Length; i++)
            {
                if (float.IsNaN(sol.GunPsi[i])) continue;
                known++;
                if (sol.GunPsi[i] >= sol.MinPsiOf(i)) enough++;
            }
            if (top >= 0) Debug.Log($"[BoosterCheck] highest gun at {g.ElevFt[g.GunNode[top]]:0} ft: {sol.GunPsi[top]:0} psi, needs {sol.MinPsiOf(top)}; {enough} of {known} guns have the pressure their model needs");

            // 2. The pictures: a valved booster (else the first running one), its valves, its card.
            var pump = valves.Count > 0 ? net.FindNode(valves[0].Pump) : net.Nodes.Where(n => n.Kind == SnowNodeKind.Pump && n.Pump.On).OrderBy(n => n.Id.Value).FirstOrDefault();
            Hud.SetToolbox(false);
            SetSnowMapForCapture(SnowMap.Flow);   // with the Analysis panel: closing it turns the map and its pipes off
            if (pump != null)
            {
                var mine = valves.Where(v => v.Pump == pump.Id).ToList();
                var centre = Xz(pump.At);
                float reach = 0;
                foreach (var v in mine) centre += Xz(v.At);
                centre /= mine.Count + 1;
                foreach (var v in mine) reach = Mathf.Max(reach, (Xz(v.At) - centre).magnitude);
                reach = Mathf.Max(reach, (Xz(pump.At) - centre).magnitude);
                LookAt(centre, Mathf.Max(700, reach * 2.6f), 20, 55);
                for (int i = 0; i < 90; i++) yield return null;
                yield return Shot(dir, "1-valves-on-water-flow");
                ShowWaterCardFor(SnowCards.Key(pump.Id));
                for (int i = 0; i < 40; i++) yield return null;
                var card = SnowCards.For(net, sol, pump.Id, 0, null, false);
                if (card.HasValue)
                    Debug.Log($"[BoosterCheck] booster {pump.Label}'s card: " + string.Join("; ", card.Value.Rows.Select(r => r.K + ": " + r.V)));
                bool row = card.HasValue && card.Value.Rows.Any(r => r.K == "One-way valves");
                if (mine.Count > 0 && !row) { ok = false; Debug.Log("[BoosterCheck] FAIL: the booster has valves and its card has no One-way valves row"); }
                yield return Shot(dir, "2-booster-card");
                Hud.CloseWaterCardIfOpen();
                if (mine.Count > 0)
                {
                    LookAt(Xz(mine[0].At), 180, 20, 55);
                    for (int i = 0; i < 90; i++) yield return null;
                    yield return Shot(dir, "3-valve-close-up");
                }
            }
            if (top >= 0)
            {
                SetSnowMapForCapture(SnowMap.Pressure);
                var gun = g.Guns[top];
                LookAt(Xz(gun.At), 900, 20, 55);
                ShowWaterCardFor(SnowCards.Key(gun.Id));
                for (int i = 0; i < 90; i++) yield return null;
                yield return Shot(dir, "4-highest-gun-water-pressure");
                Hud.CloseWaterCardIfOpen();
            }

            // 3. The Inline pump tool's message at five spots up the booster's own line (any line when there is no booster).
            var line = pump != null ? net.FindPipe(pump.Host) : net.Pipes.OrderByDescending(p => SnowGeometry.Length(p.Route)).FirstOrDefault();
            if (line != null && _tools.Choose(InlinePumpTool.ToolId) && _tools.Active is InlinePumpTool tool)
            {
                SetSnowMapForCapture(SnowMap.Pressure);
                double len = SnowGeometry.Length(line.Route);
                int shown = 0;
                for (int s = 1; s <= 5; s++)
                {
                    var at = SnowGeometry.At(line.Route, len * s / 6);
                    LookAt(Xz(at), 500, 20, 55);
                    // The tool itself is given the spot on the ground, as a hover with no click: nothing is placed. (The
                    // second picture run pointed through the camera and read one answer at all five spots; the tool's own
                    // test, BB132_TheBoosterToolsMessageFollowsThePointer, shows the message follows the pointer.)
                    for (int i = 0; i < 60; i++) { _tools.Tick(GroundInput(Xz(at))); yield return null; }
                    Debug.Log($"[BoosterCheck] Inline pump tool at {s}/6 of {SnowSnap.Name(line)}: \"{tool.Message}\"");
                    if (!string.IsNullOrEmpty(tool.Message) && shown++ == 0)
                    {
                        // Held on the spot while the picture is taken (the real mouse would otherwise move the answer on).
                        var hold = StartCoroutine(Shot(dir, "5-booster-tool-message"));
                        for (int i = 0; i < 30; i++) { _tools.Tick(GroundInput(Xz(at))); yield return null; }
                        yield return hold;
                    }
                }
                if (shown == 0) { ok = false; Debug.Log("[BoosterCheck] FAIL: the Inline pump tool gave no message at any spot"); }
            }
            else Debug.Log("[BoosterCheck] the Inline pump tool could not be chosen");

            Debug.Log(ok ? "[BoosterCheck] PASS" : "[BoosterCheck] FAIL");
            Debug.Log($"[BoosterCheck] design revision at the end {Design.Revision} (nothing placed, nothing saved)");
            Application.Quit(ok ? 0 : 1);
        }
    }
}
