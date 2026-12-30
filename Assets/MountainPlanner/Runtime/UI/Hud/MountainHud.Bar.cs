using MountainPlanner.Domain.Measure;
using MountainPlanner.Presentation;
using MountainPlanner.Simulation;
using MountainPlanner.UI.Hud;
using UnityEngine;
using UnityEngine.UIElements;

namespace MountainPlanner.UI
{
    /// <summary>
    /// The status bar (task P2-02, the mockup's .bar): Toolbox and Analysis, the resort's name, pause, the day and date,
    /// the clock, the four speeds, then (greyed until the simulation, Phase 4) the bank balance, the open lifts and
    /// trails and the guests, the elevation under the pointer with the info layer's reading, and Save.
    /// </summary>
    public sealed partial class MountainHud
    {
        VisualElement _bar, _readout, _readoutSwatch, _speedPopover;
        Label _day, _date, _clockHm, _clockS, _clockAmPm, _elevation, _readoutLead, _readoutFigure, _readoutTail, _weather;
        Button _pause, _when, _speedFine;
        HudIcon _pauseIcon;
        readonly Button[] _speeds = new Button[MaxSpeed];
        Button[] _fineButtons = System.Array.Empty<Button>();
        int[] _fineValues = System.Array.Empty<int>();
        /// <summary>The bar's four speed presets (Pacing.PresetSpeeds: 1×, 18×, 32×, Max).</summary>
        public const int MaxSpeed = 4;
        string _shownDay, _shownDate;
        int _shownSecond = -1, _shownSpeed = -1, _shownMult = -1, _shownElevation = int.MinValue;
        int _shownPaused = -1, _shownMaxMode = -1, _shownNightCap = -1;
        bool _speedPopoverOpen;
        static readonly string[] SpeedLabels = MakeSpeedLabels();
        static readonly string[] NightSpeedLabels = MakeNightSpeedLabels();

        static string[] MakeSpeedLabels()
        {
            var a = new string[65];
            a[0] = "MAX";
            for (int i = 1; i < a.Length; i++) a[i] = i + "×";
            return a;
        }

        static string[] MakeNightSpeedLabels()
        {
            var a = new string[65];
            a[0] = "MAX";
            for (int i = 1; i < a.Length; i++) a[i] = i + "× (night)";
            return a;
        }
        long _shownInfo = long.MinValue;
        // Task 4.09 PR B: the lake readout's own key (kind 8: the figures use 1-7) and the line it shows; the ice rim's blue.
        const long LakeReadoutKey = 8L << 40;
        static readonly Color LakeSwatch = new Color(0.75f, 0.85f, 0.90f);
        string _shownLakeLine;
        UnitSystem _shownUnits = (UnitSystem)(-1);

        /// <summary>
        /// "10,029 ft" for every elevation the mountain has, per unit system, made once when it opens
        /// (<see cref="PrepareElevations"/>): the readout changes almost every refresh while the camera moves.
        /// </summary>
        readonly string[][] _elevationText = new string[2][];
        readonly int[] _elevationFirstKey = new int[2];
        /// <summary>The info readout's figures ("47%", "SE · 135°", "2 ft 4 in"), made the first time each shows and kept.</summary>
        readonly System.Collections.Generic.Dictionary<long, string> _infoText = new System.Collections.Generic.Dictionary<long, string>();

