using System;
using MountainPlanner.Domain.Design;

namespace MountainPlanner.Domain.Snowmaking
{
    /// <summary>One step of a gun model (SG-01 v2): the water and hill air it draws, and the warmest wet bulb it runs at.</summary>
    public readonly struct GunStage
    {
        /// <summary>1 to the model's step count (0: too warm, or not running).</summary>
        public readonly int Number;
        /// <summary>The step applies at or below this wet bulb, tenths of a degree Fahrenheit.</summary>
        public readonly int WetBulbTenthsF;
        public readonly int WaterGpm;
        /// <summary>Air from the hill's compressors, cfm (0 for a gun with its own compressor).</summary>
        public readonly int AirCfm;
        public readonly string Conditions;

        public GunStage(int number, int wetBulbTenthsF, int waterGpm, int airCfm, string conditions)
        {
            Number = number;
            WetBulbTenthsF = wetBulbTenthsF;
            WaterGpm = waterGpm;
            AirCfm = airCfm;
            Conditions = conditions;
        }

        public bool IsNone => Number == 0;
    }

    /// <summary>
    /// What a gun model is (SG-01 v2, SG-03 v2, SG-04): its own steps, throw, footprint width, least pressure, water lost
    /// to drift and evaporation, and whether it takes the hill's air. Data rows, never a switch on the model.
    /// </summary>
    public sealed class GunSpec
    {
        public readonly GunModel Model;
        public readonly string Name;
        public readonly string AssetId;
        public readonly int ThrowFt;
        /// <summary>The footprint's width is the throw over this (3 for a tower's spray, 5 for a low sled's).</summary>
        public readonly int WidthDivisor;
        public readonly bool Tower;
        /// <summary>Warmest first; each step's wet bulb is colder than the one before.</summary>
        public readonly GunStage[] Steps;
        /// <summary>SG-02 v2: the least water pressure it runs on at its hydrant, psi.</summary>
        public readonly int MinPsi;
        /// <summary>SG-05 v2: the share of the water drawn that never lands as snow, ‰.</summary>
        public readonly int LossPermille;
        /// <summary>Whether its air comes from the hill's compressors (a fan gun carries its own).</summary>
        public readonly bool HillAir;
        /// <summary>Electric power at the gun while running, watts (shown; the economy prices it later).</summary>
        public readonly int PowerW;
        /// <summary>Whether the Snow gun tool offers it (a row whose model hasn't reached the game is data only).</summary>
        public readonly bool Placeable;

        public GunSpec(GunModel model, string name, string assetId, int throwFt, int widthDivisor, bool tower, GunStage[] steps,
                       int minPsi, int lossPermille, bool hillAir, int powerW, bool placeable)
        {
            if (steps == null || steps.Length == 0) throw new ArgumentException("A gun has at least one step.", nameof(steps));
            for (int i = 0; i < steps.Length; i++)
            {
                if (steps[i].Number != i + 1) throw new ArgumentException("Steps are numbered from 1.", nameof(steps));
                if (i > 0 && steps[i].WetBulbTenthsF >= steps[i - 1].WetBulbTenthsF) throw new ArgumentException("Each step is colder.", nameof(steps));
            }
            Model = model;
            Name = name;
            AssetId = assetId;
            ThrowFt = throwFt;
            WidthDivisor = widthDivisor;
            Tower = tower;
            Steps = steps;
            MinPsi = minPsi;
            LossPermille = lossPermille;
            HillAir = hillAir;
            PowerW = powerW;
            Placeable = placeable;
        }

        public int StepCount => Steps.Length;
        /// <summary>The warmest wet bulb it starts at, tenths °F.</summary>
        public int StartTenthsF => Steps[0].WetBulbTenthsF;
        public GunStage Top => Steps[Steps.Length - 1];
        /// <summary>SM-02: forced on while too warm it still draws its first step's water and air.</summary>
        public GunStage Forced => Steps[0];

        /// <summary>The coldest step a wet bulb allows (SG-01 v2), or none above <see cref="StartTenthsF"/>.</summary>
        public GunStage StepAt(int wetBulbTenthsF)
        {
            GunStage best = default;
            foreach (var s in Steps) if (wetBulbTenthsF <= s.WetBulbTenthsF) best = s;
            return best;
        }

        /// <summary>"step 3 of 6".</summary>
        public string StepText(int number) => $"step {number} of {Steps.Length}";
    }

