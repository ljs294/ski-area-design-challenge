using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MountainPlanner.Persistence;
using MountainPlanner.Presentation;
using MountainPlanner.UI;
using MountainPlanner.UI.Flow;
using UnityEngine;
using UnityEngine.UIElements;

namespace MountainPlanner.App.Flow
{
    /// <summary>
    /// -uicapture &lt;folder&gt; (task P2-01): every UI Toolkit screen at 1920×1080, 2560×1080, 3440×1440 and 5120×1440,
    /// in both themes at 100%, and at 50% and 150% at 1920×1080. Each picture is drawn off screen at its full size
    /// (the scene and each panel into their own render textures, composited in linear light as the GPU blends
    /// them), so a 32:9 picture comes out of any monitor. Alongside the pictures, report.txt lists every visible
    /// text or control that falls off its screen or is cut short, and every full-screen column or modal that isn't
    /// centred: an empty report is the "nothing clipped, stretched or off-centre" check.
    /// Options: -uionly name,name (a subset of the screens), -uisizes 1920x1080,... and -uicompare (also
    /// captures the real window once and reports how far the off-screen composite differs from it).
    /// It needs a library with a mountain in it (the title's demo); it downloads nothing.
    /// </summary>
    public sealed partial class AppFlow
    {
        /// <summary>A made-up library row for the review captures: nothing on disk is read or changed.</summary>
        static LibraryEntry CaptureEntry(string name, string id, double lat, double lon, double km, int terrain, int flora, bool needs)
        {
            var e = new LibraryEntry
            {
                PackageId = id, Name = name, OriginalName = name, Folder = "capture-" + id, Latitude = lat, Longitude = lon, SizeKm = km,
                TerrainScore = terrain, FloraScore = flora, NeedsWaterAndRoads = needs,
            };
            ResortLibrary.SetDisk(e, new DiskUse { Package = (long)(km * km * 24e6), Cache = (long)(km * km * 14e6) });
            return e;
        }

        static readonly Vector2Int[] DefaultSizes = { new(1920, 1080), new(2560, 1080), new(3440, 1440), new(5120, 1440) };

        string[] _uiOnly;
        Vector2Int[] _uiSizes = DefaultSizes;
        int _uiBase = 100;
        readonly StringBuilder _uiReport = new StringBuilder();
        int _uiShots, _uiProblems;

        void StartUiCaptureIfAsked(string[] args)
        {
            int i = Array.IndexOf(args, "-uicapture");
            if (i < 0 || i + 1 >= args.Length) return;
            int only = Array.IndexOf(args, "-uionly");
            if (only >= 0 && only + 1 < args.Length) _uiOnly = args[only + 1].Split(',');
            int sizes = Array.IndexOf(args, "-uisizes");
            if (sizes >= 0 && sizes + 1 < args.Length)
                _uiSizes = args[sizes + 1].Split(',').Select(s => s.Split('x')).Select(p => new Vector2Int(int.Parse(p[0]), int.Parse(p[1]))).ToArray();
            int scale = Array.IndexOf(args, "-uibase");   // -uibase 85: the main pictures at that UI scale instead of 100%
            if (scale >= 0 && scale + 1 < args.Length && int.TryParse(args[scale + 1], out int percent)) _uiBase = percent;
            StartCoroutine(UiCapture(Path.GetFullPath(args[i + 1]), Array.IndexOf(args, "-uicompare") >= 0));
        }

        bool Wanted(string screen) => _uiOnly == null || Array.IndexOf(_uiOnly, screen) >= 0;