        void WireBar()
        {
            _bar = _root.Q("bar");
            _day = _root.Q<Label>("bar-day");
            _date = _root.Q<Label>("bar-date");
            _clockHm = _root.Q<Label>("bar-clock-hm");
            _clockS = _root.Q<Label>("bar-clock-s");
            _clockAmPm = _root.Q<Label>("bar-clock-ampm");
            _elevation = _root.Q<Label>("bar-elev-value");
            _weather = _root.Q<Label>("bar-weather");
            _readout = _root.Q("bar-readout");
            _readoutSwatch = _root.Q("bar-readout-swatch");
            _readoutLead = _root.Q<Label>("bar-readout-lead");
            _readoutFigure = _root.Q<Label>("bar-readout-figure");
            _readoutTail = _root.Q<Label>("bar-readout-tail");
            _pause = _root.Q<Button>("bar-pause");
            _pauseIcon = _root.Q<HudIcon>("bar-pause-icon");
            _when = _root.Q<Button>("bar-when");
            _speedFine = _root.Q<Button>("bar-speed-fine");
            _speedPopover = _root.Q("bar-speed-popover");
            _bar.RegisterCallback<GeometryChangedEvent>(_ => FitBar());
            _pause.clicked += () => { CloseSpeedPopover(); PauseChosen?.Invoke(); };
            for (int i = 0; i < _speeds.Length; i++)
            {
                int speed = i + 1;
                _speeds[i] = _root.Q<Button>("bar-speed-" + speed);
                _speeds[i].clicked += () => { CloseSpeedPopover(); SpeedChosen?.Invoke(speed); };
            }
            if (_speedFine != null && _speedPopover != null)
            {
                _speedFine.clicked += ToggleSpeedPopover;
                var ladder = Pacing.Default.Speeds;
                _fineValues = new int[ladder.Length];
                _fineButtons = new Button[ladder.Length];
                _speedPopover.Clear();
                for (int i = 0; i < ladder.Length; i++)
                {
                    int m = ladder[i];
                    _fineValues[i] = m;
                    var b = new Button { name = "bar-speed-opt-" + i, text = m < SpeedLabels.Length ? SpeedLabels[m] : m + "×" };
                    b.AddToClassList("spdp__opt");
                    b.AddToClassList("mono");
                    b.clicked += () => { CloseSpeedPopover(); SpeedMultiplierChosen?.Invoke(m); };
                    _speedPopover.Add(b);
                    _fineButtons[i] = b;
                }
            }
            _root.Q<Button>("bar-toolbox").clicked += () => { CloseSpeedPopover(); ToggleToolbox(); };
            _root.Q<Button>("bar-analysis").clicked += () => { CloseSpeedPopover(); ToggleAnalysis(); };
            _root.Q<Button>("bar-resort").clicked += () => { CloseSpeedPopover(); SetStats(!_statsOpen); };
            _when.clicked += () => { CloseSpeedPopover(); OpenAnalysisTab("weather"); };
        }

        void ToggleSpeedPopover()
        {
            if (_speedPopover == null) return;
            _speedPopoverOpen = !_speedPopoverOpen;
            _speedPopover.EnableInClassList("hidden", !_speedPopoverOpen);
            if (_speedPopoverOpen && _speedFine != null)
            {
                float x = _speedFine.worldBound.x;
                if (!float.IsNaN(x) && x > 0) _speedPopover.style.left = Mathf.Max(8f, x - 60f);
            }
        }

        void CloseSpeedPopover()
        {
            if (!_speedPopoverOpen || _speedPopover == null) return;
            _speedPopoverOpen = false;
            _speedPopover.EnableInClassList("hidden", true);
        }

        bool _compact;
        float _fullBar;

        /// <summary>The bar goes compact when its cells don't fit the screen's width, and back when they would.</summary>
        void FitBar()
        {
            float sum = 0;
            foreach (var cell in _bar.Children())
                if (!cell.ClassListContains("grow") && !cell.ClassListContains("hud-plate")) sum += cell.layout.width;   // the see-through plate spans the bar
            float room = _bar.contentRect.width;
            if (float.IsNaN(sum) || room <= 0) return;
            if (!_compact)
            {
                _fullBar = sum;
                if (sum > room + 0.5f) SetCompact(true);
            }
            else if (_fullBar <= room) SetCompact(false);
        }

        void SetCompact(bool compact)
        {
            _compact = compact;
            _bar.EnableInClassList("bar--compact", compact);
        }

        /// <summary>
        /// Back-compat overload for tests and callers passing a preset index (1–4) only.
        /// </summary>
        public void SetClock(ViewTime now, int speed, bool paused, string day, string date)
        {
            var presets = Pacing.Default.PresetSpeeds;
            int mult = speed >= 1 && speed <= presets.Length ? presets[speed - 1] : 1;
            SetClock(now, speed, mult, mult == 0, false, paused, day, date);
        }

