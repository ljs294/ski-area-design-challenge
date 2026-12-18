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
    /// Bug Bash 2 BB112 and BB113, a review flag: <c>-snowpumpcheck &lt;folder&gt;</c> takes pumps out of and puts them into
    /// whatever game opens with a snowmaking network (a save with <c>-continue</c>, or <c>-drawnresort -gunline</c>), the
    /// way a player does (a card's Remove, the Inline pump tool, undo), once with the clock paused and once with it running.
    /// After each step it waits for the network's answer to reach the screen and logs how long that took, or, after 20 s,
    /// where it stopped ("STUCK": the cards would say "solving…" and the lines draw grey). One picture at the end with the
    /// Pipe pressure layer on. Nothing is saved.
    /// </summary>
    public sealed partial class MountainViewer
    {
        void StartSnowPumpCheck(string[] args)
        {
            int i = Array.IndexOf(args, "-snowpumpcheck");
            if (i >= 0 && i + 1 < args.Length) StartCoroutine(SnowPumpCheck(args[i + 1], args));
        }

        int _pumpCheckStuck;

        /// <summary>Where the network's answer is on its way to the screen, for the log.</summary>
        string PumpCheckState()
        {
            var net = Design?.Document?.Snow;
            var s = _simNow;
            var sol = s?.Snowmaking;
            return $"ground busy {EditsBusy}, built work busy {BuiltBusy}, ski network busy {NetworkBusy}, "
                 + $"trail snow layout (job {_trailSnowJob != null}, dirty {_trailSnowDirty}, ready {_trailSnowReady != null}), "
                 + $"water settled {_waterSettled}, water build in flight {_waterBuild != null}, sources sent {_simSourcesSent}, "
                 + $"compile in flight {_snowCompile != null}, compiled for this design {ReferenceEquals(_snowNetFor, net)}, network sent {_simSnowNetSent}, "
                 + $"answer {(sol == null ? "none" : "at tick " + sol.Tick)}, answer is for the built network {sol != null && _snowNetBuilt != null && ReferenceEquals(sol.Graph, _snowNetBuilt.Graph)}, "
                 + $"worker says a solve is pending {s?.SnowSolvePending}, worker stopped {_sim?.Failure != null}";
        }

        /// <summary>Waits until everything the step set off has landed (as the speed benchmark judges it), 20 s at most.</summary>
        IEnumerator PumpCheckSettle(string step)
        {
            float from = Time.realtimeSinceStartup, worst = 0;
            yield return null;
            yield return null;
            while (!SnowBenchSettled() && Time.realtimeSinceStartup - from < 20)
            {
                worst = Mathf.Max(worst, Time.unscaledDeltaTime);
                yield return null;
            }
            float took = (Time.realtimeSinceStartup - from) * 1000;
            var net = Design.Document.Snow;
            string counts = $"{net.Pipes.Count} lines, {net.Nodes.Count(n => n.Kind == SnowNodeKind.Pump)} inline pumps, {net.Houses.Count} pump houses, revision {Design.Revision}";
            if (SnowBenchSettled()) Debug.Log($"[SnowPumpCheck] {step}: answer on screen after {took:0} ms (slowest frame {worst * 1000:0} ms); {counts}");
            else
            {
                _pumpCheckStuck++;
                Debug.Log($"[SnowPumpCheck] {step}: STUCK after {took:0} ms; {counts}; {PumpCheckState()}");
            }
        }

        /// <summary>What the game's last answer says of every pump, and of the guns, for the log (the boosters' loop).</summary>
        void PumpCheckReport(string step)
        {
            var sol = _simNow?.Snowmaking;
            var net = Design.Document.Snow;
            if (sol == null || !sol.Solved) { Debug.Log($"[SnowPumpCheck] report, {step}: no solved answer"); return; }
            var g = sol.Graph;
            var sb = new System.Text.StringBuilder();
            sb.Append($"[SnowPumpCheck] report, {step}: demand {sol.DemandGpm:0} gpm, {sol.Resolves} re-solves, {sol.Iterations} iterations");
            float top = float.NegativeInfinity;
            for (int i = 0; i < g.NodeCount; i++) if (sol.Known[i]) top = Mathf.Max(top, sol.PipePsi[i]);
            sb.Append($", highest pipe pressure {top:0} psi");
            var states = new int[8];
            foreach (var st in sol.GunStates) states[(int)st]++;
            sb.Append("; guns:");
            for (int i = 0; i < states.Length; i++) if (states[i] > 0) sb.Append($" {(GunState)i} {states[i]}");
            for (int k = 0; k < g.LinkCount; k++)
            {
                if (g.LinkKind[k] != HLinkKind.Pump) continue;
                var node = net.FindNode(g.LinkDesign[k]);
                string name = node == null ? "?" : node.Kind == SnowNodeKind.House ? "house " + (net.FindHouse(node.House)?.Name ?? "") : "booster " + node.Label;
                sb.Append($"\n    {name} ({g.LinkDesign[k].Value:x16}): {g.Pump[k].Hp} hp, +{g.Pump[k].BoostPsi} psi, {(g.Pump[k].On ? "on" : "off")}, {sol.PumpStates[k]}, "
                        + $"in {(sol.Known[g.A[k]] ? sol.PipePsi[g.A[k]].ToString("0") : "?")} psi, out {(sol.Known[g.B[k]] ? sol.PipePsi[g.B[k]].ToString("0") : "?")} psi, {sol.LinkGpm[k]:0} gpm, at {g.ElevFt[g.B[k]]:0} ft");
            }
            var byCode = new System.Collections.Generic.SortedDictionary<int, (int n, string first)>();
            foreach (var d in sol.Diagnostics) byCode[d.Code] = byCode.TryGetValue(d.Code, out var v) ? (v.n + 1, v.first) : (1, d.Text);
            foreach (var kv in byCode) sb.Append($"\n    diagnostic {kv.Key} x{kv.Value.n}: {kv.Value.first}");
            Debug.Log(sb.ToString());
        }

        /// <summary>The ground under every water line (a height each metre), the sources' full pools and the game's last answer a
        /// gun, written to <c>network.json</c>: with the save's own design it replays this network outside the game.</summary>
        void PumpCheckDump(string dir)
        {
            var service = SnowServiceNow();
            var net = Design.Document.Snow;
            if (service == null) return;
            var sb = new System.Text.StringBuilder();
            sb.Append("{\n\"levels\":{");
            var seen = new System.Collections.Generic.HashSet<ulong>();
            bool first = true;
            var src = _waterSources;
            foreach (var n in net.Nodes)
            {
                if (n.Source == 0 || !seen.Add(n.Source)) continue;
                int i = src != null ? src.IndexOf(n.Source) : -1;
                if (i < 0) continue;
                sb.Append(first ? "" : ",").Append($"\"{n.Source:x16}\":{src[i].FullPoolMm}");
                first = false;
            }
            sb.Append("},\n\"pipes\":{");
            first = true;
            foreach (var p in net.Pipes)
            {
                double len = SnowGeometry.Length(p.Route);
                int steps = Math.Max(1, (int)Math.Ceiling(len / 1000));
                sb.Append(first ? "\n" : ",\n").Append($"\"{p.Id.Value:x16}\":[");
                first = false;
                for (int i = 0; i <= steps; i++)
                {
                    service.Ground.TryHeightMm(SnowGeometry.At(p.Route, len * i / steps), out int mm);
                    sb.Append(i == 0 ? "" : ",").Append(mm);
                }
                sb.Append(']');
            }
            sb.Append("},\n\"nodes\":{");
            first = true;
            foreach (var n in net.Nodes)
            {
                service.Ground.TryHeightMm(n.At, out int mm);
                sb.Append(first ? "" : ",").Append($"\"{n.Id.Value:x16}\":{mm}");
                first = false;
            }
            sb.Append("},\n\"guns\":{");
            var sol = _simNow?.Snowmaking;
            first = true;
            if (sol != null)
                for (int i = 0; i < sol.Graph.Guns.Length; i++)
                {
                    float psi = sol.GunPsi[i];
                    sb.Append(first ? "" : ",").Append($"\"{sol.Graph.Guns[i].Id.Value:x16}\":[{(int)sol.GunStates[i]},{sol.GunStage[i]},{(float.IsNaN(psi) ? -1 : Mathf.RoundToInt(psi))}]");
                    first = false;
                }
            sb.Append("}\n}\n");
            File.WriteAllText(Path.Combine(dir, "network.json"), sb.ToString());
        }

        /// <summary>A pump's card button pressed, then the answer waited for and reported.</summary>
        IEnumerator PumpCheckCard(string clock, SnowNode pump, string action, string what)
        {
            long rev = Design.Revision;
            SnowCardAction(SnowCards.Key(pump.Id), pump.Id.Value, action);
            if (Design.Revision == rev) { Debug.Log($"[SnowPumpCheck] {clock}: booster {pump.Label} {what}: refused"); yield break; }
            yield return PumpCheckSettle($"{clock}: booster {pump.Label} {what}");
            PumpCheckReport($"{clock}: booster {pump.Label} {what}");
        }

        /// <summary>
        /// The boosters' loop (Bug Bash 2): a pump whose water runs round a loop back to its own inlet (diagnostic 24) says
        /// so on its card. Its card before, its Close valve button pressed, its card after; then the valve is put back
        /// (undo) so the rest of the check runs on the game as it was saved.
        /// </summary>
        IEnumerator PumpCheckLoop(string dir)
        {
            var sol = _simNow?.Snowmaking;
            if (sol == null || !sol.Solved) yield break;
            SnowDiagnostic? found = null;
            foreach (var d in sol.Graph.Diagnostics) if (d.Code == 24 && !found.HasValue) found = d;
            if (!found.HasValue) { Debug.Log("[SnowPumpCheck] loop: no pump in this game pumps round a loop"); yield break; }
            var net = Design.Document.Snow;
            var pump = net.FindNode(found.Value.On);
            var shut = net.FindPipe(found.Value.Other);
            Debug.Log($"[SnowPumpCheck] loop: booster {pump?.Label}: {found.Value.Text} Valve: {(shut == null ? "none found" : (found.Value.OtherFrom ? "start of " : "end of ") + shut.Name)}");
            if (pump == null) yield break;
            SetLayerForCapture(MapLayers.SnowPipes, true);
            Hud.SetToolbox(false);
            LookAt(Xz(pump.At), 900, 20, 50);
            ShowWaterCardFor(SnowCards.Key(pump.Id));
            for (int i = 0; i < 30; i++) yield return null;
            yield return Shot(dir, "loop-1-booster-card-before");
            if (shut == null) yield break;
            string action = "closeloop-" + shut.Id.Value.ToString("x16") + (found.Value.OtherFrom ? "-f" : "-t");
            long rev = Design.Revision;
            SnowCardAction(SnowCards.Key(pump.Id), pump.Id.Value, action);
            if (Design.Revision == rev) { Debug.LogError("[SnowPumpCheck] loop: the card's Close valve was refused"); yield break; }
            yield return PumpCheckSettle("loop: valve closed from the booster's card");
            PumpCheckReport("loop: valve closed from the booster's card");
            ShowWaterCardFor(SnowCards.Key(pump.Id));
            for (int i = 0; i < 30; i++) yield return null;
            yield return Shot(dir, "loop-2-booster-card-after");
            Design.Undo();
            yield return PumpCheckSettle("loop: valve open again (undo)");
        }

        IEnumerator SnowPumpCheck(string dir, string[] args)
        {
            Directory.CreateDirectory(dir);
            StartCoroutine(QuitAfter(1500));
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _tools == null || Design == null) yield return null;
            Ground.Start();
            float give = Time.unscaledTime + 300;
            while (!Ground.Ready && Time.unscaledTime < give) yield return null;
            if (!Ground.Ready) { Debug.LogError("[SnowPumpCheck] the ground lattice never came ready"); Application.Quit(1); yield break; }
            if (Array.IndexOf(args, "-gunline") >= 0) while (!_gunLineDone) yield return null;
            while (_simToRunning) yield return null;
            if (Camera != null) Camera.InputEnabled = false;
            for (int i = 0; i < 120; i++) yield return null;
            if (Design.Document.Snow.IsEmpty) { Debug.LogError("[SnowPumpCheck] this game has no snowmaking network"); Application.Quit(1); yield break; }

            SendSim(SimCommandKind.Pause);
            yield return PumpCheckSettle("as the game opened (paused)");
            PumpCheckReport("as the game opened");
            PumpCheckDump(dir);
            yield return PumpCheckLoop(dir);

            for (int pass = 0; pass < 2; pass++)
            {
                string clock = pass == 0 ? "paused" : "running";
                if (pass == 1) { SendSim(SimCommandKind.SetSpeed, 1); SendSim(SimCommandKind.Resume); }
                for (int i = 0; i < 30; i++) yield return null;

                // 0. A booster's card: off and on, its setpoint down and up, flipped and back. Each is one step with its answer.
                var card = Design.Document.Snow.Nodes.Where(n => n.Kind == SnowNodeKind.Pump && n.Pump.On).OrderBy(n => n.Id.Value).FirstOrDefault();
                if (card != null)
                {
                    yield return PumpCheckCard(clock, card, "pumpon", "turned off");
                    yield return PumpCheckCard(clock, card, "pumpon", "turned on again");
                    yield return PumpCheckCard(clock, card, "boostdown", "setpoint down 25 psi");
                    yield return PumpCheckCard(clock, card, "boostup", "setpoint up 25 psi");
                    yield return PumpCheckCard(clock, card, "flip", "flipped");
                    yield return PumpCheckCard(clock, card, "flip", "flipped back");
                }

                // 1. An inline pump out by its card's Remove (its pad's ground goes back in the same step), then back by undo.
                var net = Design.Document.Snow;
                var pump = net.Nodes.Where(n => n.Kind == SnowNodeKind.Pump).OrderBy(n => n.Id.Value).FirstOrDefault();
                if (pump == null) Debug.Log($"[SnowPumpCheck] {clock}: no inline pump in this game to remove");
                else
                {
                    long rev = Design.Revision;
                    SnowCardAction(SnowCards.Key(pump.Id), pump.Id.Value, SnowCards.RemoveAction);
                    if (Design.Revision == rev) Debug.Log($"[SnowPumpCheck] {clock}: the inline pump's Remove was refused");
                    else
                    {
                        yield return PumpCheckSettle($"{clock}: inline pump removed");
                        PumpCheckReport($"{clock}: inline pump removed");
                        Design.Undo();
                        yield return PumpCheckSettle($"{clock}: inline pump back (undo)");
                    }
                }

                // 2. An inline pump added with its tool on the longest water line that takes one, then out by undo.
                net = Design.Document.Snow;
                bool placed = false;
                if (_tools.Choose(InlinePumpTool.ToolId))
                {
                    _toolScripted = true;
                    foreach (var pipe in net.Pipes.OrderByDescending(p => SnowGeometry.Length(p.Route)).ThenBy(p => p.Id.Value))
                    {
                        double length = SnowGeometry.Length(pipe.Route);
                        foreach (int tenth in new[] { 5, 4, 6, 3, 7 })
                        {
                            double chainage = length * tenth / 10;
                            if (SnowSnap.TapProblem(net, pipe, chainage) != null) continue;
                            var at = SnowGeometry.At(pipe.Route, chainage);
                            var xz = new Vector2((float)at.XMetres, (float)at.YMetres);
                            long rev = Design.Revision;
                            _tools.Tick(GroundInput(xz));
                            _tools.Tick(GroundInput(xz, click: true));
                            _tools.Tick(GroundInput(xz));
                            placed = Design.Revision != rev;
                            if (placed) break;
                        }
                        if (placed) break;
                    }
                    _toolScripted = false;
                    _tools.Close();
                }
                if (!placed) Debug.Log($"[SnowPumpCheck] {clock}: no water line took an inline pump");
                else
                {
                    yield return PumpCheckSettle($"{clock}: inline pump added with its tool");
                    PumpCheckReport($"{clock}: inline pump added with its tool");
                    Design.Undo();
                    yield return PumpCheckSettle($"{clock}: added pump out again (undo)");
                    Design.Redo();
                    yield return PumpCheckSettle($"{clock}: added pump back (redo)");
                    Design.Undo();
                    yield return PumpCheckSettle($"{clock}: added pump out again (second undo)");
                }

                // 3. A pump house out by its card's Remove, then back by undo.
                net = Design.Document.Snow;
                var house = net.Houses.OrderBy(h => h.Id.Value).FirstOrDefault();
                if (house == null) Debug.Log($"[SnowPumpCheck] {clock}: no pump house in this game");
                else
                {
                    long rev = Design.Revision;
                    SnowCardAction(SnowCards.Key(house.Id), house.Id.Value, SnowCards.RemoveAction);
                    if (Design.Revision == rev) Debug.Log($"[SnowPumpCheck] {clock}: the pump house's Remove was refused");
                    else
                    {
                        yield return PumpCheckSettle($"{clock}: pump house removed");
                        Design.Undo();
                        yield return PumpCheckSettle($"{clock}: pump house back (undo)");
                    }
                }
            }

            SendSim(SimCommandKind.Pause);
            yield return PumpCheckSettle("at the end (paused)");
            SetLayerForCapture(MapLayers.SnowPipes, true);
            Hud.SetToolbox(false);
            for (int i = 0; i < 30; i++) yield return null;
            yield return Shot(dir, "pipe-pressure-at-the-end");
            Debug.Log($"[SnowPumpCheck] done: {_pumpCheckStuck} step(s) stuck");
            // On a save the script's changes would raise "save before leaving?": a scripted run never asks.
            if (Flow.AppFlow.Instance != null) Flow.AppFlow.Instance.QuitScripted(0);
            else Application.Quit(0);
        }
    }
}