        IEnumerator UiCapture(string folder, bool compare)
        {
            Directory.CreateDirectory(folder);
            var choice = UiPreferences.Choice;
            int scale = UiPreferences.ScalePercent;
            string demo = TitleBackground();
            _driftHeld = true;   // the title's drift holds at its first view, so every picture frames the same (task P2-03)
            _driftSeconds = 0;
            yield return WaitForMountain(300);
            yield return Wait(4);   // ground cover and trees paint in

            if (compare) yield return CompareWithWindow(folder);

            if (Wanted("s0-cover"))   // the loading box over the title picture, part way into an open (task P2-03.1)
            {
                _coverStaged = true;
                Screens.ShowCover(CoverText(demo));
                var stage = new LoadProgress(0);
                stage.Begin(LoadStage.Package, 0, 0); stage.End(LoadStage.Package, 0.2);
                stage.Skip(LoadStage.Preparing);
                stage.Begin(LoadStage.Terrain, 121, 0.2); stage.Advance(LoadStage.Terrain, 78);
                _loading.Reset();
                _loading.Refresh(stage, 3.4);
                Screens.RenderLoading(_loading);
                yield return Wait(FlowScreens.CoverFadeSeconds + 0.3f);   // the box fades back in from the first lift
                yield return EachLook(folder, "s0-cover");
                Screens.HideCover();
                _coverStaged = false;
                yield return Wait(FlowScreens.CoverFadeSeconds + 0.3f);
            }
            if (Wanted("s1-title")) yield return EachLook(folder, "s1-title");

            if (Wanted("s2-load-area") || Wanted("s2-load-saves") || Wanted("s2-manage-areas") || Wanted("s11-confirm") || Wanted("s2-rename") || Wanted("s2-free-space"))
            {
                _mode = LibraryMode.Load;
                Controller.MyResorts();
                yield return Wait(1.5f);   // the sizes are measured on a worker thread
                if (Wanted("s2-load-area")) yield return EachLook(folder, "s2-load-area");
                if (Wanted("s2-load-saves") && Screens.ShowSaves(Screens.SelectedRow))   // the first area's saves listed (task P3-04)
                {
                    yield return Wait(0.3f);
                    yield return EachLook(folder, "s2-load-saves");
                }
                Controller.Escape();
                _mode = LibraryMode.Manage;
                Controller.MyResorts();
                yield return Wait(1.5f);
                if (Wanted("s2-manage-areas")) yield return EachLook(folder, "s2-manage-areas");
                var row = Screens.SelectedRow;
                if (Wanted("s11-confirm") && row?.Entry != null)
                {
                    Screens.ConfirmDelete(row);   // only asks; the capture never confirms
                    yield return Wait(0.3f);
                    yield return EachLook(folder, "s11-confirm");
                    Screens.CloseConfirm();
                }
                if (Wanted("s2-rename") && row != null && row.CanRename)
                {
                    Screens.OpenRename(row);   // task P2-04; closed without renaming
                    yield return Wait(0.3f);
                    yield return EachLook(folder, "s2-rename");
                    Screens.ClosePrompt();
                }
                if (Wanted("s2-free-space") && _library != null && _library.FreeableBytes > 0)
                {
                    Screens.ConfirmFreeSpace();   // only asks
                    yield return Wait(0.3f);
                    yield return EachLook(folder, "s2-free-space");
                    Screens.CloseConfirm();
                }
                Controller.Escape();
            }
            // Task P3-16, BB6: Manage Areas with an area downloaded without water and roads, then getting them.
            if (Wanted("s2-water-roads") || Wanted("s2-water-roads-busy"))
            {
                _mode = LibraryMode.Manage;
                Controller.MyResorts();
                yield return Wait(1.5f);   // after the sizes are measured, so nothing redraws the list over these
                var entries = new System.Collections.Generic.List<LibraryEntry>
                {
                    CaptureEntry("Crystal Mountain", "c", 46.935, -121.475, 5, 92, 78, true),
                    CaptureEntry("Jackson Hole", "j", 43.593, -110.848, 2, 100, 83, false),
                    CaptureEntry("Sugarloaf", "s", 45.031, -70.313, 5, 88, 81, false),
                };
                var vm = LibraryViewModel.Build(entries, new System.Collections.Generic.List<PendingDownload>(), new RecentResorts(), LibrarySort.Name, DateTime.UtcNow);
                if (Wanted("s2-water-roads"))
                {
                    Screens.RenderLibrary(vm, LibraryMode.Manage);
                    yield return Wait(0.3f);
                    yield return EachLook(folder, "s2-water-roads");
                }
                if (Wanted("s2-water-roads-busy"))
                {
                    var row = vm.Rows.Find(r => r.NeedsWaterAndRoads);
                    row.Busy = true;
                    row.WaterAndRoadsText = "Getting water and roads · 40%";
                    Screens.RenderLibrary(vm, LibraryMode.Manage);
                    yield return Wait(0.3f);
                    yield return EachLook(folder, "s2-water-roads-busy");
                }
                Controller.Escape();
            }
            // Task 4.05, PR A2: Manage Areas with areas downloaded before the weather, then getting it.
            if (Wanted("s2-weather") || Wanted("s2-weather-busy"))
            {
                _mode = LibraryMode.Manage;
                Controller.MyResorts();
                yield return Wait(1.5f);
                var entries = new System.Collections.Generic.List<LibraryEntry>
                {
                    CaptureEntry("Crystal Mountain", "c", 46.935, -121.475, 5, 92, 78, true),
                    CaptureEntry("Jackson Hole", "j", 43.593, -110.848, 2, 100, 83, false),
                    CaptureEntry("Sugarloaf", "s", 45.031, -70.313, 5, 88, 81, false),
                };
                entries[0].NeedsWeather = true;   // both missing: one line, both buttons
                entries[1].NeedsWeather = true;
                var vm = LibraryViewModel.Build(entries, new System.Collections.Generic.List<PendingDownload>(), new RecentResorts(), LibrarySort.Name, DateTime.UtcNow);
                if (Wanted("s2-weather"))
                {
                    Screens.RenderLibrary(vm, LibraryMode.Manage);
                    yield return Wait(0.3f);
                    yield return EachLook(folder, "s2-weather");
                }
                if (Wanted("s2-weather-busy"))
                {
                    var row = vm.Rows.Find(r => r.NeedsWeather && !r.NeedsWaterAndRoads);
                    row.Busy = true;
                    row.WaterAndRoadsText = "Getting weather · 40%";
                    Screens.RenderLibrary(vm, LibraryMode.Manage);
                    yield return Wait(0.3f);
                    yield return EachLook(folder, "s2-weather-busy");
                }
                Controller.Escape();
            }

            // S8: every page (task P2-05); the first keeps its old name. Nothing chosen here is remembered.
            string[] pages = { "s8-settings", "s8-settings-units", "s8-settings-gameplay", "s8-settings-graphics", "s8-settings-weather", "s8-settings-display", "s8-settings-controls", "s8-settings-data" };
            for (int page = 0; page < pages.Length; page++)
            {
                if (!Wanted(pages[page])) continue;
                Screens.Settings.Remember = false;
                Screens.ShowSettings();
                Screens.Settings.ShowPage(page);
                yield return Wait(page == SettingsWindow.DataPage ? 1.5f : 0.3f);   // the Data page measures the library first
                yield return EachLook(folder, pages[page]);
                Screens.CloseOverlay();
                Screens.Settings.Remember = true;
            }
            if (Wanted("s9-credits") || Wanted("s9-credits-licences"))
            {
                Screens.ShowCredits(Credits());
                yield return Wait(0.3f);
                if (Wanted("s9-credits")) yield return EachLook(folder, "s9-credits");
                Screens.ShowCreditsPage(true);   // task P2-07: the licence texts
                yield return Wait(0.3f);
                if (Wanted("s9-credits-licences")) yield return EachLook(folder, "s9-credits-licences");
                Screens.CloseOverlay();
            }

            if (Wanted("s4-download") || Wanted("s4-pill"))
            {
                // A made-up download, drawn by the real card: nothing is fetched.
                var stages = new[] { "Terrain", "Terrain surroundings", "Imagery", "Ground cover", "Roads", "Building" };
                var vm = new DownloadViewModel();
                vm.Start("Crystal Mountain", 2);
                vm.Apply(new DownloadStatus
                {
                    Name = "Crystal Mountain", SizeKm = 2, Stages = stages, StageIndex = 3, StageCount = stages.Length, Stage = stages[2],
                    Overall = 0.41, Bytes = 182_400_000, BytesPerSecond = 6_100_000, SecondsRemaining = 80,
                    Detail = "Imagery: downloading tile 3 of 6 · 35%",
                });
                Screens.RenderDownload(vm);
                Screens.ShowDownloadCard(true, true, false);
                yield return Wait(0.3f);
                if (Wanted("s4-download")) yield return EachLook(folder, "s4-download");
                Screens.ShowDownloadCard(false, true, false);
                yield return Wait(0.3f);
                if (Wanted("s4-pill")) yield return EachLook(folder, "s4-pill");
                Screens.ShowDownloadCard(false, false, false);
            }
            yield return CaptureDownloadStates(folder);   // task P2-06: S4's other states, S11's dialogs (AppFlow.UiCapture.Downloads.cs)
            yield return CaptureReportStates(folder);   // task P3-14: Send feedback, the notices (AppFlow.UiCapture.Report.cs)

            if (Wanted("s5-quality") && demo != null)
            {
                Controller.DownloadFinished(demo);   // the card as it shows after a download, for the demo package
                yield return Wait(0.5f);
                yield return EachLook(folder, "s5-quality");
                Controller.QualityBackToLibrary();
                Controller.Escape();
            }

            if (Wanted("s3-picker") && Picker != null)
            {
                Controller.NewResort();
                yield return Wait(0.5f);
                Picker.PlaceAt(new MountainPlanner.Domain.Geo.GeoPoint(43.59, -110.83));
                yield return Wait(6);   // map tiles, coverage and the estimate (offline, the map says so)
                yield return EachLook(folder, "s3-picker");
                Controller.PickerCancelled();
            }

            if ((HudStates.Any(h => Wanted("s6-" + h.Name)) || PhotoStates.Any(p => Wanted("s10-" + p.Name)) || Wanted("s7-menu") || Wanted("s8-settings-game")
                 || Wanted("s6-tool-lift-menu") || Wanted("s6-tool-lift-byhand") || Wanted("s6-analysis-trail-card") || Wanted("s6-analysis-lift-card")) && demo != null)
            {
                Controller.Open(demo);
                yield return Wait(1);
                yield return WaitForMountain(600);
                yield return Wait(4);
                // A drawn test resort (-drawnresort) reaches the simulation some seconds later: its lists wait for it.
                if (_viewer != null)
                {
                    float give = Time.unscaledTime + 180;
                    while (_viewer.CaptureTrailsPending && Time.unscaledTime < give) yield return null;
                    if (_viewer.CaptureTrailsPending) Debug.LogWarning("[UiCapture] the drawn resort's trails never reached the simulation");
                    else yield return Wait(2);
                }
                var hud = _viewer != null ? _viewer.Hud : null;
                var units = MountainPlanner.Presentation.DisplayUnits.Current;
                MountainPlanner.Presentation.DisplayUnits.Set(MountainPlanner.Domain.Measure.UnitSystem.Imperial, remember: false);   // as the mockup
                // The HUD's states (task P2-02), each as the mockup's #demo=p2,<flags> shows it (tools/ui-parity/states.mjs),
                // with the pointer on the mountain, as the mockup's is (on the face with an info layer on).
                if (hud != null)
                    foreach (var state in HudStates)
                    {
                        if (!Wanted("s6-" + state.Name)) continue;
                        _viewer.SetPointerForCapture(state.Info ? new Vector2(742 / 1280f, 1 - 440 / 720f) : new Vector2(640 / 1280f, 1 - 500 / 720f));
                        state.Set(hud, _viewer, true);
                        yield return Wait(0.5f);
                        yield return EachLook(folder, "s6-" + state.Name);
                        state.Set(hud, _viewer, false);
                        yield return Wait(0.3f);
                    }
                // Task 09: the lift type menu open, and towers by hand (the edited ground starts over a few frames).
                if (hud != null && Wanted("s6-tool-lift-menu"))
                {
                    hud.SetToolboxTab("lifts"); hud.SetToolbox(true);
                    if (!_viewer.LiftMenuForCapture()) Debug.LogWarning("[UiCapture] tool-lift-menu: New lift didn't open");
                    yield return Wait(0.5f);
                    yield return EachLook(folder, "s6-tool-lift-menu");
                    _viewer.Tools?.Close(); hud.SetToolbox(false);
                    yield return Wait(0.3f);
                }
                // 4.21 findings F3–F5: the trail card (its kind under the name; Posted, no Grading or game rating) and a lift's
                // (its type under the name, Towers wrapping under itself). The lists fill once the ground lands, so the cards
                // open after a wait; the lift's towers place over a few frames, so Break ground is tried until it takes.
                if (hud != null && Wanted("s6-analysis-trail-card"))
                {
                    if (_viewer.TrailBuiltForCapture())
                    {
                        yield return Wait(2);
                        hud.SetAnalysisTab("trails"); hud.SetAnalysis(true);
                        if (!hud.OpenLastTrailCardForCapture()) Debug.LogWarning("[UiCapture] analysis-trail-card: the list is empty");
                        yield return Wait(0.5f);
                        yield return EachLook(folder, "s6-analysis-trail-card");
                        hud.CloseTrailCardForCapture(); hud.SetAnalysis(false);
                    }
                    else Debug.LogWarning("[UiCapture] analysis-trail-card: no trail");
                    _viewer.UndoCaptureTrails();
                    yield return Wait(1);
                }
                if (hud != null && Wanted("s6-analysis-lift-card"))
                {
                    hud.SetToolboxTab("lifts"); hud.SetToolbox(true);
                    bool built = false;
                    if (!_viewer.LiftReviewForCapture()) Debug.Log("[UiCapture] analysis-lift-card: the review isn't ready yet; trying Break ground until it takes");
                    for (float t = 0; t < 30 && !(built = _viewer.LiftConfirmForCapture()); t += 0.25f) yield return Wait(0.25f);
                    _viewer.Tools?.Close(); hud.SetToolbox(false);
                    if (built)
                    {
                        yield return Wait(4);
                        hud.SetAnalysisTab("lifts"); hud.SetAnalysis(true);
                        if (!hud.OpenLastLiftCardForCapture()) Debug.LogWarning("[UiCapture] analysis-lift-card: the list is empty");
                        yield return Wait(0.5f);
                        yield return EachLook(folder, "s6-analysis-lift-card");
                        hud.CloseLiftCardForCapture(); hud.SetAnalysis(false);
                    }
                    else Debug.LogWarning("[UiCapture] analysis-lift-card: no lift");
                    _viewer.UndoCaptureTrails();
                    yield return Wait(1);
                }
                if (hud != null && Wanted("s6-tool-lift-byhand"))
                {
                    hud.SetToolboxTab("lifts"); hud.SetToolbox(true);
                    if (!_viewer.LiftByHandBeginForCapture()) Debug.LogWarning("[UiCapture] tool-lift-byhand: the line didn't fix");
                    for (float t = 0; t < 60 && !_viewer.LiftByHandPlaceForCapture(3); t += Time.unscaledDeltaTime) yield return null;
                    yield return Wait(1.5f);
                    yield return EachLook(folder, "s6-tool-lift-byhand");
                    _viewer.ClearGroundForCapture(); _viewer.Tools?.Close(); hud.SetToolbox(false);
                    yield return Wait(0.3f);
                }
                _viewer?.SetPointerForCapture(null);
                MountainPlanner.Presentation.DisplayUnits.Set(units, remember: false);
                if (hud != null && Wanted("s7-menu"))
                {
                    hud.ToggleMenu();
                    yield return Wait(0.3f);
                    yield return EachLook(folder, "s7-menu");
                    hud.ToggleMenu();
                }
                if (Wanted("s8-settings-game"))
                {
                    Screens.ShowSettings();
                    yield return Wait(0.3f);
                    yield return EachLook(folder, "s8-settings-game");
                    Screens.CloseOverlay();
                }
                // S10 photo mode (task P2-07), as the mockup's #demo=p2,photo flags show it.
                if (_viewer != null)
                    foreach (var state in PhotoStates)
                    {
                        if (!Wanted("s10-" + state.Name)) continue;
                        _viewer.SetPhoto(true);
                        state.Set(_viewer);
                        yield return Wait(1.5f);   // the focus eases onto the ground
                        yield return EachLook(folder, "s10-" + state.Name);
                        _viewer.SetPhoto(false);
                        yield return Wait(0.3f);
                    }
            }

            UiPreferences.SetChoice(choice, remember: false);
            UiPreferences.SetScale(scale, remember: false);
            _uiReport.Insert(0, $"UI capture: {_uiShots} pictures, {_uiProblems} layout problems.\n");
            File.WriteAllText(Path.Combine(folder, "report.txt"), _uiReport.ToString());
            Debug.Log($"[AppFlow] UI capture finished: {_uiShots} pictures, {_uiProblems} layout problems, {folder}");
            _quitConfirmed = true;   // a capture never asks to save (a drawn test resort leaves the design changed)
            Quit();
        }

