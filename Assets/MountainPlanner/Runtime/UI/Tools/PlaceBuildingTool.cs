using System;
using System.Threading.Tasks;
using MountainPlanner.Domain.Costs;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Edits;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Design;
using MountainPlanner.Presentation.Lifts;
using UnityEngine;

namespace MountainPlanner.UI.Tools
{
    /// <summary>
    /// BP-11: one more check on where a building may stand, beyond <see cref="BuildingRules"/> (4.16's water rules: the
    /// pump house's reach to its source, a booster's inlet and discharge). Runs off the main thread on an immutable
    /// document, so it must read nothing else that changes.
    /// </summary>
    public interface IPlacementRule
    {
        /// <summary>Why a building of <paramref name="kind"/> can't stand at <paramref name="centre"/> on
        /// <paramref name="bearingCentideg"/>, or null.</summary>
        string Problem(DesignDocument doc, BuildingKind kind, PointMm centre, int bearingCentideg);
    }

    /// <summary>
    /// Task 4.32's building placement (BP-03, BP-05…08, CS2-style): the building's own model rides the pointer, green
    /// where it can stand and red where it can't, with the price (the building and its pad's grading and clearing) beside
    /// the pointer. Ctrl+wheel turns it 15° a notch, Ctrl+Shift+wheel 1° (the plain wheel zooms, BF3); until it's turned
    /// its long side follows the contour. Page Up / Page Down raise or lower its pad a foot (BF2, as a lift terminal). The
    /// pad takes the whole model, aprons, yards and decks too (BF1). A click places it and the tool stays armed for the
    /// next one, which keeps the last turn (the level starts again at the ground's mean). Esc closes it.
    /// </summary>
    public sealed class PlaceBuildingTool : IDesignTool
    {
        public const string GarageId = "garage", PatrolHutId = "patrol-hut";
        const int FootprintSlot = 0, PadSlot = 1;
        /// <summary>A wheel notch's turn, and Shift's (centidegrees).</summary>
        public const int NotchCentideg = 1500, FineNotchCentideg = 100;
        /// <summary>The turn keys' step, and Shift's (the lift terminal's, LT21).</summary>
        const int KeyCentideg = 500, KeyShiftCentideg = 4500;

        /// <summary>The last turn in hand, kept for the next building (BP-03); null until one is turned.</summary>
        static int? s_turned;

        readonly BuildingKind _kind;
        readonly BuildingSpec _spec;
        readonly IPlacementRule[] _rules;
        ToolContext _ctx;
        int _bearing;
        bool _turned;
        float _wheel;
        int _levelFeet;   // BF2: Page Up / Page Down, over (+) or under the ground's mean
        int Offset => BuildingLevel.FromFeet(_levelFeet);
        // BP-09: the placed building being moved (the CS2 relocate), or null while placing new ones.
        PlacedBuilding _moving;
        bool _moved;

        // The ghost's check (the pad, its price, any problem), worked out off the main thread for one centre and bearing.
        sealed class Check
        {
            public PointMm Centre;
            public int Bearing;
            public int Offset;
            public long Revision;
            public BuildingPad Pad;
            public CostBreakdown Cost;
            public string Problem;
        }

        Task<Check> _checking;
        Check _check;
        PointMm _wantCentre;
        int _wantBearing = -1, _wantOffset;
        bool _haveWant;

        // A click being placed: the design's earthwork folded with it, then submitted.
        Task<(DesignCommand Cmd, DesignEarthwork.Result Rebuild, string Problem)> _placing;
        long _placingRevision;

        readonly ReviewModel _review = new ReviewModel();
        readonly Vector2[] _box = new Vector2[4], _pad = new Vector2[4];
        Check _shown;

        public PlaceBuildingTool(BuildingKind kind, IPlacementRule[] rules = null)
        {
            _kind = kind;
            _spec = BuildingCatalog.Of(kind);
            _rules = rules ?? Array.Empty<IPlacementRule>();
        }