        /// <summary>
        /// The bar's clock from a simulation snapshot (TM-03 v2): face time, preset (1–4, or 0 for custom fine speed),
        /// requested multiplier (1..64 or 0 = Max), night-rate auto-normalization state, pause, and day/date cells.
        /// </summary>
        public void SetClock(ViewTime now, int speed, int multiplier, bool maxMode, bool nightCapped, bool paused, string day, string date)
        {
            if (now.SecondOfDay != _shownSecond)
            {
                int was = _shownSecond;
                _shownSecond = now.SecondOfDay;
                if (was < 0 || was / 60 != now.SecondOfDay / 60) _clockHm.text = HudText.HoursMinutes(now.SecondOfDay);
                _clockS.text = HudText.Seconds(now.SecondOfDay);
                _clockAmPm.text = HudText.AmPm(now.SecondOfDay);
            }
            if (!ReferenceEquals(day, _shownDay)) _day.text = _shownDay = day;
            if (!ReferenceEquals(date, _shownDate)) _date.text = _shownDate = date;
            int p = paused ? 1 : 0, mm = maxMode ? 1 : 0, nc = nightCapped ? 1 : 0;
            if (speed == _shownSpeed && multiplier == _shownMult && mm == _shownMaxMode && nc == _shownNightCap && p == _shownPaused) return;
            _shownSpeed = speed;
            _shownMult = multiplier;
            _shownMaxMode = mm;
            _shownNightCap = nc;
            _shownPaused = p;
            int lit = speed > 0 ? speed : PresetLitForMultiplier(multiplier);
            for (int i = 0; i < _speeds.Length; i++) _speeds[i].EnableInClassList("spd__b--on", lit > i);
            if (_speedFine != null)
            {
                int shown = nightCapped ? Pacing.Default.MaxNightSpeed : maxMode ? 0 : Mathf.Clamp(multiplier, 0, SpeedLabels.Length - 1);
                _speedFine.text = nightCapped && shown < NightSpeedLabels.Length ? NightSpeedLabels[shown] : SpeedLabels[shown];
                _speedFine.EnableInClassList("spd__fine--max", maxMode && !paused);
                _speedFine.EnableInClassList("spd__fine--night", nightCapped);
            }
            for (int i = 0; i < _fineButtons.Length; i++)
                _fineButtons[i].EnableInClassList("spdp__opt--on", !maxMode && _fineValues[i] == multiplier);
            _bar.EnableInClassList("bar--paused", paused);
            _pauseIcon.Icon = paused ? "s-play" : "s-pause";
            _pause.tooltip = PauseTip(paused);
            RetintSoon();
        }

        static int PresetLitForMultiplier(int mult)
        {
            if (mult <= 0) return MaxSpeed;
            var presets = Pacing.Default.PresetSpeeds;
            int lit = 1;
            for (int i = 0; i < presets.Length; i++)
                if (presets[i] > 0 && mult >= presets[i]) lit = i + 1;
            return lit;
        }

        /// <summary>When the units change, every figure redraws: the elevation, the readout, the legend and the stats.</summary>
        void CheckUnits()
        {
            var units = DisplayUnits.Current;
            if (units == _shownUnits) return;
            _shownUnits = units;
            _shownElevation = int.MinValue + 1;
            _shownInfo = long.MinValue;
            _shownLegend = "\0";   // forces the legend to rebuild
            if (_statsOpen) FillStats();
        }

        /// <summary>
        /// Makes the elevation readout's text for every elevation between <paramref name="minMetres"/> and
        /// <paramref name="maxMetres"/> (the mountain's range, with a margin), in both unit systems, so the readout never
        /// allocates while the camera moves. Call when a mountain opens.
        /// </summary>
        public void PrepareElevations(double minMetres, double maxMetres)
        {
            foreach (UnitSystem units in new[] { UnitSystem.Metric, UnitSystem.Imperial })
            {
                int first = UnitFormat.ElevationKey(minMetres, units), last = UnitFormat.ElevationKey(maxMetres, units);
                var text = new string[Mathf.Max(0, last - first + 1)];
                for (int i = 0; i < text.Length; i++) text[i] = UnitFormat.ElevationFromKey(first + i, units);
                _elevationText[(int)units] = text;
                _elevationFirstKey[(int)units] = first;
            }
        }

        string ElevationText(int key, UnitSystem units)
        {
            var text = _elevationText[(int)units];
            int i = key - _elevationFirstKey[(int)units];
            return text != null && i >= 0 && i < text.Length ? text[i] : UnitFormat.ElevationFromKey(key, units);
        }

        /// <summary>
        /// Task 4.05 PR C: the weather line under the clock (temperature at base · summit, the forecast's snow in the next
        /// 24 hours). The caller builds the text only when a shown figure changes, so this never allocates on its own.
        /// </summary>
        public void SetWeather(string line, string tip)
        {
            if (_weather == null) return;
            _weather.EnableInClassList("nodata", false);
            if (_weather.text != line) _weather.text = line;
            if (_weather.tooltip != tip) _weather.tooltip = tip;
        }