    /// <summary>
    /// The guns (task 4.16, SG-01 v2…SG-05 v2; owner 2026-12-01: every gun its own numbers, from its real-world equivalent).
    /// Makers are fictional code names only. The SLE sticks are six-step low-air tower guns: 8 cfm at every step, nozzles
    /// sized by tower height inside 10–85 gpm; the ground gun is the same maker's four-step sled; the CSE Super Lynx is a
    /// five-step fan gun with its own compressor that starts warmer, at 30 °F. Step wet bulbs are the warmest each runs at.
    /// </summary>
    public static class GunCatalog
    {
        /// <summary>SG-01 v2: the warmest any model starts at (tenths °F); a forced gun's ask uses one warmer.</summary>
        public static int TooWarmTenthsF { get; }
        /// <summary>The least pressure any model needs (the tools' coarse "needs" before a model is known).</summary>
        public static int LeastMinPsi { get; }

        static GunStage[] Six(int a, int b, int c, int d, int e, int f) => new[]
        {
            new GunStage(1, 280, a, 8, "Marginal"),
            new GunStage(2, 250, b, 8, "Fair"),
            new GunStage(3, 220, c, 8, "Good"),
            new GunStage(4, 180, d, 8, "Very good"),
            new GunStage(5, 140, e, 8, "Excellent"),
            new GunStage(6, 90, f, 8, "Optimal"),
        };

        /// <summary>By <see cref="GunModel"/>'s value.</summary>
        public static readonly GunSpec[] Models =
        {
            new GunSpec(GunModel.Stick10, "SLE stick 10 ft", "sle_stick_gun_10", 30, 3, true, Six(10, 17, 24, 31, 38, 45),
                        200, 250, true, 0, true),
            new GunSpec(GunModel.Stick20, "SLE stick 20 ft", "sle_stick_gun_20", 80, 3, true, Six(12, 22, 34, 46, 58, 70),
                        200, 200, true, 0, true),
            new GunSpec(GunModel.Stick30, "SLE stick 30 ft", "sle_stick_gun_30", 125, 3, true, Six(14, 28, 42, 56, 70, 85),
                        200, 150, true, 0, true),
            // Owner 2026-12-06: its plume fell too close to it; 60 ft, not 30.
            new GunSpec(GunModel.Ground, "SLE ground gun", "sle_ground_gun", 60, 5, false, new[]
            {
                new GunStage(1, 280, 10, 8, "Marginal"),
                new GunStage(2, 240, 20, 8, "Fair"),
                new GunStage(3, 180, 30, 8, "Good"),
                new GunStage(4, 120, 40, 8, "Optimal"),
            }, 200, 250, true, 0, true),
            // Task 4.16 (owner 2026-12-02: "remake this with fan guns in it from 218 and 222"): the fan gun on its carriage and on
            // its platform tower, 4.33's models; the same gun, so the same steps and throw (the tower only lifts it). Owner 2026-12-06:
            // 150 ft, not 225 ("the fans have crazy range").
            new GunSpec(GunModel.SuperLynx, "CSE Super Lynx", "cse_super_lynx_carriage", 150, 3, false, LynxSteps(),
                        100, 100, false, 26_000, true),
            new GunSpec(GunModel.SuperLynxTower, "CSE Super Lynx tower", "cse_super_lynx_tower", 150, 3, true, LynxSteps(),
                        100, 100, false, 26_000, true),
        };

        static GunStage[] LynxSteps() => new[]
        {
            new GunStage(1, 300, 22, 0, "Marginal"),
            new GunStage(2, 260, 50, 0, "Fair"),
            new GunStage(3, 210, 80, 0, "Good"),
            new GunStage(4, 150, 110, 0, "Excellent"),
            new GunStage(5, 90, 142, 0, "Optimal"),
        };

        static GunCatalog()
        {
            int warm = int.MinValue, least = int.MaxValue;
            for (int i = 0; i < Models.Length; i++)
            {
                if ((int)Models[i].Model != i) throw new InvalidOperationException("The gun rows follow GunModel's order.");
                warm = Math.Max(warm, Models[i].StartTenthsF);
                least = Math.Min(least, Models[i].MinPsi);
            }
            TooWarmTenthsF = warm;
            LeastMinPsi = least;
        }

        /// <summary>The least water any gun's stage draws, gpm: under this a pipe's flow could not run one gun (the flow map's floor).</summary>
        public static int LeastStageGpm
        {
            get
            {
                int least = int.MaxValue;
                foreach (var m in Models)
                    foreach (var s in m.Steps) if (s.WaterGpm > 0 && s.WaterGpm < least) least = s.WaterGpm;
                return least == int.MaxValue ? 0 : least;
            }
        }

        public static GunSpec Spec(GunModel m) => (int)m >= 0 && (int)m < Models.Length ? Models[(int)m] : Models[(int)GunModel.Stick20];
    }
}