        /// <summary>BP-11: a tool for <paramref name="kind"/> with more rules on where it may stand (4.16's hook).</summary>
        public static PlaceBuildingTool Begin(BuildingKind kind, IPlacementRule[] rules) => new PlaceBuildingTool(kind, rules);

        public static string ToolIdOf(BuildingKind kind) => BuildingCatalog.Word(kind);

        public string Id => ToolIdOf(_kind);
        public string Name => _spec.Name;
        public bool HasWork => false;   // every click is placed at once; nothing waits to be thrown away

        public void Arm(ToolContext context)
        {
            _ctx = context;
            _ctx.Earthwork?.Start();
            var w = context.Window;
            w.SetSteps(new[] { "Place" });
            w.SetStep(0);
            w.SetPlanShown(false);
            w.SetName(null);
            w.SetHint("Click to place it. Ctrl+wheel turns it 15°, Ctrl+Shift+wheel 1°; Page Up / Page Down raise or lower it a foot. It stands on a level pad, graded into the slope.");
            w.SetKeys((GameAction.TerminalTurnLeft, "turn"), (GameAction.TerminalTurnRight, "turn"),
                      (GameAction.TerminalLevelUp, "higher"), (GameAction.TerminalLevelDown, "lower"));
            w.SetMessage(null);
            w.SetNext(false, false);
            w.SetCommit(false, false);
            w.ShowReview(null);
            _ctx.Claim(GameAction.TerminalTurnLeft, true);   // Ctrl + wheel turns what's in hand
            _ctx.Claim(GameAction.TerminalTurnRight, true);
            _ctx.Claim(GameAction.TerminalLevelUp, true);     // BF2: Page Up / Page Down level it
            _ctx.Claim(GameAction.TerminalLevelDown, true);
            _levelFeet = 0;
            _turned = s_turned.HasValue;
            _bearing = s_turned ?? 0;
            _moving = null;
            _moved = false;
        }

        /// <summary>
        /// BP-09 (the CS2 relocate): after <see cref="Arm"/>, picks up <paramref name="building"/> from its card. Its ghost rides
        /// the pointer at its own turn and level; a click moves it (its old pad goes back to the ground, the new one is graded:
        /// one undo step) and the tool is done; Esc leaves it where it was.
        /// </summary>
        public void Choose(PlacedBuilding building)
        {
            if (_ctx == null || building == null || building.Kind != _kind) return;
            _moving = building;
            _moved = false;
            _bearing = building.BearingCentideg;
            _turned = true;
            _levelFeet = BuildingLevel.Feet(building.LevelOffsetMm);
            _check = null;
            _haveWant = false;
            var w = _ctx.Window;
            w.SetSteps(new[] { "Move" });
            w.SetStep(0);
            w.SetName(string.IsNullOrEmpty(building.Name) ? null : building.Name);
            w.SetHint("Click where it goes: its old pad goes back to the ground and a new one is graded. Ctrl+wheel turns it, Page Up / Page Down raise or lower it a foot; Esc leaves it where it was.");
        }

