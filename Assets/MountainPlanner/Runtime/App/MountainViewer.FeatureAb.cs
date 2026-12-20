using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using MountainPlanner.Presentation;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace MountainPlanner.App
{
    /// <summary>
    /// The game audit's step 0 (task 4.36), dev only: <c>-featureab [name,name]</c> beside <c>-benchmark</c> measures what
    /// each look feature costs the graphics card, one feature at a time, on the benchmark's own laps. The frames run in
    /// blocks of <see cref="FeatureBlock"/>: every other block draws the game as it is, and each block between switches
    /// one feature off (the last "feature" switches them all off). A feature's cost in a view is the median, over its
    /// blocks there, of the two neighbouring as-it-is blocks' GPU time less its own (frame timings arrive a few frames late, hence the settle): each block is compared only with
    /// the quarter second either side of it, so the camera's movement along a leg falls out. The features take their
    /// turns in a shuffled order (a keyed hash), so no feature keeps meeting the same part of a leg (the first version
    /// cycled in order, and its 8 s cycle ran in step with the 9 s legs). The first frames after each switch are dropped.
    /// The costs go to <c>&lt;out&gt;_featureab.json</c> and the log.
    /// A switch here is the feature's own review switch, so its code stays compiled in: the number is what the feature
    /// costs while it draws, a lower bound on what removing it would save. The benchmark's own report from such a run
    /// is not a benchmark of the game (half its frames miss a feature).
    /// </summary>
    public sealed partial class MountainViewer
    {
        const int FeatureBlock = 30, FeatureSettle = 8, FeaturePairs = 1 << 10;

        sealed class FeatureSwitch
        {
            public string Name;
            public Action<bool> Set;
        }

        [Serializable]
        sealed class FeatureAbReport
        {
            public string quality;
            public int block = FeatureBlock, settle = FeatureSettle;
            public FeatureAbFeature[] features;
        }

        [Serializable]
        sealed class FeatureAbFeature
        {
            public string name;
            public float medianCostMs, mostCostMs;
            public string mostCostLeg;
            public FeatureAbLeg[] legs;
        }

        [Serializable]
        sealed class FeatureAbLeg
        {
            public string name;
            public int pairs;
            public float costMs;
        }

        /// <summary>One block's frames: its median GPU time, the feature off in it (-1 none) and whether it stayed in one leg.</summary>
        struct FeatureBlockResult
        {
            public float Median;
            public int Off, Leg;
            public bool Whole;
        }

        FeatureSwitch[] _featureAb;
        float[][] _featureCost;   // [leg * features + feature]: each pair's cost there
        int[] _featureCostCount;
        int[] _featureOrder;      // this round's shuffled turn order
        readonly float[] _featureBlockGpu = new float[FeatureBlock];
        int _featureBlockCount, _featureBlockLeg = -1;
        bool _featureBlockWhole, _featureRecording;
        FeatureBlockResult _featureBefore, _featureMiddle;   // the two blocks before the one being filled
        int _featureOff = -1;   // the feature switched off in this block; -1 none (the game as it is)
        bool _featureMogulsOff;
        static GlobalKeyword s_mogulKeyword;

        /// <summary>The features this run can switch.</summary>
        List<FeatureSwitch> FeatureSwitches()
        {
            var list = new List<FeatureSwitch>();
            var states = _resort.States;
            if (states != null && SnowEdge.On) list.Add(new FeatureSwitch { Name = "snow-edges", Set = on => SnowEdge.SetOn(on) });
            if (TreeWells.On) list.Add(new FeatureSwitch { Name = "tree-wells", Set = on => TreeWells.SetOn(on) });
            if (!_weatherView.NoGlint) list.Add(new FeatureSwitch { Name = "sparkle", Set = on => _weatherView.NoGlint = !on });
            s_mogulKeyword = GlobalKeyword.Create("SNOW_MOGULS");
            if (Shader.IsKeywordEnabled(s_mogulKeyword))
                list.Add(new FeatureSwitch { Name = "mogul-code", Set = on => { _featureMogulsOff = !on; Shader.SetKeyword(s_mogulKeyword, on); } });
            if (GroundLayers.GrassVariation)
                list.Add(new FeatureSwitch { Name = "grass-variation", Set = on => { GroundLayers.SetGrassVariation(on); states?.PushTrailGrassParams(); } });
            var occlusion = new List<ScriptableRendererFeature>();
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
                foreach (var data in urp.rendererDataList)
                    if (data != null)
                        foreach (var feature in data.rendererFeatures)
                            if (feature != null && feature.isActive && feature.GetType().Name == "ScreenSpaceAmbientOcclusion") occlusion.Add(feature);
            if (occlusion.Count > 0)
                list.Add(new FeatureSwitch { Name = "ambient-occlusion", Set = on => { foreach (var f in occlusion) f.SetActive(on); } });
            if (states?.Fine != null) list.Add(new FeatureSwitch { Name = "fine-snow", Set = on => states.Fine.SetDrawn(on) });
            if (states != null && states.LiftOn) list.Add(new FeatureSwitch { Name = "snow-shell", Set = on => states.LiftOn = on });
            return list;
        }

        /// <summary>Reads <c>-featureab</c> and lays out the buffers; false without the switch. Called once the mountain,
        /// the crowd and the live snow are in, before the warm-up lap.</summary>
        bool BeginFeatureAb(string[] args, BenchmarkPath path)
        {
            int at = Array.IndexOf(args, "-featureab");
            if (at < 0) return false;
            var all = FeatureSwitches();
            string only = at + 1 < args.Length && !args[at + 1].StartsWith("-", StringComparison.Ordinal) ? args[at + 1] : null;
            if (only != null)
            {
                var wanted = only.Split(',');
                all.RemoveAll(f => Array.IndexOf(wanted, f.Name) < 0);
            }
            if (all.Count == 0)
            {
                Debug.LogWarning("[FeatureAB] no feature to switch: the laps run as they are");
                return false;
            }
            var singles = all.ToArray();
            if (singles.Length > 1) all.Add(new FeatureSwitch { Name = "all-of-them", Set = on => { foreach (var f in singles) f.Set(on); } });
            _featureAb = all.ToArray();
            _featureOrder = new int[_featureAb.Length];
            _featureCost = new float[path.LegCount * _featureAb.Length][];
            _featureCostCount = new int[_featureCost.Length];
            for (int i = 0; i < _featureCost.Length; i++) _featureCost[i] = new float[FeaturePairs];
            var names = new string[_featureAb.Length];
            for (int i = 0; i < names.Length; i++) names[i] = _featureAb[i].Name;
            Debug.Log($"[FeatureAB] switching {string.Join(", ", names)} in blocks of {FeatureBlock} frames, shuffled; this run's benchmark report is not the game's");
            return true;
        }

        /// <summary>This round's turn order: every feature once, shuffled by a hash of the round's number.</summary>
        void ShuffleFeatures(int round)
        {
            int n = _featureOrder.Length;
            for (int i = 0; i < n; i++) _featureOrder[i] = i;
            uint h = unchecked((uint)round * 0x9E3779B9u + 0x7F4A7C15u);
            for (int i = n - 1; i > 0; i--)
            {
                h ^= h >> 16; h = unchecked(h * 0x85EBCA6Bu); h ^= h >> 13; h = unchecked(h * 0xC2B2AE35u); h ^= h >> 16;
                int j = (int)(h % (uint)(i + 1));
                (_featureOrder[i], _featureOrder[j]) = (_featureOrder[j], _featureOrder[i]);
            }
        }

        /// <summary>Sets this frame's block: the game as it is on even blocks, one feature off on the odd ones. Runs in the
        /// warm-up lap too (<paramref name="measured"/> false), so each side's shader variants are in before measuring.</summary>
        void FeatureAbFrame(int frame, bool measured)
        {
            if (_featureAb == null) return;
            if (measured != _featureRecording)
            {
                _featureRecording = measured;
                _featureBlockCount = 0;
                _featureBefore = _featureMiddle = new FeatureBlockResult { Off = -2 };
            }
            if (frame % FeatureBlock == 0)
            {
                if (measured && frame > 0) CloseFeatureBlock();
                int block = frame / FeatureBlock, turn = block / 2, n = _featureAb.Length;
                if (block % 2 == 1 && turn % n == 0 || block == 0) ShuffleFeatures(turn / n);
                int off = block % 2 == 0 ? -1 : _featureOrder[turn % n];
                if (off != _featureOff)
                {
                    if (_featureOff >= 0) _featureAb[_featureOff].Set(true);
                    if (off >= 0) _featureAb[off].Set(false);
                    _featureOff = off;
                }
                _featureBlockCount = 0;
                _featureBlockLeg = -1;
                _featureBlockWhole = true;
            }
            // The fine snow sets the mogul keyword again whenever a tile goes up (FineSnowAtlas): held off here meanwhile.
            if (_featureMogulsOff) Shader.SetKeyword(s_mogulKeyword, false);
        }

        void FeatureAbRecord(int frame, int leg, float gpuMs)
        {
            if (_featureAb == null) return;
            if (_featureBlockLeg < 0) _featureBlockLeg = leg;
            else if (leg != _featureBlockLeg) _featureBlockWhole = false;
            if (gpuMs <= 0 || frame % FeatureBlock < FeatureSettle || _featureBlockCount >= FeatureBlock) return;
            _featureBlockGpu[_featureBlockCount++] = gpuMs;
        }

        /// <summary>Ends the block just filled; an as-it-is block that ends a with / without / with run of whole blocks in
        /// one leg gives that feature one more cost there. Allocates nothing.</summary>
        void CloseFeatureBlock()
        {
            Array.Sort(_featureBlockGpu, 0, _featureBlockCount);
            int n = _featureBlockCount;
            var now = new FeatureBlockResult
            {
                Median = n == 0 ? -1 : n % 2 == 1 ? _featureBlockGpu[n / 2] : (_featureBlockGpu[n / 2 - 1] + _featureBlockGpu[n / 2]) / 2,
                Off = _featureOff, Leg = _featureBlockLeg, Whole = _featureBlockWhole && n >= FeatureBlock / 2,
            };
            var before = _featureBefore;
            var middle = _featureMiddle;
            if (now.Off == -1 && middle.Off >= 0 && before.Off == -1 && now.Whole && middle.Whole && before.Whole
                && now.Leg == middle.Leg && before.Leg == middle.Leg)
            {
                int k = middle.Leg * _featureAb.Length + middle.Off;
                if (_featureCostCount[k] < FeaturePairs) _featureCost[k][_featureCostCount[k]++] = (before.Median + now.Median) / 2 - middle.Median;
            }
            _featureBefore = middle;
            _featureMiddle = now;
        }

        /// <summary>Switches everything back on and writes the report.</summary>
        void EndFeatureAb(string file, BenchmarkPath path)
        {
            if (_featureAb == null) return;
            if (_featureOff >= 0) _featureAb[_featureOff].Set(true);
            _featureOff = -1;
            int count = _featureAb.Length;
            var report = new FeatureAbReport { quality = QualitySettings.names[QualitySettings.GetQualityLevel()], features = new FeatureAbFeature[count] };
            var costs = new float[path.LegCount];
            for (int f = 0; f < count; f++)
            {
                var feature = new FeatureAbFeature { name = _featureAb[f].Name, legs = new FeatureAbLeg[path.LegCount], mostCostMs = float.MinValue };
                int n = 0, pairs = 0;
                for (int leg = 0; leg < path.LegCount; leg++)
                {
                    int k = leg * count + f;
                    bool any = _featureCostCount[k] > 0;
                    float cost = any ? FeatureMedian(_featureCost[k], _featureCostCount[k]) : 0;
                    feature.legs[leg] = new FeatureAbLeg { name = path.LegName(leg), pairs = _featureCostCount[k], costMs = cost };
                    if (!any) continue;
                    pairs += _featureCostCount[k];
                    costs[n++] = cost;
                    if (cost > feature.mostCostMs) { feature.mostCostMs = cost; feature.mostCostLeg = path.LegName(leg); }
                }
                feature.medianCostMs = n == 0 ? 0 : FeatureMedian(costs, n);
                if (n == 0) feature.mostCostMs = 0;
                report.features[f] = feature;
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "[FeatureAB] {0}: {1:+0.000;-0.000} ms GPU (median over {2} legs, {3} pairs), most {4:+0.000;-0.000} ms at {5}",
                                        feature.name, feature.medianCostMs, n, pairs, feature.mostCostMs, feature.mostCostLeg));
            }
            File.WriteAllText(file, JsonUtility.ToJson(report, true));
            Debug.Log($"[FeatureAB] written to {file}");
            _featureAb = null;
        }

        static float FeatureMedian(float[] values, int count)
        {
            var sorted = new float[count];
            Array.Copy(values, sorted, count);
            Array.Sort(sorted);
            return count % 2 == 1 ? sorted[count / 2] : (sorted[count / 2 - 1] + sorted[count / 2]) / 2;
        }
    }
}
