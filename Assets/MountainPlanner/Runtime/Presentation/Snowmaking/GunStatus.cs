using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;

namespace MountainPlanner.Presentation.Snowmaking
{
    /// <summary>A snow gun's light on the map and its card (owner 2026-12-06).</summary>
    public enum GunLight : byte
    {
        /// <summary>Making snow.</summary>
        Green,
        /// <summary>Set to run (Auto or On) but not making snow: waiting on the weather or its trail's target, or forced On while too warm.</summary>
        Yellow,
        /// <summary>Off, or with no hydrant in reach.</summary>
        Red,
    }

    /// <summary>
    /// Task 4.16 commit 3 (owner 2026-12-06): one gun's status for its map icon and card. Green: making snow. Yellow: on Auto
    /// or On but not making snow; with the alert ("!") when it's wanted but short of pressure, air or water (power when the
    /// game has it). Red: Off; with the alert when no hydrant is in reach. Bug Bash 2 BB123 part 2 (owner 2026-12-16): any
    /// light gets the alert when its hydrant's pipe stands over the pipe limit. One pure function, so the map, the card and
    /// the tests agree.
    /// </summary>
    public readonly struct GunStatus
    {
        public readonly GunLight Light;
        /// <summary>A supply problem (or no hydrant): the small "!" beside the icon.</summary>
        public readonly bool Alert;

        public GunStatus(GunLight light, bool alert)
        {
            Light = light;
            Alert = alert;
        }

        /// <summary>
        /// The status of a gun set <paramref name="over"/>, <paramref name="hooked"/> to a hydrant or not, whether the worker's
        /// hour has it <paramref name="makingSnow"/>, and its state in the game's last solve (<see cref="GunState.Idle"/> when
        /// it isn't asked to run, or there's no solve yet).
        /// </summary>
        public static GunStatus Of(GunOverride over, bool hooked, bool makingSnow, GunState state, bool overLimit = false)
        {
            if (!hooked) return new GunStatus(GunLight.Red, true);
            if (over == GunOverride.Off) return new GunStatus(GunLight.Red, overLimit);
            if (makingSnow) return new GunStatus(GunLight.Green, overLimit);
            return new GunStatus(GunLight.Yellow, Short(state) || overLimit);
        }

        /// <summary>BB123 part 2: whether a gun's hydrant stands over the pipe limit in <paramref name="sol"/> (the pipe's pressure
        /// where it is buried, as the solve checks it), and that pressure.</summary>
        public static bool OverLimit(SnowSolution sol, SnowGun gun, out double pipePsi)
        {
            pipePsi = double.NaN;
            if (sol == null || !sol.Solved || gun == null || gun.Hydrant.IsNone) return false;
            int n = sol.Graph.NodeOf(gun.Hydrant);
            if (n < 0 || !sol.Known[n]) return false;
            pipePsi = sol.PipePsi[n];
            return pipePsi > SnowMapColours.LimitPsi;
        }

        /// <summary>Wanted but its supply falls short (pressure, air, water at the hydrant, the source at its floor).</summary>
        public static bool Short(GunState s) =>
            s == GunState.ShortOfPressure || s == GunState.ShortOfAir || s == GunState.NoWater || s == GunState.SourceLow;

        public override string ToString() => Light + (Alert ? " !" : "");
    }
}