        /// <summary>The elevation under the pointer in metres (NaN: off the terrain, or over the HUD).</summary>
        public void SetElevation(float elevation)
        {
            CheckUnits();
            int shown = float.IsNaN(elevation) ? int.MinValue : UnitFormat.ElevationKey(elevation, _shownUnits);
            if (shown == _shownElevation) return;
            _shownElevation = shown;
            bool none = shown == int.MinValue;
            _elevation.text = none ? UnitFormat.NoElevation(_shownUnits) : ElevationText(shown, _shownUnits);
            _elevation.EnableInClassList("elev--none", none);
        }

        /// <summary>
        /// What the info layer that's on reads under the pointer, under the elevation (task 12b.2), as the mockup shows it:
        /// a swatch of the layer's colour there, then "Slope 47% · Most difficult", "Faces SE · 135°" (or "Flat · under
        /// 10%") or "Snow 2 ft 4 in", the figure in bold. A NaN hides the figures ("– – –"); no info layer hides the
        /// line. The text is rebuilt only when the shown figure changes. Task 4.07 PR A2: Snow conditions reads the cell's
        /// type, then the depth, the quality's word and the age ("Powder 14 in · Good · 2 days old"), the swatch its type's
        /// colour; <paramref name="snowType"/> −1 is no reading. Task 4.09 PR B: over a lake or pond with either snow layer on,
        /// <paramref name="lakeLine"/> ("Lake · 14 in ice · 6 in snow · froze Dec 3") replaces the land's snow; the caller makes a
        /// new string only when the line changes, so the same instance shows without a rebuild.
        /// </summary>
        public void SetInfoReadout(string infoId, float slopePercent, float bearingDegrees, float snowMetres,
                                   int snowType = -1, int qualityPermille = 0, int ageHours = 0, float waterMetres = 0, string lakeLine = null)
        {
            CheckUnits();
            if (lakeLine != null && (infoId == MapLayers.SnowDepth || infoId == MapLayers.SnowConditions))
            {
                if (_shownInfo == LakeReadoutKey && ReferenceEquals(lakeLine, _shownLakeLine)) return;
                _shownInfo = LakeReadoutKey;
                _shownLakeLine = lakeLine;
                _readout.EnableInClassList("hidden", false);
                _readoutSwatch.EnableInClassList("hidden", false);
                _readoutSwatch.style.backgroundColor = LakeSwatch;
                _readoutLead.text = lakeLine;
                _readoutFigure.EnableInClassList("hidden", true);
                _readoutTail.EnableInClassList("hidden", true);
                return;
            }
            var units = _shownUnits;
            long key;
            switch (infoId)
            {
                case MapLayers.SnowConditions:
                    if (float.IsNaN(snowMetres) || snowType < 0 || snowType >= InfoLegend.SnowTypeNames.Length) { key = 5L << 40; break; }
                    // Under half cover the layer draws bare ground, and so does the readout: "Bare · traces of wet granular".
                    if (InfoLegend.SnowReadsBare(snowType, snowMetres)) { key = 7L << 40 | (long)snowType; break; }
                    // units (1 bit), type (4), quality's word (3), age in days (8), the water's key (12), the depth's key (12)
                    key = 6L << 40 | (long)units << 39 | (long)snowType << 35 | (long)InfoLegend.SnowQualityStep(qualityPermille) << 32
                        | (long)Mathf.Min(255, ageHours / 24) << 24 | (long)Mathf.Min(4095, UnitFormat.SnowWaterKey(waterMetres, units)) << 12
                        | (long)Mathf.Min(4095, UnitFormat.SnowDepthKey(snowMetres, units));
                    break;
                case MapLayers.SlopeAngle: key = float.IsNaN(slopePercent) ? 5L << 40 : 1L << 40 | (uint)Mathf.RoundToInt(slopePercent); break;
                case MapLayers.Exposure:
                    key = float.IsNaN(slopePercent) ? 5L << 40 : slopePercent < SlopeBands.FlatPercent ? 2L << 40 : 3L << 40 | (uint)Mathf.RoundToInt(Mathf.Repeat(bearingDegrees, 360)) % 360; break;
                case MapLayers.SnowDepth: key = float.IsNaN(snowMetres) ? 5L << 40 : 4L << 40 | (uint)UnitFormat.SnowDepthKey(snowMetres, units); break;
                default: key = 0; break;
            }
            if (key == _shownInfo) return;
            _shownInfo = key;
            _readout.EnableInClassList("hidden", key == 0);
            if (key == 0) return;
            long kind = key >> 40;
            int value = (int)(key & 0xFFFFFFFF);
            _readoutSwatch.EnableInClassList("hidden", kind == 5);
            string figure = "", tail = "";
            switch (kind)
            {
                case 1:
                    int band = (int)SlopeBands.Of(value);
                    _readoutSwatch.style.backgroundColor = InfoLegend.SlopeAngle[band].Colour;
                    _readoutLead.text = "Slope";
                    figure = InfoFigure(key, kind, value, units, snowMetres);
                    tail = SlopeTails[band];
                    break;
                case 2:
                    _readoutSwatch.style.backgroundColor = InfoLegend.ExposureFlat;
                    _readoutLead.text = "Flat · under 10%";
                    break;
                case 3:
                    _readoutSwatch.style.backgroundColor = InfoLegend.ExposureColours[(int)Mathf.Floor((value + 22.5f) / 45) % 8];
                    _readoutLead.text = "Faces";
                    figure = InfoFigure(key, kind, value, units, snowMetres);
                    break;
                case 4:
                    _readoutSwatch.style.backgroundColor = SnowDepthColour(snowMetres, units);
                    _readoutLead.text = "Snow";
                    figure = InfoFigure(key | (long)units << 48, kind, value, units, snowMetres);
                    break;
                case 6:
                    _readoutSwatch.style.backgroundColor = InfoLegend.SnowTypeColours[snowType];
                    _readoutLead.text = InfoLegend.SnowTypeNames[snowType];
                    if (snowType > 0)
                    {
                        figure = UnitFormat.SnowDepth(snowMetres, units);
                        tail = "· " + UnitFormat.SnowWater(waterMetres, units) + " · " + InfoLegend.SnowQualityWord(qualityPermille) + " · "
                               + InfoLegend.SnowAge(ageHours);
                    }
                    break;
                case 7:
                    _readoutSwatch.style.backgroundColor = InfoLegend.SnowTypeColours[0];
                    _readoutLead.text = InfoLegend.SnowTypeNames[0];
                    tail = TraceTails[value] ??= "· traces of " + InfoLegend.SnowTypeNames[value].ToLowerInvariant();
                    break;
                default:
                    _readoutLead.text = "– – –";
                    break;
            }
            _readoutFigure.text = figure;
            _readoutTail.text = tail;
            _readoutFigure.EnableInClassList("hidden", figure.Length == 0);
            _readoutTail.EnableInClassList("hidden", tail.Length == 0);
        }

