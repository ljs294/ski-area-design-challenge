using System;
using System.Collections;
using System.IO;
using MountainPlanner.Simulation;
using MountainPlanner.UI;
using MountainPlanner.UI.Hud;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// -groommap &lt;folder&gt; (task 4.38, BB134 Gate 1), with -opensave on a copy of a save: Analysis › Grooming's shaded trail
    /// areas once the snow's fine tiles are all in: the whole resort by status, the biggest trail close up, a place where two
    /// trails meet, the same resort by Last groomed, the biggest trail lit as a hovered row is, and a trail put in Push. The
    /// log gives the layout's trails, how long the owner texture took, and each picture's trail.
    /// </summary>
    public sealed partial class MountainViewer
    {
        void StartGroomMapShots(string[] args)
        {
            int i = Array.IndexOf(args, "-groommap");
            if (i >= 0 && i + 1 < args.Length) StartCoroutine(GroomMapShots(args[i + 1]));
        }

        IEnumerator GroomMapShots(string dir)
        {
            Directory.CreateDirectory(dir);
            StartCoroutine(QuitAfter(1500));   // -simto first can take 20 minutes
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _tools == null) yield return null;
            // With -simto the season runs on to that morning first, so the trails have a grooming history to show.
            float simToStart = Time.unscaledTime;
            while (_simToRunning) yield return null;
            if (Time.unscaledTime - simToStart > 1) Debug.Log($"[GroomMap] -simto took {Time.unscaledTime - simToStart:0} s");
            var fine = _resort.States?.Fine;
            float give = Time.unscaledTime + 300;
            while (Time.unscaledTime < give && (_simNow == null || !_simNow.TrailsKnown || fine == null || fine.Tiles == null
                                                || fine.LayoutHash != (_trailSnowSent?.Hash() ?? 1) || fine.SlotsWaiting > 0 || fine.TilesTaken == 0))
                yield return null;
            if (_simNow == null || fine?.Tiles == null || Design == null) { Debug.LogError("[GroomMap] no world or no trail snow"); Application.Quit(1); yield break; }
            if (Camera != null) Camera.InputEnabled = false;
            _scriptedRun = true;
            SendSim(SimCommandKind.Pause);
            // Paused, the light is the capture's: late morning, so the colours aren't dawn-dark. The clock stays.
            Lighting.SetTime(Lighting.Clock.Now.WithSecondOfDay(11 * 3600 + 30 * 60));
            var layout = fine.Tiles.Layout;
            Debug.Log($"[GroomMap] layout: {layout.Trails} trails, {layout.FineCells} fine cells at {layout.FineMetres} m, {fine.Tiles.Count} tiles; snapshot {_simNow.TrailCount} trails");

            var core = _resort.Core;
            float span = Mathf.Max(core.width, core.height);
            LookAt(core.center, span * 0.75f, 0, 55);
            float t0 = Time.realtimeSinceStartup;
            Hud.SetAnalysis(true);
            Hud.SetAnalysisTab("grooming");
            Hud.ShowGroomingForCapture(false, false, GroomFilter.Tonight);
            Debug.Log($"[GroomMap] owners made in {(Time.realtimeSinceStartup - t0) * 1000:F0} ms: {fine.OwnersReady}");
            yield return Wait(60);
            yield return Shot(dir, "01-status-resort");

            // the biggest trail, close up
            int big = -1;
            for (int t = 0; t < layout.Trails; t++) if (big < 0 || layout.TrailCells[t] > layout.TrailCells[big]) big = t;
            ulong bigRow = big >= 0 ? RowIdOfLayoutTrail(big) : 0;
            Vector2 bigAt = core.center;
            if (bigRow != 0 && _trailRowLine.TryGetValue(bigRow, out var line) && line.Length > 0) bigAt = line[line.Length / 2];
            Debug.Log($"[GroomMap] biggest trail: layout {big}, {(big >= 0 ? layout.TrailCells[big] : 0)} cells, row {bigRow} ({GroomRowName(bigRow)})");
            LookAt(bigAt, 450, 20, 50);
            yield return Shot(dir, "02-status-close");

            // where two trails meet: the owned cell with another trail beside it nearest the resort's middle
            if (JunctionNear(layout, core.center, out var meet, out int a, out int b))
            {
                Debug.Log($"[GroomMap] two trails meet at ({meet.x:F0}, {meet.y:F0}): {GroomRowName(RowIdOfLayoutTrail(a))} and {GroomRowName(RowIdOfLayoutTrail(b))}");
                LookAt(meet, 220, 20, 55);
                yield return Shot(dir, "03-where-trails-meet");
            }
            else Debug.Log("[GroomMap] no two trails meet");

            // -groomtrail <name>: where that trail meets another, close up (the owner's crossing: the easier trail owns it)
            int nameAt = Array.IndexOf(Environment.GetCommandLineArgs(), "-groomtrail");
            string named = nameAt >= 0 && nameAt + 1 < Environment.GetCommandLineArgs().Length ? Environment.GetCommandLineArgs()[nameAt + 1] : null;
            if (named != null)
            {
                int nt = -1;
                for (int t = 0; t < layout.Trails && nt < 0; t++) if (GroomRowName(RowIdOfLayoutTrail(t)) == named) nt = t;
                ulong nRow = nt >= 0 ? RowIdOfLayoutTrail(nt) : 0;
                Vector2 mid = core.center;
                if (nRow != 0 && _trailRowLine.TryGetValue(nRow, out var nl) && nl.Length > 0) mid = nl[nl.Length / 2];
                if (nt >= 0 && JunctionNear(layout, mid, out var cross, out int ca, out int cb, nt))
                {
                    Debug.Log($"[GroomMap] {named} (layout {nt}, {layout.TrailCells[nt]} cells) meets {GroomRowName(RowIdOfLayoutTrail(ca == nt ? cb : ca))} at ({cross.x:F0}, {cross.y:F0})");
                    LookAt(cross, 260, 20, 55);
                    yield return Wait(20);
                    yield return Shot(dir, "03b-named-crossing-status");
                    Hud.SetGroomMapMode(MountainHud.GroomMapMode.LastGroomed);
                    yield return Wait(30);
                    yield return Shot(dir, "03c-named-crossing-last-groomed");
                    Hud.SetGroomMapMode(MountainHud.GroomMapMode.Status);
                    // SN-39's seam: the snow itself, map off, in a low sun so the surface shows; and its depth across the line
                    var sb = new System.Text.StringBuilder($"[GroomMap] depth across the line at ({cross.x:F0}, {cross.y:F0}), every metre west to east (m):");
                    for (int m = -10; m <= 10; m++) sb.Append($" {Presentation.SnowCursor.LiftAt(_resort.States, _resort.Ring, cross.x + m, cross.y):F2}");
                    Debug.Log(sb.ToString());
                    Hud.SetAnalysis(false);
                    Lighting.SetTime(Lighting.Clock.Now.WithSecondOfDay(15 * 3600 + 45 * 60));
                    LookAt(cross, 120, 20, 30);
                    yield return Wait(30);
                    yield return Shot(dir, "03d-named-crossing-snow");
                    Lighting.SetTime(Lighting.Clock.Now.WithSecondOfDay(11 * 3600 + 30 * 60));
                    Hud.SetAnalysis(true);
                    Hud.SetAnalysisTab("grooming");
                    yield return Wait(30);
                }
                else Debug.Log($"[GroomMap] no trail named {named}, or it meets none");
            }

            LookAt(core.center, span * 0.75f, 0, 55);
            Hud.SetGroomMapMode(MountainHud.GroomMapMode.LastGroomed);
            yield return Wait(30);
            yield return Shot(dir, "04-last-groomed-resort");
            Hud.SetGroomMapMode(MountainHud.GroomMapMode.Status);

            if (bigRow != 0)
            {
                // the same view without and with its row hovered
                LookAt(bigAt, 1400, 20, 55);
                yield return Wait(30);
                yield return Shot(dir, "05a-before-hover");
                _groomLit = bigRow;
                _groomMapSig = long.MinValue;
                yield return Wait(30);
                yield return Shot(dir, "05b-hovered-row");
                _groomLit = 0;
                _groomMapSig = long.MinValue;
            }

            // a trail put in Push (the copy's own night is changed; never the player's save): the biggest trail that has snow
            // to push (Push is offered only there)
            int pushT = -1;
            ulong pushRow = 0;
            for (int t = 0; t < layout.Trails; t++)
            {
                ulong id = RowIdOfLayoutTrail(t);
                if (id == 0 || !RowCanPush(id) || (pushT >= 0 && layout.TrailCells[t] <= layout.TrailCells[pushT])) continue;
                pushT = t;
                pushRow = id;
            }
            if (pushRow == 0) Debug.Log("[GroomMap] no trail can be pushed today");
            else
            {
                Vector2 pushAt = core.center;
                if (_trailRowLine.TryGetValue(pushRow, out var pl) && pl.Length > 0) pushAt = pl[pl.Length / 2];
                string why = ChooseGroomOrder(pushRow, GroomOrder.Push, PushLevel.Light);
                Debug.Log($"[GroomMap] Push, Light on {GroomRowName(pushRow)} (layout {pushT}, {layout.TrailCells[pushT]} cells): {why ?? "sent"}");
                SendSim(SimCommandKind.Resume);
                float by = Time.unscaledTime + 20;
                while (Time.unscaledTime < by && !RowInPush(pushRow)) yield return null;
                SendSim(SimCommandKind.Pause);
                Lighting.SetTime(Lighting.Clock.Now.WithSecondOfDay(11 * 3600 + 30 * 60));
                Debug.Log($"[GroomMap] in Push: {RowInPush(pushRow)}");
                _groomForce = true;
                yield return Wait(60);
                LookAt(pushAt, 900, 20, 55);
                yield return Shot(dir, "06-being-pushed");
            }
            Debug.Log("[GroomMap] done");
            Application.Quit(0);
        }

        /// <summary>The tab's row id of a layout trail (0 none).</summary>
        ulong RowIdOfLayoutTrail(int t)
        {
            var layout = _resort?.States?.Fine?.Tiles?.Layout;
            var s = _simNow;
            if (layout == null || s == null || t < 0 || t >= layout.Trails) return 0;
            for (int k = 0; k < s.TrailCount && k < _groomRowOfK.Count; k++)
            {
                if (s.TrailIds[k] != layout.TrailId[t]) continue;
                int at = _groomRowOfK[k];
                return at >= 0 && at < _groomInfos.Count ? _groomInfos[at].Id : 0;
            }
            return 0;
        }

        string GroomRowName(ulong id)
        {
            foreach (var info in _groomInfos) if (info.Id == id) return info.Name;
            return "?";
        }

        bool RowInPush(ulong id)
        {
            var m = _groomTabModel;
            if (m == null) return false;
            foreach (var r in m.Rows) if (r.Id == id) return r.InPush;
            return false;
        }

        bool RowCanPush(ulong id)
        {
            var m = _groomTabModel;
            if (m == null) return false;
            foreach (var r in m.Rows) if (r.Id == id) return r.CanPush && !r.InPush;
            return false;
        }

        /// <summary>The owned fine cell nearest <paramref name="centre"/> (local metres) with another trail's cell beside it.</summary>
        bool JunctionNear(Domain.Snow.TrailSnowLayout layout, Vector2 centre, out Vector2 at, out int a, out int b, int only = -1)
        {
            at = centre; a = b = -1;
            int per = layout.PerSide, bc = per * per;
            float best = float.MaxValue;
            for (int blk = 0; blk < layout.Blocks; blk++)
                for (int k = 0; k + 1 < bc; k++)
                {
                    int f = blk * bc + k;
                    int o = layout.Owner[f];
                    if (o < 0 || k % per == per - 1) continue;
                    int right = layout.Owner[f + 1];
                    if (right < 0 || right == o || (only >= 0 && o != only && right != only)) continue;
                    layout.CentreMm(f, out long x, out long y);
                    var p = new Vector2(x / 1000f, y / 1000f);
                    float d = (p - centre).sqrMagnitude;
                    if (d < best) { best = d; at = p; a = o; b = right; }
                }
            return a >= 0;
        }
    }
}