        public void Tick(in ToolInput input)
        {
            if (_placing != null) { FinishPlacing(); return; }
            if (_moved) { _ctx.BuildingGhost?.Hide(); _ctx.Preview.Hide(FootprintSlot); _ctx.Preview.Hide(PadSlot); return; }
            // The contour first, so a turn this frame turns from it.
            if (!_turned && input.HasGround && !input.OverPanel) _bearing = ContourBearing(new Vector2(input.Ground.x, input.Ground.z));
            Turn(input);
            _levelFeet = StepLevel(input, _levelFeet);
            TakeCheck();
            if (!input.HasGround || input.OverPanel)
            {
                _ctx.BuildingGhost?.Hide();
                _ctx.Preview.Hide(FootprintSlot);
                _ctx.Preview.Hide(PadSlot);
                Tip(null, false, input);
                return;
            }
            var at = new Vector2(input.Ground.x, input.Ground.z);
            var centre = input.Point;
            Want(centre, _bearing, Offset);

            bool current = _check != null && _check.Centre == centre && _check.Bearing == _bearing && _check.Offset == Offset && _check.Revision == _ctx.History.Revision;
            BuildingFootprint.Axis(_bearing, out double ux, out double uy);
            PadRects(at, (float)ux, (float)uy);
            string problem = !input.InCore || !CornersInCore() ? "Keep it inside the area." : current ? _check.Problem : null;
            bool bad = problem != null;
            _ctx.Preview.Line(FootprintSlot, _box, 4, bad ? PreviewInk.Bad : PreviewInk.Ok, true);
            _ctx.Preview.Line(PadSlot, _pad, 4, PreviewInk.Line, true);
            var tint = bad ? GhostTint.Bad : GhostTint.Ok;
            // The model at its pad's level (BF6: the patrol hut's floor 2 ft over it), once the check has graded it.
            float level = current && _check.Pad != null ? (float)_check.Pad.ModelMetres
                        : MeanGround(at) + (Offset + _spec.FloorOverPadMm) / 1000f;
            var facing = new Vector3((float)ux, 0, (float)uy);
            _ctx.BuildingGhost?.Show(_spec.Model, new Vector3(at.x, level, at.y), level, facing, tint);

            if (bad) Tip(problem, true, input);
            else if (current) Tip((_moving != null ? "Move here · " : "") + LiftCostSummary.Money(_check.Cost.TotalUsd) + LevelWords(_levelFeet), false, input);
            else Tip("…", false, input);
            if (current && !bad && _check != _shown) { _shown = _check; ShowCost(_check); }

            if (!input.Click) return;
            if (bad) { _ctx.Window.SetMessage(problem, true); return; }
            if (!current) { _ctx.Window.SetMessage("Working out the pad…"); return; }
            Place(centre, _bearing);
        }

        // ---------- level (BF2) ----------

        /// <summary>BF2: Page Up / Page Down a foot, within the lift terminal's range (−10 … +30 ft). The Pump house tool
        /// levels the same way.</summary>
        public static int StepLevel(in ToolInput input, int feet)
        {
            if (input.Pressed(ToolKeys.LevelUp)) feet = Math.Min(BuildingLevel.MaxFeet, feet + 1);
            if (input.Pressed(ToolKeys.LevelDown)) feet = Math.Max(BuildingLevel.MinFeet, feet - 1);
            return feet;
        }

        /// <summary>" · +3 ft" beside the price, nothing at the ground's mean.</summary>
        public static string LevelWords(int feet) => feet == 0 ? "" : $" · {(feet > 0 ? "+" : "−")}{Math.Abs(feet)} ft";

        // ---------- turning (BP-03) ----------

        void Turn(in ToolInput input)
        {
            int turn = TurnOf(input, ref _wheel);
            if (turn == 0) return;
            _bearing = BuildingFootprint.Wrap(_bearing - turn);
            _turned = true;
            s_turned = _bearing;
        }

        /// <summary>
        /// BP-03: this frame's turn of whatever is in hand, centidegrees anticlockwise seen from above: the turn keys 5°
        /// (Shift 45°), a Ctrl+wheel notch 15° (Ctrl+Shift+wheel 1°). Part notches carry in <paramref name="wheel"/>. The Pump house
        /// tool turns the same way.
        /// </summary>
        public static int TurnOf(in ToolInput input, ref float wheel)
        {
            int turn = 0;
            if (input.Pressed(ToolKeys.TurnLeft)) turn += input.Shift ? KeyShiftCentideg : KeyCentideg;
            if (input.Pressed(ToolKeys.TurnRight)) turn -= input.Shift ? KeyShiftCentideg : KeyCentideg;
            if (input.TurnNotches != 0)
            {
                // A wheel notch up turns it anticlockwise seen from above, as the turn-left key does; part notches carry.
                wheel += input.TurnNotches;
                int whole = (int)wheel;
                wheel -= whole;
                turn += whole * (input.Shift ? FineNotchCentideg : NotchCentideg);
            }
            return turn;
        }