        /// <summary>
        /// The HUD states the capture walks (task P2-02): the names of tools/ui-parity/states.mjs, each set up as the mockup's
        /// flags set it (on: true) and put back (on: false). Info marks the states whose pointer reads an info layer.
        /// </summary>
        static readonly (string Name, bool Info, Action<MountainHud, MountainViewer, bool> Set)[] HudStates =
        {
            ("hud", false, (h, v, on) => { }),
            ("float", false, (h, v, on) => MountainPlanner.UI.Hud.HudPreferences.SetDocked(!on, remember: false)),
            ("menu", false, (h, v, on) => { if (h.MenuOpen != on) h.ToggleMenu(); }),
            ("layers", false, (h, v, on) => { if (h.LayersOpen != on) h.ToggleLayers(); }),
            ("slope", true, (h, v, on) => v.SetLayerForCapture(MapLayers.SlopeAngle, on)),
            ("exposure", true, (h, v, on) => v.SetLayerForCapture(MapLayers.Exposure, on)),
            ("depth", true, (h, v, on) => v.SetLayerForCapture(MapLayers.SnowDepth, on)),
            ("contours", false, (h, v, on) => v.SetLayerForCapture(MapLayers.Contours, on)),
            ("slope-contours", true, (h, v, on) =>
            {
                v.SetLayerForCapture(MapLayers.SlopeAngle, on);
                v.SetLayerForCapture(MapLayers.Contours, on);
                if (h.LayersOpen != on) h.ToggleLayers();
            }),
            ("tray-lifts", false, (h, v, on) => { h.SetToolboxTab("lifts"); h.SetToolbox(on); }),
            ("tray-trails", false, (h, v, on) => { h.SetToolboxTab(on ? "trails" : "lifts"); h.SetToolbox(on); }),
            ("tray-snow", false, (h, v, on) => { h.SetToolboxTab(on ? "snow" : "lifts"); h.SetToolbox(on); }),
            ("tray-infra", false, (h, v, on) => { h.SetToolboxTab(on ? "infra" : "lifts"); h.SetToolbox(on); }),
            // Task P3-06: a tool armed, its window at step 1 (the mockup's demo=liftorigin and trailpaint).
            ("tool-lift", false, (h, v, on) => { if (!on) v.Tools?.Close(); h.SetToolboxTab("lifts"); h.SetToolbox(on); if (on) v.Tools?.Choose("new-lift"); }),
            ("tool-trail", false, (h, v, on) => { if (!on) v.Tools?.Close(); h.SetToolboxTab(on ? "trails" : "lifts"); h.SetToolbox(on); if (on) v.Tools?.Choose("new-trail"); }),
            // ...and at its review (the mockup's liftreview and trailreview), placed by the capture.
            ("tool-lift-review", false, (h, v, on) =>
            {
                if (!on) v.Tools?.Close();   // no "discarded" note in the next shot
                h.SetToolboxTab("lifts"); h.SetToolbox(on);
                if (on && !v.LiftReviewForCapture()) Debug.LogWarning("[UiCapture] tool-lift-review: no spot where a lift could sit");
            }),
            // Task 09 (LT19–LT22): the terminal being placed as its own model, turned and raised; then the top's while aiming.
            ("tool-lift-ghost", false, (h, v, on) =>
            {
                if (!on) { v.ClearGroundForCapture(); v.Tools?.Close(); }
                h.SetToolboxTab("lifts"); h.SetToolbox(on);
                if (on && !v.LiftGhostForCapture(false)) Debug.LogWarning("[UiCapture] tool-lift-ghost: no spot in the core");
            }),
            ("tool-lift-ghost-top", false, (h, v, on) =>
            {
                if (!on) { v.ClearGroundForCapture(); v.Tools?.Close(); }
                h.SetToolboxTab("lifts"); h.SetToolbox(on);
                if (on && !v.LiftGhostForCapture(true)) Debug.LogWarning("[UiCapture] tool-lift-ghost-top: the bottom didn't place");
            }),
            ("tool-trail-review", false, (h, v, on) =>
            {
                if (!on) v.Tools?.Close();
                h.SetToolboxTab(on ? "trails" : "lifts"); h.SetToolbox(on);
                if (on && !v.TrailReviewForCapture()) Debug.LogWarning("[UiCapture] tool-trail-review: the trail didn't reach its review");
            }),
            // Task P3-08: Edit and Remove trail on a built trail (TF-07), and Analysis › Trails with it (the mockup's
            // trailfix, trailgone and atrails).
            ("tool-trail-edit", false, (h, v, on) =>
            {
                if (!on) { v.UndoCaptureTrails(); h.SetToolbox(false); return; }
                if (!v.TrailPickForCapture(MountainPlanner.UI.Tools.EditTrailTool.ToolId)) Debug.LogWarning("[UiCapture] tool-trail-edit: no trail to edit");
            }),
            ("tool-trail-remove", false, (h, v, on) =>
            {
                if (!on) { v.UndoCaptureTrails(); h.SetToolbox(false); return; }
                if (!v.TrailPickForCapture(MountainPlanner.UI.Tools.RemoveTrailTool.ToolId)) Debug.LogWarning("[UiCapture] tool-trail-remove: no trail to remove");
            }),
            ("analysis-trails", false, (h, v, on) =>
            {
                if (on && !v.TrailBuiltForCapture()) Debug.LogWarning("[UiCapture] analysis-trails: no trail");
                if (!on) v.UndoCaptureTrails();
                h.SetAnalysisTab(on ? "trails" : "overview");
                h.SetAnalysis(on);
            }),
            // F2: a list long enough to scroll, so the scroll bar shows (rows made up for the picture, as the dl states are).
            ("analysis-trails-many", false, (h, v, on) =>
            {
                var rows = new List<MountainPlanner.UI.TrailRow>();
                if (on)
                    for (int i = 0; i < 24; i++)
                        rows.Add(new MountainPlanner.UI.TrailRow
                        {
                            Id = (ulong)(9000 + i), Name = "Run " + (i + 1), Posted = (MountainPlanner.Domain.Measure.SlopeBands.Band)(i % 4),
                            LengthMetres = 400 + 61 * i, VerticalMetres = 120 + 17 * i, Built = i % 3 != 0, Popularity = i % 3 != 0 ? (int?)((i * 37) % 101) : null,
                            Status = MountainPlanner.UI.OperatingStatusWords.Placeholder(i % 3 != 0), MeanPercent = double.NaN,
                        });
                h.SetTrails(rows);
                h.SetAnalysisTab(on ? "trails" : "overview");
                h.SetAnalysis(on);
            }),
            // 4.21: a column's title opens its menu (Popularity's here); Clear filters greyed until something is sorted or filtered.
            ("analysis-lifts-filter", false, (h, v, on) =>
            {
                string[] ids = { "detach-six:sessellift", "sessellift-fgq4", "monta-tbar", "glidepath-carpet", "fixed-double:monta" };
                var rows = new List<MountainPlanner.UI.LiftRow>();
                if (on)
                    for (int i = 0; i < 14; i++)
                        rows.Add(new MountainPlanner.UI.LiftRow
                        {
                            Id = (ulong)(9100 + i), Name = "Chair " + (i + 1), Model = MountainPlanner.UI.Tools.LiftTypeMenu.ModelName(ids[i % 5]),
                            Kind = MountainPlanner.UI.Tools.LiftTypeMenu.TypeName(ids[i % 5]), LengthMetres = 300 + 90 * i, VerticalMetres = 80 + 30 * i,
                            Capacity = 1800 + 100 * (i % 6), Built = i % 4 != 0, Status = MountainPlanner.UI.OperatingStatusWords.Placeholder(i % 4 != 0),
                            Popularity = i % 4 != 0 ? (int?)((i * 29) % 101) : null, LowestChairsMetres = double.NaN, RiseMetres = double.NaN,
                        });
                h.SetLifts(rows);
                h.SetAnalysisTab(on ? "lifts" : "overview");
                h.SetAnalysis(on);
                h.OpenLiftsMenuForCapture(on ? 6 : -1);
            }),
            ("analysis-lifts-many", false, (h, v, on) =>
            {
                string[] ids = { "detach-six:sessellift", "sessellift-fgq4", "monta-tbar", "glidepath-carpet", "fixed-double:monta" };
                var rows = new List<MountainPlanner.UI.LiftRow>();
                if (on)
                    for (int i = 0; i < 14; i++)
                        rows.Add(new MountainPlanner.UI.LiftRow
                        {
                            Id = (ulong)(9100 + i), Name = "Chair " + (i + 1), Model = MountainPlanner.UI.Tools.LiftTypeMenu.ModelName(ids[i % 5]),
                            Kind = MountainPlanner.UI.Tools.LiftTypeMenu.TypeName(ids[i % 5]), LengthMetres = 300 + 90 * i, VerticalMetres = 80 + 30 * i,
                            Capacity = 1800 + 100 * (i % 6), Built = i % 4 != 0, Status = MountainPlanner.UI.OperatingStatusWords.Placeholder(i % 4 != 0),
                            Popularity = i % 4 != 0 ? (int?)((i * 29) % 101) : null, LowestChairsMetres = double.NaN, RiseMetres = double.NaN,
                        });
                h.SetLifts(rows);
                h.SetAnalysisTab(on ? "lifts" : "overview");
                h.SetAnalysis(on);
            }),
            ("analysis", false, (h, v, on) => { h.SetAnalysisTab("overview"); h.SetAnalysis(on); }),
            ("analysis-lifts", false, (h, v, on) => { h.SetAnalysisTab(on ? "lifts" : "overview"); h.SetAnalysis(on); }),
            ("analysis-weather", false, (h, v, on) => { h.SetAnalysisTab(on ? "weather" : "overview"); h.SetAnalysis(on); }),
            ("analysis-finances", false, (h, v, on) => { h.SetAnalysisTab(on ? "finances" : "overview"); h.SetAnalysis(on); }),
            // Task 4.25 PR B: Analysis › Grooming over a fixed night (three groomers, or none), as the mockup's agrooming,
            // groomfleet, groombuy and groomnone.
            ("analysis-grooming", false, (h, v, on) => GroomState(h, v, on, 3, false)),
            // Task 4.37, R7: the next 24 hours of the crews (the mockup's grooming tab, its second version).
            ("grooming-24h", false, (h, v, on) => GroomState(h, v, on, 3, false)),
            ("grooming-equipment", false, (h, v, on) =>
            {
                GroomState(h, v, on, 3, true);
                if (on) h.OpenGroomerCardFor(1); else h.CloseGroomCardIfOpen();
            }),
            ("grooming-buy", false, (h, v, on) =>
            {
                GroomState(h, v, on, 3, true);
                if (on) h.OpenGroomerBuyCardFor(MountainPlanner.Domain.Design.GroomerModel.S800W); else h.CloseGroomCardIfOpen();
            }),
            ("grooming-none", false, (h, v, on) => GroomState(h, v, on, 0, false)),
            // Task 4.37: the push levels (the mockup's groom24levels, groom24thin, groom24stuck): a trail's level menu, a
            // thin trail's (High needs more snow), and trails in Push that nobody can work, under Needs you.
            ("grooming-push-levels", false, (h, v, on) => { GroomState(h, v, on, 3, false); if (on) h.OpenPushMenuForCapture(false); }),
            ("grooming-push-thin", false, (h, v, on) => { GroomState(h, v, on, 3, false); if (on) h.OpenPushMenuForCapture(true); }),
            ("grooming-push-card", false, (h, v, on) => { GroomState(h, v, on, 3, false); if (on) h.OpenGroomTrailCardForCapture(false); else h.CloseTrailCardForCapture(); }),
            ("grooming-in-push-card", false, (h, v, on) => { GroomState(h, v, on, 3, false); if (on) h.OpenGroomTrailCardForCapture(true); else h.CloseTrailCardForCapture(); }),
            ("grooming-push-stuck", false, (h, v, on) =>
            {
                v.SetGroomingForCapture(on ? 3 : (int?)null, on);
                h.SetAnalysisTab(on ? "grooming" : "overview");
                h.SetAnalysis(on);
                if (on) h.ShowGroomingForCapture(false, false, MountainPlanner.UI.Hud.GroomFilter.Needs);
            }),
            // Task 4.16 commit 4: Analysis › Snowmaking over the mockup's fixture (its SNT_* numbers), as the mockup's sntab,
            // sntabsupply, sntabissues and sntabbare.
            ("analysis-snowmaking", false, (h, v, on) => SnowTabState(h, v, on, 0, false)),
            ("snowmaking-water", false, (h, v, on) => SnowTabState(h, v, on, 1, false)),
            ("snowmaking-problems", false, (h, v, on) => SnowTabState(h, v, on, 2, false)),
            ("snowmaking-none", false, (h, v, on) => SnowTabState(h, v, on, 0, true)),
            ("rstats", false, (h, v, on) => h.SetStats(on)),
            // Task P2-06: a background download in the bar, as the mockup's demo=dl, dlwait and dlfail.
            ("dl", false, (h, v, on) => h.SetDownload(on ? "Downloading · 41%" : null, "Crystal Mountain", 0.41f, "")),
            ("dlwait", false, (h, v, on) => h.SetDownload(on ? "Waiting for connection · 41%" : null, "Crystal Mountain", 0.41f, "pill--waiting")),
            ("dlfail", false, (h, v, on) => h.SetDownload(on ? "Download stopped · 41%" : null, "Crystal Mountain", 0.41f, "pill--failed")),
            // Task P3-16, BB5: held up for two minutes by one server.
            ("dlheld", false, (h, v, on) => h.SetDownload(on ? "Held up · USGS elevation · 41%" : null, "Crystal Mountain", 0.41f, "pill--held")),
        };

