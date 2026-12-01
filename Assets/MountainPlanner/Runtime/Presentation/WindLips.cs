using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Snow;
using MountainPlanner.Domain.Weather;
using UnityEngine;

namespace MountainPlanner.Presentation
{
    /// <summary>
    /// Task 4.08 PR C-c (the owner's A3-1; 2026-12-01: "dramatic to form cornices in some areas ... noticeable in game"): the
    /// C# twin of WindLips.hlsl, and the lip map it reads. The site's lee crests (<see cref="LeeCrests"/>, found once at open on
    /// a worker) go up as a 2 m RGBA8 texture over the crests' box: R the signed distance to the nearest crest (± <see cref="Reach"/>,
    /// + toward the lee), G its score, B its cornice share (<see cref="LeeCrests.CorniceRankStart"/>). Built work zeroes the score under it (<see cref="Trim"/>): trails, lift lines, roads,
    /// buildings and earthwork cut the lips and cornices there, and an undo brings them back. Drawn only: nothing is saved,
    /// and the cursor, camera and skiers stand on the snow without the lips.
    /// </summary>
    public sealed class WindLips : IDisposable
    {
        public const float Reach = (float)LeeCrests.Reach;
        public const float Share = 0.5f, Most = 2.0f, Least = 0.4f, Full = 0.8f, ScoreFull = 0.5f;
        public const float Back = 2.5f, BackLeast = 2, Out = 0.8f, OutLeast = 1, Step = 0.25f;
        public const float CorniceShare = 2.2f, CorniceMost = 6, CorniceThick = 1.1f, CorniceThickMost = 3, CorniceLeast = 0.6f;
        public const float CrackBack = 0.6f, CrackWidth = 0.25f, CrackShade = 0.45f;
        /// <summary>The lee's loaded snow sizes a lip and cornice: the deepest of the crest and LoadNear and LoadFar metres down its lee.</summary>
        public const float LoadStep = 2, LoadNear = 8, LoadFar = 16;
        /// <summary>The scoop under a cornice (<see cref="Scoop"/>).</summary>
        public const float ScoopIn = 1, ScoopReach = 1.3f, ScoopLeave = 0.15f;
        /// <summary>The clearing winds' weight beside the storms' in the loading rose (the storms bring the snow, the clearing wind reloads it).</summary>
        public const double ClearingWeight = 0.5;

        public static readonly int MapId = Shader.PropertyToID("_LipMap"), RectId = Shader.PropertyToID("_LipRect"), ParamsId = Shader.PropertyToID("_LipParams");

        /// <summary>The lips and cornices show (<c>-windlips off</c> draws the snow without them, for the review's A/B).</summary>
        public static bool On { get; private set; } = true;
        public static void SetOn(bool on) => On = on;
        /// <summary>Review runs only (<c>-lipsdebug</c>): the shell shows the lip map in false colour.</summary>
        public static bool Debug;

        static float Smoothstep(float a, float b, float x)
        {
            float t = Mathf.Clamp01((x - a) / (b - a));
            return t * t * (3 - 2 * t);
        }

        /// <summary>The lip's full height (m) over snow this deep.</summary>
        public static float Height(float depth) => Mathf.Min(Share * depth, Most) * Smoothstep(Least, Full, depth);

        /// <summary>The roll's shape across the crest (0-1) at <paramref name="d"/> metres from it (+ lee).</summary>
        public static float Shape(float d, float height)
        {
            float w = d < 0 ? Mathf.Max(BackLeast, Back * height) : Mathf.Max(OutLeast, Out * height);
            float t = Mathf.Clamp01(Mathf.Abs(d) / w);
            float q = 1 - t * t;
            return q * q;
        }

        /// <summary>What the lip adds to the snow's lift at <paramref name="d"/> from a crest of this score.</summary>
        public static float Lift(float d, float score, float depth)
        {
            if (score <= 0 || depth <= Least) return 0;
            float h = Height(depth) * Mathf.Clamp01(score / ScoreFull);
            return h * Shape(d, h);
        }

        /// <summary>
        /// The snow the wind takes from the lee under a cornice (m, 0 or more) at <paramref name="d"/> metres from its crest (+ lee):
        /// deepening over <see cref="ScoopIn"/> to all but <see cref="ScoopLeave"/>, ending <see cref="ScoopReach"/> × the reach out.
        /// </summary>
        public static float Scoop(float d, float share, float load, float depth)
        {
            if (share <= 0 || d <= 0) return 0;
            float w = CorniceSize(load, share).x * ScoopReach;
            if (w <= 0.05f) return 0;
            return Mathf.Max(0, depth - ScoopLeave) * share * Smoothstep(0, ScoopIn, d) * (1 - Smoothstep(0.7f * w, w, d));
        }

        /// <summary>A cornice's reach out over the drop and its thickness (m) over snow this deep, on a crest with this cornice share.</summary>
        public static Vector2 CorniceSize(float depth, float share)
        {
            float c = share * Smoothstep(CorniceLeast, CorniceLeast + 0.4f, depth);
            return new Vector2(Mathf.Min(CorniceShare * depth, CorniceMost), Mathf.Min(CorniceThick * depth, CorniceThickMost)) * c;
        }