        /// <summary>
        /// BP-03: the bearing that lays the long side along the contour at <paramref name="at"/> (local metres), the yard side
        /// (+v) downhill, in whole degrees; north on flat ground.
        /// </summary>
        int ContourBearing(Vector2 at) => ContourBearing(_ctx.Surface, at, _bearing);

        /// <summary>The contour bearing at <paramref name="at"/> on <paramref name="s"/>, or <paramref name="fallback"/> on flat ground.</summary>
        public static int ContourBearing(World.ITerrainSurface s, Vector2 at, int fallback)
        {
            const float d = 4f;
            if (s == null) return fallback;
            float gx = s.HeightAt(at.x + d, at.y) - s.HeightAt(at.x - d, at.y);
            float gz = s.HeightAt(at.x, at.y + d) - s.HeightAt(at.x, at.y - d);
            if (float.IsNaN(gx) || float.IsNaN(gz) || gx * gx + gz * gz < 1e-4f) return fallback;
            return ContourBearing(gx, gz);
        }

        /// <summary>The contour bearing for an uphill gradient (gx east, gz north): u across it, v (= (cos b, −sin b)) downhill.</summary>
        public static int ContourBearing(float gx, float gz)
        {
            // u = (sin b, cos b) along the contour, of its two ways the one with v = (cos b, −sin b) downhill:
            // u = (gz, −gx)/|g| gives v = (−gx, −gz)/|g|.
            double b = Math.Atan2(gz, -gx);
            int deg = (int)Math.Round(b * 180 / Math.PI);
            return BuildingFootprint.Wrap(deg * 100);
        }

        /// <summary>The ground's mean over the pad (a quick guess until the check grades it).</summary>
        float MeanGround(Vector2 at)
        {
            var s = _ctx.Surface;
            if (s == null) return 0;
            BuildingFootprint.Axis(_bearing, out double ux, out double uy);
            var c0 = PadCentre(at, (float)ux, (float)uy);
            float hl = _spec.PadLengthMm / 2000f, hw = _spec.PadWidthMm / 2000f;
            float sum = 0;
            int n = 0;
            for (int i = -2; i <= 2; i++)
                for (int j = -1; j <= 1; j++)
                {
                    float a = hl * i / 2f, c = hw * j;
                    float h = s.HeightAt(c0.x + (float)ux * a + (float)uy * c, c0.y + (float)uy * a - (float)ux * c);
                    if (float.IsNaN(h)) continue;
                    sum += h;
                    n++;
                }
            return n > 0 ? sum / n : 0;
        }

        /// <summary>The pad's centre for the building centred at <paramref name="at"/> (local metres).</summary>
        Vector2 PadCentre(Vector2 at, float ux, float uy)
        {
            float cu = (_spec.PadUMinMm + _spec.PadUMaxMm) / 2000f, cv = (_spec.PadVMinMm + _spec.PadVMaxMm) / 2000f;
            return at + new Vector2(ux, uy) * cu + new Vector2(uy, -ux) * cv;
        }

        // The whole model's pad (BF1) and the 5 ft graded round it.
        void PadRects(Vector2 at, float ux, float uy)
        {
            float hl = _spec.PadLengthMm / 2000f, hw = _spec.PadWidthMm / 2000f, m = (float)TerminalPad.MarginMetres;
            var c = PadCentre(at, ux, uy);
            Rect4(_box, c, ux, uy, hl, hw);
            Rect4(_pad, c, ux, uy, hl + m, hw + m);
        }

        // v = (uy, −ux): the yard side, to the right of u seen from above.
        static void Rect4(Vector2[] into, Vector2 at, float ux, float uy, float hl, float hw)
        {
            var u = new Vector2(ux, uy) * hl;
            var v = new Vector2(uy, -ux) * hw;
            into[0] = at - u - v;
            into[1] = at + u - v;
            into[2] = at + u + v;
            into[3] = at - u + v;
        }