        static void SnowTabState(MountainHud h, MountainViewer v, bool on, int page, bool empty)
        {
            v.SetSnowTabForCapture(on ? MountainPlanner.UI.Hud.SnowTabModel.Fixture(empty) : null);
            h.SetAnalysisTab(on ? "snow" : "overview");
            h.SetAnalysis(on);
            h.SnowmakingPage = on ? page : 0;
        }

        static void GroomState(MountainHud h, MountainViewer v, bool on, int groomers, bool equipment)
        {
            v.SetGroomingForCapture(on ? groomers : (int?)null);
            h.SetAnalysisTab(on ? "grooming" : "overview");
            h.SetAnalysis(on);
            if (on) h.ShowGroomingForCapture(equipment, false, MountainPlanner.UI.Hud.GroomFilter.Tonight);
        }

        /// <summary>Photo mode's states (task P2-07): the mockup's #demo=p2,photo flags.</summary>
        static readonly (string Name, Action<MountainViewer> Set)[] PhotoStates =
        {
            ("photo", v => v.SetPhotoForCapture(PhotoFocusMode.Off, null, 0, 1)),
            ("photo-natural", v => v.SetPhotoForCapture(PhotoFocusMode.Natural, null, 0, 1)),
            ("photo-mini", v => v.SetPhotoForCapture(PhotoFocusMode.Miniature, null, 0, 1)),
            ("photo-mini-golden", v => v.SetPhotoForCapture(PhotoFocusMode.Miniature, 16 * 3600 + 15 * 60, 0, 1)),
            ("photo-postcard-2x", v => v.SetPhotoForCapture(PhotoFocusMode.Natural, null, 3, 2)),
        };

