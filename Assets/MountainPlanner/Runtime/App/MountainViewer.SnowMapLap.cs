using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Snowmaking;
using MountainPlanner.Simulation;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Bug Bash 2 BB123 part 2, a measuring flag: <c>-snowmaplap &lt;out.json&gt; [-snowmaplapframes N]</c> on a game with a
    /// snowmaking network (a save with <c>-continue</c>). It flies one fixed orbit over the whole network, the same frames
    /// each time, once per pass: the snow layers off (the "before" of the new pipe drawing, in the same build), the Snow pipes
    /// row on, Analysis › Snowmaking with no map, then Water flow, Water pressure and Friction loss. With no gun running the
    /// maps use All Guns, so water moves. Each pass writes its frame times (mean, p50, p95, p99, worst); the difference from
    /// the layers-off pass is what the drawing costs. Run it in the GPU's measure lane. The clock is paused, vsync is off for
    /// the run only, and nothing is saved.
    /// </summary>
    public sealed partial class MountainViewer
    {
        void StartSnowMapLap(string[] args)
        {
            int i = Array.IndexOf(args, "-snowmaplap");
            if (i < 0 || i + 1 >= args.Length) return;
            int frames = 900;
            int f = Array.IndexOf(args, "-snowmaplapframes");
            if (f >= 0 && f + 1 < args.Length && int.TryParse(args[f + 1], out int n) && n >= 60) frames = n;
            StartCoroutine(SnowMapLap(args[i + 1], frames));
        }

        IEnumerator SnowMapLap(string outPath, int frames)
        {
            StartCoroutine(QuitAfter(1500));
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _tools == null || Design == null || Hud == null) yield return null;
            Ground.Start();
            float give = Time.unscaledTime + 300;
            while (!Ground.Ready && Time.unscaledTime < give) yield return null;
            while (_simToRunning) yield return null;
            var net = Design.Document.Snow;
            if (net.IsEmpty || !Ground.Ready) { Debug.LogError("[SnowMapLap] no snowmaking network, or the ground never came ready"); Application.Quit(1); yield break; }
            if (Camera != null) Camera.InputEnabled = false;
            Hud.SetToolbox(false);
            SendSim(SimCommandKind.Pause);
            yield return PumpCheckSettle("as the game opened (paused)");
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;

            // The whole network, from above at a slant.
            var lo = new Vector3(float.MaxValue, 0, float.MaxValue);
            var hi = new Vector3(float.MinValue, 0, float.MinValue);
            float ySum = 0;
            int yCount = 0;
            foreach (var p in net.Pipes)
                foreach (var pt in p.Route)
                {
                    var v = SnowOnGround(pt);
                    lo = Vector3.Min(lo, v);
                    hi = Vector3.Max(hi, v);
                    ySum += v.y;
                    yCount++;
                }
            var mid = (lo + hi) * 0.5f;
            mid.y = yCount > 0 ? ySum / yCount : mid.y;
            float span = Mathf.Clamp(Mathf.Max(hi.x - lo.x, hi.z - lo.z) * 1.1f, 600, 9000);

            bool idle = (_simNow?.Snowmaking?.DemandGpm ?? 0) < 1;
            var report = new SnowMapLapReport { frames = frames, span = span, allGuns = idle, guns = net.Guns.Count, pipes = net.Pipes.Count };
            var passes = new (string Name, bool Pipes, bool Tab, SnowMap Map)[]
            {
                ("off", false, false, SnowMap.None),
                ("snow-pipes-row", true, false, SnowMap.None),
                ("tab-no-map", false, true, SnowMap.None),
                ("water-flow", false, true, SnowMap.Flow),
                ("water-pressure", false, true, SnowMap.Pressure),
                ("friction-loss", false, true, SnowMap.Friction),
            };
            var times = new float[frames];
            foreach (var pass in passes)
            {
                SetSnowMapForCapture(SnowMap.None, open: false);
                SetLayerForCapture(MapLayers.SnowGuns, false);
                SetLayerForCapture(MapLayers.SnowPipes, pass.Pipes);
                if (pass.Tab)
                {
                    SetSnowAllGuns(idle);
                    SetSnowMapForCapture(pass.Map);
                }
                else SetSnowAllGuns(false);
                // Settle: the every-gun answer (if asked), the mesh, the textures.
                Camera.Frame(mid, span);
                Camera.SetAngles(0, 50);
                float until = Time.unscaledTime + 20;
                while (pass.Tab && idle && _simNow?.SnowCheck == null && Time.unscaledTime < until) yield return null;
                for (int i = 0; i < 120; i++) yield return null;
                // The lap: one full turn, the same pose at the same frame each pass.
                for (int i = 0; i < frames; i++)
                {
                    Camera.SetAngles(360f * i / frames, 50);
                    yield return null;
                    times[i] = Time.unscaledDeltaTime * 1000f;
                }
                var s = SnowMapLapPass.Of(pass.Name, times);
                report.passes.Add(s);
                Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "[SnowMapLap] {0}: mean {1:F2} ms, p50 {2:F2}, p95 {3:F2}, p99 {4:F2}, worst {5:F2} over {6} frames (map {7}, pipes drawn {8}, every-gun answer {9})",
                    s.name, s.mean, s.p50, s.p95, s.p99, s.worst, frames, _snowView?.Map, _snowView?.Visible ?? false, _snowCheckOn));
            }
            SetSnowMapForCapture(SnowMap.None, open: false);
            SetSnowAllGuns(false);

            var build = BuildInfo.Current;
            report.commit = build.commit;
            report.commitDirty = build.dirty;
            report.measuredUtc = DateTime.UtcNow.ToString("o", System.Globalization.CultureInfo.InvariantCulture);
            report.gpu = SystemInfo.graphicsDeviceName;
            report.cpu = SystemInfo.processorType;
            report.development = Debug.isDebugBuild;
            report.screen = $"{Screen.width}x{Screen.height}";
            report.quality = QualitySettings.names[QualitySettings.GetQualityLevel()];
            var off = report.passes[0];
            foreach (var p in report.passes) { p.meanOverOff = p.mean - off.mean; p.p95OverOff = p.p95 - off.p95; }
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath)));
            File.WriteAllText(outPath, JsonUtility.ToJson(report, true));
            Debug.Log("[SnowMapLap] written " + outPath);
            if (Flow.AppFlow.Instance != null) Flow.AppFlow.Instance.QuitScripted(0);
            else Application.Quit(0);
        }
    }

    [Serializable]
    public sealed class SnowMapLapReport
    {
        public string commit;
        public bool commitDirty;
        public string measuredUtc, gpu, cpu, screen, quality;
        public bool development, allGuns;
        public int frames, guns, pipes;
        public float span;
        public List<SnowMapLapPass> passes = new List<SnowMapLapPass>();
    }

    [Serializable]
    public sealed class SnowMapLapPass
    {
        public string name;
        public float mean, p50, p95, p99, worst, meanOverOff, p95OverOff;

        public static SnowMapLapPass Of(string name, float[] ms)
        {
            var sorted = (float[])ms.Clone();
            Array.Sort(sorted);
            float sum = 0;
            foreach (var m in sorted) sum += m;
            float At(float q) => sorted[Mathf.Clamp(Mathf.CeilToInt(q * sorted.Length) - 1, 0, sorted.Length - 1)];
            return new SnowMapLapPass { name = name, mean = sum / sorted.Length, p50 = At(0.5f), p95 = At(0.95f), p99 = At(0.99f), worst = sorted[sorted.Length - 1] };
        }
    }
}