        bool CornersInCore()
        {
            var core = _ctx.Core;
            if (core.width <= 0) return true;
            for (int i = 0; i < 4; i++) if (!core.Contains(_box[i])) return false;
            return true;
        }

        // ---------- the check, off the main thread (BP-05, BP-06, BP-08) ----------

        void Want(PointMm centre, int bearing, int offset)
        {
            if (_haveWant && _wantCentre == centre && _wantBearing == bearing && _wantOffset == offset) { StartCheck(); return; }
            _wantCentre = centre;
            _wantBearing = bearing;
            _wantOffset = offset;
            _haveWant = true;
            StartCheck();
        }

        void StartCheck()
        {
            if (_checking != null || !_haveWant) return;
            if (_check != null && _check.Centre == _wantCentre && _check.Bearing == _wantBearing && _check.Offset == _wantOffset && _check.Revision == _ctx.History.Revision) return;
            var host = _ctx.Earthwork;
            var doc = _ctx.History.Document;
            long revision = _ctx.History.Revision;
            var kind = _kind;
            var centre = _wantCentre;
            int bearing = _wantBearing, offset = _wantOffset;
            var rules = _rules;
            var except = _moving?.Id ?? default;
            if (host == null || !host.Ready || host.Earthwork == null)
            {
                // No ground session (tests, or still starting): the rules alone, no pad or price for the ground.
                if (host != null) { _ctx.Window.SetMessage("Getting the ground ready…"); return; }
                _check = new Check { Centre = centre, Bearing = bearing, Offset = offset, Revision = revision, Problem = Problems(doc, kind, centre, bearing, rules, null, except),
                                     Cost = BuildingCost.Of(kind, default) };
                return;
            }
            var heights = host.Heights;
            var site = host.Earthwork.Site;
            var trees = host.Trees;
            _checking = Task.Run(() =>
            {
                var pad = BuildingEarthwork.Analyse(kind, centre, bearing, heights, site, offset);
                return new Check
                {
                    Centre = centre, Bearing = bearing, Offset = offset, Revision = revision, Pad = pad,
                    Cost = BuildingCost.Of(kind, BuildingCost.OfPad(pad, heights, trees)),
                    Problem = Problems(doc, kind, centre, bearing, rules, pad, except),
                };
            });
        }

        static string Problems(DesignDocument doc, BuildingKind kind, PointMm centre, int bearing, IPlacementRule[] rules, BuildingPad pad, BuildingId except = default)
        {
            // A building being moved never stands in its own way, nor counts again toward the most a design holds (BP-09).
            string p = BuildingRules.OverlapProblem(doc, kind, centre, bearing, except);
            if (p == null && pad != null) p = BuildingRules.SiteProblem(pad);
            if (p == null && except == default && doc.Buildings.Count >= BuildingRules.MaxBuildings) p = $"A resort holds up to {BuildingRules.MaxBuildings} buildings.";
            for (int i = 0; p == null && i < rules.Length; i++) p = rules[i].Problem(doc, kind, centre, bearing);
            return p;
        }

        void TakeCheck()
        {
            if (_checking == null || !_checking.IsCompleted) return;
            if (_checking.IsFaulted) Debug.LogException(_checking.Exception);
            else _check = _checking.Result;
            _checking = null;
            if (_ctx.Earthwork != null && _ctx.Earthwork.Ready) _ctx.Window.SetMessage(null);
            StartCheck();   // the pointer moved on meanwhile
        }

