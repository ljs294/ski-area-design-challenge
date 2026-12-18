namespace MountainPlanner.Presentation
{
    /// <summary>
    /// Settings › Interface › Snow gun icons (Bug Bash 2 BB123, owner 2026-12-16: "a toggle setting in settings to allow
    /// snowguns icons to always show as dots unless on hover, like the currently functionality from far away"): Pins is
    /// the look as it was (a pin up close, a dot far out); Dots shows every gun as its status dot at any distance, and the
    /// whole pin only on the gun under the pointer. Live and remembered, as <see cref="CameraOptions"/>.
    /// </summary>
    public static class MapOptions
    {
        const string GunDotsKey = "SnowGunDots";
        static bool _loaded, _gunDots;

        /// <summary>Every snow gun shows as a dot unless the pointer is on it.</summary>
        public static bool GunDots { get { Load(); return _gunDots; } }

        static void Load()
        {
            if (_loaded) return;
            _loaded = true;
            _gunDots = SettingsStore.GetInt(GunDotsKey, 0) != 0;
        }

        /// <summary>Forgets what was read, so the next use reads the store again (tests).</summary>
        internal static void Reload() => _loaded = false;

        public static void SetGunDots(bool on, bool remember = true)
        {
            Load();
            _gunDots = on;
            if (remember) SettingsStore.SetInt(GunDotsKey, on ? 1 : 0);
        }
    }
}