        /// <summary>One screen in both themes at every size (100%), then at 50% and 150% at 1920×1080.</summary>
        IEnumerator EachLook(string folder, string screen)
        {
            foreach (var theme in new[] { UiThemeChoice.Dark, UiThemeChoice.Light })
            {
                UiPreferences.SetChoice(theme, remember: false);
                UiPreferences.SetScale(_uiBase, remember: false);
                string t = theme.ToString().ToLowerInvariant();
                foreach (var size in _uiSizes) yield return OffscreenShot(folder, $"{screen}_{t}_{size.x}x{size.y}", size.x, size.y);
                foreach (int scale in new[] { 50, 150 })
                {
                    UiPreferences.SetScale(scale, remember: false);
                    yield return OffscreenShot(folder, $"{screen}_{t}_1920x1080_{scale}", 1920, 1080);
                }
                UiPreferences.SetScale(100, remember: false);
            }
        }

        /// <summary>The scene and every panel drawn at w×h off screen, composited, saved, and checked for layout problems.</summary>
        IEnumerator OffscreenShot(string folder, string name, int w, int h, Action<Color32[]> sink = null)
        {
            var cam = UnityEngine.Camera.main;
            var panels = UiPanels.All.Where(p => p != null).OrderBy(p => p.sortingOrder).ToList();
            var scene = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var layers = panels.Select(_ => new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)).ToList();
            if (cam != null) cam.targetTexture = scene;
            for (int i = 0; i < panels.Count; i++)
            {
                panels[i].targetTexture = layers[i];
                panels[i].clearColor = true;
                panels[i].colorClearValue = Color.clear;
            }
            for (int f = 0; f < 4; f++) yield return null;   // layout at the new size (the 16:9 columns refit on the next frame)
            yield return new WaitForEndOfFrame();