        void ShowCost(Check c)
        {
            _review.Clear();
            foreach (var line in c.Cost.Lines) _review.Add(line.Name, LiftCostSummary.Money(line.Usd));
            if (c.Pad != null) _review.Add("Pad", $"cut {ToolFormat.Volume(c.Pad.CutCubicMetres)}, fill {ToolFormat.Volume(c.Pad.FillCubicMetres)}{LevelWords(BuildingLevel.Feet(c.Offset))}",
                                           "BP-05: level at the ground's mean under it (BF2: Page Up / Page Down a foot)");
            _review.Add("Total", LiftCostSummary.Money(c.Cost.TotalUsd));
            _review.Ready(false, false);
            _ctx.Window.ShowReview(_review);
        }

        void Tip(string text, bool bad, in ToolInput input) => _ctx.Window?.SetPointerTip(text, bad, input.Screen);

        // ---------- placing (BP-07) ----------

        void Place(PointMm centre, int bearing)
        {
            var host = _ctx.Earthwork;
            long revision = _ctx.History.Revision;
            DesignCommand cmd = _moving != null
                ? new MoveBuilding(revision, _moving.Id, centre, bearing, Offset)
                : (DesignCommand)new AddBuilding(revision, _kind, centre, bearing, levelOffsetMm: Offset);
            var doc = _ctx.History.Document;
            var committed = _ctx.History.Terrain;
            var fold = host != null && host.Ready ? host.Earthwork : null;
            _placingRevision = revision;
            _ctx.Window.SetMessage(_moving != null ? "Moving…" : "Placing…");
            _placing = Task.Run(() =>
            {
                var after = cmd.Apply(doc);
                if (!after.Accepted) return (cmd, (DesignEarthwork.Result)null, after.Reason);
                return (cmd, fold?.Rebuild(after.Document, committed), (string)null);
            });
        }

        void FinishPlacing()
        {
            if (!_placing.IsCompleted) return;
            var t = _placing;
            _placing = null;
            if (t.IsFaulted) { Debug.LogException(t.Exception); _ctx.Window.SetMessage("Couldn't place it.", true); return; }
            var (cmd, rebuild, problem) = t.Result;
            if (problem != null) { _ctx.Window.SetMessage(problem, true); return; }
            if (_ctx.History.Revision != _placingRevision) { _ctx.Window.SetMessage(null); return; }   // the design moved on: click again
            var result = _ctx.Submit?.Invoke(cmd, rebuild?.Edits);
            if (result == null || !result.Accepted) return;
            if (rebuild != null && _ctx.History.Terrain == rebuild.Edits) _ctx.Earthwork?.Earthwork?.Accept(rebuild);
            _ctx.Window.SetMessage(null);
            if (_moving != null)
            {
                _ctx.Notice?.Invoke(Named(_moving) + " moved");
                _moved = true;   // done: the app closes the tool (MoveDone)
                _check = null;
                return;
            }
            _ctx.Notice?.Invoke(_spec.Name + " placed");
            _check = null;   // the next one checks against the new design
            _levelFeet = 0;  // and starts at the ground's mean again
        }

        string Named(PlacedBuilding b) => string.IsNullOrEmpty(b.Name) ? _spec.Name : b.Name;

        public ToolBackOut Escape() => ToolBackOut.Close;   // a move not yet clicked leaves the building where it was

        public DesignCommand Commit(WorkStage stage, long baseRevision) => null;   // a click places it (BP-07)

        public void Committed(CommandResult result) { }

        public void Disarm()
        {
            if (_ctx == null) return;
            _ctx.BuildingGhost?.Hide();
            _ctx.Window?.SetPointerTip(null, false, default);
            _ctx.Preview.Clear();
            _ctx = null;
        }

        // For tests and scripted captures.
        public int Bearing => _bearing;
        public bool Turned => _turned;
        public int LevelFeet => _levelFeet;
        public bool Busy => _checking != null || _placing != null;
        /// <summary>The building being moved (BP-09: its placed model hides while its ghost is in hand), or 0.</summary>
        public ulong MovingKey => _moved ? 0 : _moving?.Id.Value ?? 0;
        /// <summary>A move was placed: the app closes the tool.</summary>
        public bool MoveDone => _moved;
        internal static void ForgetTurn() => s_turned = null;
    }
}