        /// <summary>
        /// The loading rose from the site's weather: each third of the year's storm arrival octants plus its clearing winds' at
        /// <see cref="ClearingWeight"/> (true north first), weighted by the snow the third brings (its snow-phase liquid; every
        /// third alike if the rows have none), turned onto the grid by <paramref name="convergenceDegrees"/>.
        /// </summary>
        public static LeeCrests.Rose RoseOf(WeatherRows rows, double convergenceDegrees)
        {
            var from = new double[8];
            double snow = 0;
            for (int t = 0; t < WeatherRows.Thirds; t++) snow += Math.Max(0, rows.TargetSnowLiquid[t]);
            for (int t = 0; t < WeatherRows.Thirds; t++)
            {
                double w = snow > 0 ? Math.Max(0, rows.TargetSnowLiquid[t]) / snow : 1.0 / WeatherRows.Thirds;
                for (int o = 0; o < 8; o++)
                    from[o] += w * (rows.ArrivalOctants[t * 8 + o] + ClearingWeight * rows.ClearingOctants[t * 8 + o]);
            }
            return new LeeCrests.Rose(from, convergenceDegrees);
        }

        public readonly LeeCrests Crests;
        readonly Texture2D _map;
        readonly byte[] _base, _shown;
        readonly int _i0, _j0, _w, _d;
        readonly int[] _scored;   // the map's texels with a crest (indices into _base / 4)
        Vector4 _rect;

        /// <summary>Main thread: the map over the crests' box. Null-safe: a site with no crests gets an empty map that draws nothing.</summary>
        public WindLips(LeeCrests crests)
        {
            Crests = crests;
            _i0 = crests.I0; _j0 = crests.J0;
            _w = Math.Max(1, crests.I1 - crests.I0);
            _d = Math.Max(1, crests.J1 - crests.J0);
            _base = new byte[_w * _d * 4];
            var scored = new List<int>();
            for (int j = 0; j < _d; j++)
                for (int i = 0; i < _w; i++)
                {
                    int k = j * _w + i;
                    if (crests.I1 <= crests.I0) { _base[k * 4] = 255; continue; }
                    int s = (_j0 + j) * crests.Width + _i0 + i;
                    _base[k * 4] = (byte)Mathf.Clamp(Mathf.RoundToInt((crests.Distance[s] / Reach * 0.5f + 0.5f) * 255), 0, 255);
                    _base[k * 4 + 1] = (byte)Mathf.Clamp(Mathf.RoundToInt(crests.Score[s] * 255), 0, 255);
                    _base[k * 4 + 2] = (byte)Mathf.Clamp(Mathf.RoundToInt(crests.Cornice[s] * 255), 0, 255);
                    if (_base[k * 4 + 1] > 0) scored.Add(k);
                }
            _scored = scored.ToArray();
            _shown = (byte[])_base.Clone();
            _map = new Texture2D(_w, _d, TextureFormat.RGBA32, false, true)
            {
                name = "Wind lips", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave,
            };
            _map.SetPixelData(_shown, 0);
            _map.Apply(false, false);
            float west = (float)(crests.West + _i0 * LeeCrests.Spacing), south = (float)(crests.South + _j0 * LeeCrests.Spacing);
            _rect = new Vector4(west, south, 1f / (float)(_w * LeeCrests.Spacing), 1f / (float)(_d * LeeCrests.Spacing));
            Push();
        }

        /// <summary>Texels with a crest on the map.</summary>
        public int ScoredTexels => _scored.Length;

        /// <summary>Sets the shaders' globals (the map, where it lies, on and debug).</summary>
        public void Push()
        {
            Shader.SetGlobalTexture(MapId, _map);
            Shader.SetGlobalVector(RectId, _rect);
            Shader.SetGlobalVector(ParamsId, new Vector4(On ? 1 : 0, Debug ? 1 : 0, 0, 0));
        }

        /// <summary>
        /// Zeroes the score of every crest texel whose centre (world x, z) stands on built work (<paramref name="cut"/>), restoring
        /// the rest; uploads only if anything changed. Cheap: only the texels with a crest are asked.
        /// </summary>
        public bool Trim(Func<float, float, bool> cut)
        {
            bool changed = false;
            foreach (int k in _scored)
            {
                int i = k % _w, j = k / _w;
                float x = _rect.x + (i + 0.5f) * (float)LeeCrests.Spacing, z = _rect.y + (j + 0.5f) * (float)LeeCrests.Spacing;
                bool gone = cut(x, z);
                byte score = gone ? (byte)0 : _base[k * 4 + 1], cornice = gone ? (byte)0 : _base[k * 4 + 2];
                if (_shown[k * 4 + 1] == score && _shown[k * 4 + 2] == cornice) continue;
                _shown[k * 4 + 1] = score;
                _shown[k * 4 + 2] = cornice;
                changed = true;
            }
            if (!changed) return false;
            _map.SetPixelData(_shown, 0);
            _map.Apply(false, false);
            return true;
        }

        public void Dispose()
        {
            Shader.SetGlobalVector(ParamsId, Vector4.zero);
            if (_map == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(_map);
            else UnityEngine.Object.DestroyImmediate(_map);
        }

        /// <summary>Before a site's lips are in (and after it closes): none drawn.</summary>
        public static void Clear() => Shader.SetGlobalVector(ParamsId, Vector4.zero);
    }
}
