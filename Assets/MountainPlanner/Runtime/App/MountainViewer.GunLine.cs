using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.UI.Tools;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.16 round 2, a developer flag: <c>-gunline</c> builds a ready-made test line on whatever area opens, so demo 138
    /// and the review pictures show whales growing with nothing to build by hand. A natural pond on gentle dry ground, a
    /// pump house on its shore, a water line 400 m up the fall line with hydrants (4.15's tools, driven by script as
    /// <c>-snowshots</c> does), then two guns of each model (10, 20 and 30 ft sticks, the ground gun, the fan gun on its carriage and on its
    /// tower) on its hydrants, all On.
    /// With <c>-simto</c> it waits for the date first. It is an ordinary design edit (undoable, saved with the design), so
    /// it belongs on a scratch data root.
    /// </summary>
    public sealed partial class MountainViewer
    {
        static readonly GunModel[] GunLineModels =
            { GunModel.Stick10, GunModel.Stick20, GunModel.Stick30, GunModel.Ground, GunModel.SuperLynx, GunModel.SuperLynxTower };

        void StartGunLine(string[] args)
        {
            if (Array.IndexOf(args, "-gunline") >= 0) StartCoroutine(GunLine());
        }

        IEnumerator GunLine()
        {
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _tools == null || _resort.WaterBodies == null || Design == null)
                yield return null;
            Ground.Start();
            float give = Time.unscaledTime + 300;
            while (!Ground.Ready && Time.unscaledTime < give) yield return null;
            if (!Ground.Ready) { Debug.LogError("[GunLine] NOT built: the ground lattice never came ready"); yield break; }
            while (_simToRunning) yield return null;
            for (int i = 0; i < 30; i++) yield return null;
            if (Design.Document.Snow.Guns.Count > 0) { Debug.Log("[GunLine] the design already has guns: nothing built"); yield break; }

            // ---- The site: a dry 50 m circle on gentle ground with a dry line 400 m up the fall line, inside the core.
            const float r = 65, lineLen = 400;   // a pond of about 13,000 m² holds about two days for the twelve guns
            var core = _resort.Core;
            Vector2 pondAt = default, up = default;
            float best = float.MaxValue;
            for (float x = core.xMin + 100; x <= core.xMax - 100; x += 40)
            for (float z = core.yMin + 100; z <= core.yMax - 100; z += 40)
            {
                var c = new Vector2(x, z);
                var g = new Vector2(H(c + Vector2.right * 25) - H(c - Vector2.right * 25), H(c + Vector2.up * 25) - H(c - Vector2.up * 25));
                if (float.IsNaN(g.x) || float.IsNaN(g.y) || g.sqrMagnitude < 1e-3f) continue;
                var dirUp = g.normalized;
                var end = c + dirUp * (r + 40 + lineLen);
                if (!core.Contains(end)) continue;
                float lo = float.MaxValue, hi = float.MinValue;
                bool dry = true;
                for (int k = 0; k < 16 && dry; k++)
                {
                    float a = k * Mathf.PI / 8;
                    for (float rr = 0; rr <= r + 20 && dry; rr += 12.5f)
                    {
                        var p = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rr;
                        float hh = H(p);
                        if (float.IsNaN(hh) || WaterUnder(PointMm.FromMetres(p.x, p.y)) != null) dry = false;
                        else if (rr <= r) { lo = Mathf.Min(lo, hh); hi = Mathf.Max(hi, hh); }
                    }
                }
                for (float u = r + 20; u <= r + 40 + lineLen && dry; u += 25)
                {
                    var q = c + dirUp * u;
                    if (float.IsNaN(H(q)) || WaterUnder(PointMm.FromMetres(q.x, q.y)) != null) dry = false;
                }
                if (!dry) continue;
                // A gentle pond site (about 3 m of fall across it) and a line climbing about 60 m: every gun has pressure.
                float climb = H(end) - H(c);
                float score = Mathf.Abs(hi - lo - 4f) * 10 + Mathf.Abs(climb - 60f);
                if (score < best) { best = score; pondAt = c; up = dirUp; }
            }
            if (best == float.MaxValue) { Debug.LogError("[GunLine] NOT built: no dry gentle site in the core"); yield break; }
            var side = new Vector2(-up.y, up.x);
            Debug.Log($"[GunLine] site: pond at ({pondAt.x:F0}, {pondAt.y:F0}), line up ({up.x:F2}, {up.y:F2})");

            // ---- The pond (4.14's tool), natural, so the network has a source.
            int ponds = _resort.WaterBodies.Ponds;
            Hud.SetToolboxTab("snow");   // the tools show their review in the Toolbox window
            Hud.SetToolbox(true);
            _toolScripted = true;
            _tools.Choose(PondTool.ToolId);
            var pond = (PondTool)_tools.Active;
            for (int k = 0; k < 9; k++)
            {
                float a = k * Mathf.PI * 2 / 9;
                ClickAt(pondAt + new Vector2(Mathf.Cos(a) * r * (k % 2 == 0 ? 1f : 0.85f), Mathf.Sin(a) * r));
            }
            _tools.Tick(new ToolInput { Keys = ToolKeys.Next });
            yield return WaitWaterTool(() => pond.Analysing);
            pond.SetWaterOptions(PondFill.Natural, false);
            yield return WaitWaterTool(() => pond.Analysing);
            Debug.Log($"[GunLine] pond: {pond.Problem ?? "ok"}; {_tools.Confirm(WorkStage.Built)?.Reason ?? "built"}");
            _tools.Close();
            for (int i = 0; i < 900 && _resort.WaterBodies.Ponds <= ponds; i++) yield return null;   // the pond in the water table
            for (int i = 0; i < 60; i++) yield return null;

            // ---- The pump house on its shore, then the line up the fall line (hydrants by the tool's spacing).
            var house = pondAt + up * (r + 22);
            var lineTop = pondAt + up * (r + 40 + lineLen);
            _tools.Choose(PumpHouseTool.ToolId);
            ClickAt(house);
            ClickAt(house + side * 20);
            yield return WaitWaterTool(() => false);
            Debug.Log($"[GunLine] pump house: {_tools.Confirm(WorkStage.Built)?.Reason ?? "built"}");
            _tools.Close();
            _tools.Choose(WaterLineTool.ToolId);
            var line = (WaterLineTool)_tools.Active;
            ClickAt(house);
            ClickAt(lineTop);
            _tools.Tick(new ToolInput { Keys = ToolKeys.Next });
            for (int i = 0; i < 600 && (line.Last == null || line.Solving || _tools.Context.Running > 0); i++) { _tools.Tick(default); yield return null; }
            Debug.Log($"[GunLine] line: {line.Last?.Hydrants} hydrants, end {line.Last?.EndPsi:0} psi; {_tools.Confirm(WorkStage.Built)?.Reason ?? "laid"}");
            _tools.Close();
            _toolScripted = false;
            Hud.SetToolbox(false);
            var pipe = Design.Document.Snow.Pipes.LastOrDefault();
            if (pipe == null) { Debug.LogError("[GunLine] NOT built: no line was laid"); yield break; }

            // ---- Two guns of each model beside its hydrants, aimed across the line, all On (one command per model).
            var points = new List<PointMm>();
            var aims = new List<int>();
            AddSnowGuns.FillPoints(Design.Document.Snow, pipe.Id, 3_048, points, aims);
            int placed = 0;
            for (int m = 0; m < GunLineModels.Length; m++)
            {
                int from = m * 2, n = Math.Min(2, points.Count - from);
                if (n <= 0) break;
                var r2 = Design.Submit(new AddSnowGuns(Design.Revision, GunLineModels[m], points.GetRange(from, n), aims.GetRange(from, n), GunOverride.On), null);
                if (r2.Accepted) placed += n;
                else Debug.LogWarning($"[GunLine] {GunCatalog.Spec(GunLineModels[m]).Name}: {r2.Reason}");
            }
            Debug.Log($"[GunLine] built: {placed} guns on {pipe.Name} ({points.Count} hydrants free), 2 of each of {GunLineModels.Length} models, all On");
            _gunLineDone = true;
            var mid = Xz(SnowGeometry.At(pipe.Route, SnowGeometry.Length(pipe.Route) / 2));
            LookAt(mid, lineLen * 0.9f, Yaw(up) + 30, 45);
        }
    }
}