        /// <summary>"· traces of powder" and so on, made the first time each shows (the readout allocates nothing after).</summary>
        static readonly string[] TraceTails = new string[InfoLegend.SnowTypeNames.Length];

        /// <summary>The bold figure for a readout key, made the first time it shows.</summary>
        string InfoFigure(long cacheKey, long kind, int value, UnitSystem units, float snowMetres)
        {
            if (_infoText.TryGetValue(cacheKey, out string text)) return text;
            text = kind == 1 ? value + "%" : kind == 3 ? SlopeBands.CompassPoint(value) + " · " + value + "°" : UnitFormat.SnowDepth(snowMetres, units);
            _infoText[cacheKey] = text;
            return text;
        }

        static readonly double[][] DepthStops = { UnitFormat.SnowDepthStops(UnitSystem.Metric), UnitFormat.SnowDepthStops(UnitSystem.Imperial) };

        /// <summary>The snow-depth legend's colour for a depth: the stop at or below it.</summary>
        static Color SnowDepthColour(float metres, UnitSystem units)
        {
            var stops = DepthStops[(int)units];
            int k = 0;
            while (k + 1 < stops.Length && metres >= stops[k + 1]) k++;
            return InfoLegend.SnowDepthColours[k];
        }

        static readonly string[] SlopeTails = MakeSlopeTails();

        static string[] MakeSlopeTails()
        {
            var tails = new string[SlopeBands.Names.Length];
            for (int i = 0; i < tails.Length; i++) tails[i] = "· " + SlopeBands.Names[i];
            return tails;
        }
    }
}
