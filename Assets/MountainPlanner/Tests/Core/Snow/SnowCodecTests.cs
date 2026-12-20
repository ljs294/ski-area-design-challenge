using System.Diagnostics;
using MountainPlanner.Simulation;
using NUnit.Framework;

namespace MountainPlanner.Tests
{
    // Task 4.36 B2 (PA-156): the live snow's encoder, a plane at a time, writes exactly the bytes the frozen format's
    // one-value-at-a-time writer did (kept here as the reference).
    public sealed class SnowCodecTests
    {
        static void Say(string line) { TestContext.Progress.WriteLine(line); TestContext.Out.WriteLine(line); }

        /// <summary>A keyed, repeatable value (no System.Random in engine-free code).</summary>
        static uint Key(int a, int b)
        {
            unchecked
            {
                uint h = 2166136261u;
                h = (h ^ (uint)a) * 16777619u;
                h = (h ^ (uint)b) * 16777619u;
                h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15;
                return h;
            }
        }

        /// <summary>A field with bare tiles, bare cells in snowy tiles, ragged edge tiles and values of every size and sign.</summary>
        static SnowField Field(int width, int height)
        {
            var f = new SnowField(width, height);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int c = y * width + x;
                    uint k = Key(x, y);
                    bool bareTile = (x / SimSnow.TileCells + y / SimSnow.TileCells) % 3 == 2;
                    if (bareTile || k % 11 == 0) continue;
                    ref var p = ref f.Pack[c];
                    p.Swe = (int)(k % 2_000_000) + 1;
                    p.Liquid = (int)(k % 997);
                    p.SurfaceLiquid = (int)(k % 13);
                    p.SurfaceTemp = -(int)(k % 10_000);
                    p.DeepTemp = -(int)(Key(y, x) % 1_000_000);
                    p.Albedo = (int)(Key(c, 1) % 1_000_000);
                    p.Density = 80_000 + (int)(k % 500_000);
                    f.Type[c] = (byte)(k % 5);
                    f.Age[c] = (byte)k;
                    f.Flags[c] = (byte)(k % 32);
                    f.CycleDay[c] = (byte)(k >> 8);
                    f.NewSince[c] = (ushort)(k >> 16);
                }
            return f;
        }

        /// <summary>The writer as frozen with sidecar v9 (task 4.07 PR A2): each value through Get and Var.</summary>
        static byte[] Reference(SnowField f)
        {
            var o = new SidecarWriter();
            int width = f.Width, tilesX = (width + SimSnow.TileCells - 1) / SimSnow.TileCells;
            int tiles = tilesX * ((f.Height + SimSnow.TileCells - 1) / SimSnow.TileCells);
            for (int t = 0; t < tiles; t++)
            {
                int x0 = t % tilesX * SimSnow.TileCells, y0 = t / tilesX * SimSnow.TileCells;
                int x1 = System.Math.Min(width, x0 + SimSnow.TileCells), y1 = System.Math.Min(f.Height, y0 + SimSnow.TileCells);
                bool any = false;
                for (int y = y0; y < y1 && !any; y++)
                    for (int x = x0; x < x1; x++) if (f.Pack[y * width + x].Swe != 0) { any = true; break; }
                o.U8(any ? 1 : 0);
                if (!any) continue;
                for (int plane = 0; plane < 12; plane++)
                {
                    long prev = 0;
                    for (int y = y0; y < y1; y++)
                        for (int x = x0; x < x1; x++)
                        {
                            long v = SnowCodec.Get(f, y * width + x, plane);
                            o.Var(v - prev);
                            prev = v;
                        }
                }
            }
            return o.ToArray();
        }

        static byte[] Encoded(SnowField f)
        {
            var o = new SidecarWriter();
            SnowCodec.Write(o, f);
            return o.ToArray();
        }

        [TestCase(64, 64)]
        [TestCase(200, 131)]   // ragged tiles on both edges
        [TestCase(1, 1)]
        public void ThePlaneEncoderWritesTheFrozenBytes(int width, int height)
        {
            var f = Field(width, height);
            Assert.That(Encoded(f), Is.EqualTo(Reference(f)));
        }

        [Test, Explicit("Times the encoder on an 11 km field (task 4.36 B2): run it by name"), Category("Report")]
        public void TimeTheEncoderAtElevenKilometres()
        {
            var f = Field(1375, 1375);
            Encoded(f); Reference(f);   // warm both
            var w = Stopwatch.StartNew();
            for (int i = 0; i < 3; i++) Reference(f);
            double before = w.Elapsed.TotalMilliseconds / 3;
            w.Restart();
            byte[] bytes = null;
            for (int i = 0; i < 3; i++) bytes = Encoded(f);
            double after = w.Elapsed.TotalMilliseconds / 3;
            Say($"11 km snow field, {bytes.Length / 1e6:F1} MB: one value at a time {before:F0} ms, a plane at a time {after:F0} ms");
            Assert.That(bytes, Is.EqualTo(Reference(f)));
        }
    }
}