            var pixels = Read(scene, w, h);
            foreach (var layer in layers) Over(Read(layer, w, h), pixels);
            CheckLayout(name);
            if (name.EndsWith("_1920x1080", StringComparison.Ordinal)) WriteLayout(folder, name);

            if (cam != null) cam.targetTexture = null;
            foreach (var p in panels)
            {
                p.targetTexture = null;
                p.clearColor = false;
            }
            scene.Release();
            foreach (var layer in layers) layer.Release();

            if (sink != null) sink(pixels);
            else
            {
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
                tex.SetPixels32(pixels);
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), tex.EncodeToPNG());
                Destroy(tex);
                _uiShots++;
            }
            yield return null;
        }

        static Color32[] Read(RenderTexture rt, int w, int h)
        {
            var was = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0, false);
            tex.Apply(false);
            RenderTexture.active = was;
            var pixels = tex.GetPixels32();
            Destroy(tex);
            return pixels;
        }

        static float[] _toLinear;
        static byte[] _toSrgb;

        /// <summary>
        /// A panel layer over the picture so far, in linear light as the GPU blends: the layer holds premultiplied
        /// colour (UI Toolkit drew it over a cleared, transparent target), stored sRGB-encoded.
        /// </summary>
        static void Over(Color32[] layer, Color32[] under)
        {
            if (_toLinear == null)
            {
                _toLinear = new float[256];
                for (int i = 0; i < 256; i++) _toLinear[i] = Mathf.GammaToLinearSpace(i / 255f);
                _toSrgb = new byte[4096];
                for (int i = 0; i < 4096; i++) _toSrgb[i] = (byte)Mathf.RoundToInt(Mathf.LinearToGammaSpace(i / 4095f) * 255);
            }
            for (int i = 0; i < under.Length; i++)
            {
                var top = layer[i];
                if (top.a == 0) continue;
                var bottom = under[i];
                float keep = 1 - top.a / 255f;
                under[i] = new Color32(Mix(top.r, bottom.r, keep), Mix(top.g, bottom.g, keep), Mix(top.b, bottom.b, keep), 255);
            }
        }

        static byte Mix(byte top, byte bottom, float keep) =>
            _toSrgb[Mathf.Clamp(Mathf.RoundToInt((_toLinear[top] + _toLinear[bottom] * keep) * 4095), 0, 4095)];

        /// <summary>
        /// Every visible text and control inside its screen and not cut short; every 16:9 column at the centre and
        /// 16:9 wide; every modal's panel centred in its column.
        /// </summary>
        void CheckLayout(string shot)
        {
            foreach (var document in FindObjectsByType<UIDocument>(FindObjectsSortMode.None))
            {
                var root = document.rootVisualElement;
                if (root == null || root.panel == null || !document.isActiveAndEnabled) continue;
                var screen = root.worldBound;
                root.Query<VisualElement>().ForEach(e =>
                {
                    if (e == root || !UiFocus.IsShown(e) || e.resolvedStyle.opacity <= 0.01f) return;
                    var b = e.worldBound;
                    if (b.width < 1 || b.height < 1 || float.IsNaN(b.x)) return;
                    bool control = e.focusable && e.pickingMode == PickingMode.Position && e.canGrabFocus;
                    var text = e as TextElement;
                    bool hasText = text != null && !string.IsNullOrEmpty(text.text);
                    if (!control && !hasText) return;
                    if (InsideScroll(e)) return;   // scrolled content may sit outside its viewport
                    if (InsideContourLabels(e)) return;   // labels on the map run off its edges, as the map does
                    if (b.xMin < screen.xMin - 1 || b.yMin < screen.yMin - 1 || b.xMax > screen.xMax + 1 || b.yMax > screen.yMax + 1)
                        Problem(shot, $"{Describe(e)} is off the screen ({b.xMin:F0},{b.yMin:F0} to {b.xMax:F0},{b.yMax:F0} on {screen.width:F0}×{screen.height:F0})");
                    if (hasText && text.resolvedStyle.whiteSpace != WhiteSpace.Normal)
                    {
                        var need = text.MeasureTextSize(text.text, 0, VisualElement.MeasureMode.Undefined, 0, VisualElement.MeasureMode.Undefined);
                        if (need.x > text.contentRect.width + 1.5f)
                            Problem(shot, $"{Describe(e)} is cut short: \"{text.text}\" needs {need.x:F0} of {text.contentRect.width:F0}");
                    }
                });
                root.Query<ScrollView>().ForEach(scroll =>
                {
                    if (!UiFocus.IsShown(scroll) || scroll.contentContainer.childCount == 0) return;
                    float over = scroll.contentContainer.layout.width - scroll.contentViewport.layout.width;
                    if (over > 1) Problem(shot, $"{Describe(scroll)} scrolls sideways: its content is {over:F0} wider than it");
                });
                root.Query<StageColumn>().ForEach(column =>
                {
                    if (!UiFocus.IsShown(column)) return;
                    var parent = column.hierarchy.parent.worldBound;
                    var b = column.worldBound;
                    float want = StageColumn.WidthFor(parent.width, parent.height);
                    if (Mathf.Abs(b.width - want) > 1 || Mathf.Abs(b.center.x - parent.center.x) > 1)
                        Problem(shot, $"{Describe(column)} is {b.width:F0} wide at {b.center.x:F0}, not {want:F0} at {parent.center.x:F0}");
                    if (!column.hierarchy.parent.ClassListContains("modal")) return;
                    foreach (var child in column.Children())
                    {
                        if (!UiFocus.IsShown(child)) continue;
                        var c = child.worldBound;
                        if (Mathf.Abs(c.center.x - b.center.x) > 2 || Mathf.Abs(c.center.y - b.center.y) > 2)
                            Problem(shot, $"{Describe(child)} isn't centred in its column ({c.center.x:F0},{c.center.y:F0} vs {b.center.x:F0},{b.center.y:F0})");
                    }
                });
            }
        }

        /// <summary>
        /// The named parts on screen in this shot, for the HUD parity check against the mockup (tools/ui-parity,
        /// task P2-02): each shown element with a name, its box on the 1280×720 stage, its colours (0-255, as styled),
        /// type size and text. The mockup's data-ui names are the game's element names.
        /// </summary>
        void WriteLayout(string folder, string shot)
        {
            var sb = new StringBuilder("{\"shot\":\"").Append(shot).Append("\",\"parts\":{");
            var seen = new HashSet<string>();
            var hud = _viewer != null && _viewer.Hud != null ? _viewer.Hud.Document : null;
            var documents = FindObjectsByType<UIDocument>(FindObjectsSortMode.None).OrderBy(d => d == hud ? 0 : 1);
            foreach (var document in documents)
            {
                var root = document.rootVisualElement;
                if (root == null || root.panel == null || !document.isActiveAndEnabled) continue;
                var screen = root.panel.visualTree.worldBound;
                float k = screen.height > 0 ? 720f / screen.height : 1;
                root.Query<VisualElement>().ForEach(e =>
                {
                    if (string.IsNullOrEmpty(e.name) || !UiFocus.IsShown(e) || e.resolvedStyle.opacity <= 0.01f) return;
                    var b = e.worldBound;
                    if (b.width < 0.5f || b.height < 0.5f || float.IsNaN(b.x) || !seen.Add(e.name)) return;
                    var s = e.resolvedStyle;
                    var bg = s.backgroundColor;
                    // A see-through HUD panel draws its colour on a plate (MountainHud.Glass.cs): report that colour.
                    if (e.ClassListContains("glassy") && e.childCount > 0 && e[0].ClassListContains("hud-plate"))
                    {
                        bg = e[0].resolvedStyle.backgroundColor;
                        bg.a *= e[0].resolvedStyle.opacity;
                    }
                    if (seen.Count > 1) sb.Append(',');
                    sb.Append('"').Append(e.name).Append("\":{");
                    sb.AppendFormat(CultureInfo.InvariantCulture, "\"x\":{0:F2},\"y\":{1:F2},\"w\":{2:F2},\"h\":{3:F2}",
                        (b.x - screen.x) * k, (b.y - screen.y) * k, b.width * k, b.height * k);
                    sb.Append(",\"bg\":").Append(Rgba(bg)).Append(",\"color\":").Append(Rgba(s.color));
                    sb.Append(",\"border\":").Append(s.borderTopWidth > 0 ? Rgba(s.borderTopColor) : "null");
                    sb.AppendFormat(CultureInfo.InvariantCulture, ",\"fontSize\":{0:F1}", s.fontSize);
                    if (e is TextElement t && t.childCount == 0) sb.Append(",\"text\":\"").Append(Escape(t.text)).Append('"');
                    sb.Append('}');
                });
            }
            sb.Append("}}");
            File.WriteAllText(Path.Combine(folder, shot + ".layout.json"), sb.ToString());
        }

        static string Rgba(Color c) => string.Format(CultureInfo.InvariantCulture, "[{0},{1},{2},{3}]",
            Mathf.RoundToInt(c.r * 255), Mathf.RoundToInt(c.g * 255), Mathf.RoundToInt(c.b * 255), Mathf.RoundToInt(c.a * 255));

        static string Escape(string text) => (text ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace('\n', ' ').Trim();

        static bool InsideContourLabels(VisualElement e)
        {
            for (var x = e.hierarchy.parent; x != null; x = x.hierarchy.parent)
                if (x.name == "contour-labels") return true;
            return false;
        }

        static bool InsideScroll(VisualElement e)
        {
            for (var x = e.hierarchy.parent; x != null; x = x.hierarchy.parent)
                if (x is ScrollView) return true;
            return false;
        }

        static string Describe(VisualElement e)
        {
            string id = !string.IsNullOrEmpty(e.name) ? "#" + e.name : e.GetClasses().FirstOrDefault() is string c ? "." + c : e.GetType().Name;
            var parent = e.hierarchy.parent;
            while (parent != null && string.IsNullOrEmpty(parent.name)) parent = parent.hierarchy.parent;
            return parent != null ? $"{id} (in #{parent.name})" : id;
        }

        void Problem(string shot, string what)
        {
            _uiProblems++;
            _uiReport.Append(shot).Append(": ").AppendLine(what);
        }

        /// <summary>The window as the player sees it against the off-screen composite at the window's size.</summary>
        IEnumerator CompareWithWindow(string folder)
        {
            int w = Screen.width, h = Screen.height;
            yield return new WaitForEndOfFrame();
            var real = ScreenCapture.CaptureScreenshotAsTexture();
            var window = real.GetPixels32();
            File.WriteAllBytes(Path.Combine(folder, "compare_window.png"), real.EncodeToPNG());
            Destroy(real);
            Color32[] composite = null;
            yield return OffscreenShot(folder, "compare", w, h, p => composite = p);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
            tex.SetPixels32(composite);
            File.WriteAllBytes(Path.Combine(folder, "compare_offscreen.png"), tex.EncodeToPNG());
            Destroy(tex);
            double sum = 0;
            int n = Math.Min(window.Length, composite.Length);
            for (int i = 0; i < n; i++)
                sum += Math.Abs(window[i].r - composite[i].r) + Math.Abs(window[i].g - composite[i].g) + Math.Abs(window[i].b - composite[i].b);
            string line = string.Format(CultureInfo.InvariantCulture, "Off-screen composite vs the window at {0}×{1}: mean difference {2:F2} of 255 per channel (the drift holds still while capturing, so this is the composite alone)", w, h, sum / (3.0 * n));
            _uiReport.AppendLine(line);
            Debug.Log("[AppFlow] " + line);
        }
    }
}
