using System;
using System.Globalization;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Design;
using UnityEngine;

namespace MountainPlanner.UI.Tools
{
    /// <summary>
    /// Task 4.15's Pump house tool (P; HY-01, HY-05 v2, SG-06; the approved mockup's snowhouse), placed CS2-style since
    /// task 4.32 (BP-03, BP-05): the house's own model rides the pointer; within 300 ft of a source's water (a pond, a dam or
    /// a lake used for snowmaking) it draws from it, and away from water it is pipe-fed (task 4.16 HY-11: a booster on a
    /// main, taking a pipe at its inlet). Long side along the contour until Ctrl+wheel turns it (15° a notch,
    /// Ctrl+Shift+wheel 1°); a click places it, then review: a 60 × 40 ft house with a 1,000 hp pump holding 600 psi (to about 2,430 gpm
    /// before its power runs out) and the compressor (5,000 cfm by default). It always stands on a level pad (BP-05). Water
    /// lines connect anywhere on its footprint.
    /// </summary>
    public sealed class PumpHouseTool : IDesignTool, IKeepsWork
    {
        public const string ToolId = "pump";
        const int FootprintSlot = 0, CentreSlot = 1, BearingSlot = 2, WaterSlot = 3;

        enum Step { Centre, Review }

        ToolContext _ctx;
        Step _step;
        PointMm _centre;
        int _bearing;
        SourceNear? _source;
        bool _turned;
        float _wheel;
        int _levelFeet;   // BF2: Page Up / Page Down, over (+) or under the ground's mean
        int _cfm = SnowRules.DefaultCompressorCfm;
        PumpHouseWaterRule _rule;
        string _name;
        Action<int, string> _setCfm;
        // Owner 2026-12-16: the pump's horsepower is chosen before placing; the compressor gives way to the floor (HY-11).
        int _hp = PumpSpec.House.Hp;
        Action<int, string> _setHp;
        readonly ReviewModel _review = new ReviewModel();
        readonly Vector2[] _box = new Vector2[4];
        readonly Vector2[] _two = new Vector2[2];

        public string Id => ToolId;
        public string Name => "Pump house";
        public bool HasWork => _step != Step.Centre;

        public void Arm(ToolContext context)
        {
            _ctx = context;
            var w = context.Window;
            w.SetSteps(new[] { "Place", "Review" });
            w.SetPlanShown(false);
            w.SetGoLabel("Break ground");
            w.RemoveOption("found");
            w.RemoveOption("cfm");
            _rule = new PumpHouseWaterRule(context.SourceNear);
            _setCfm = w.AddSlider("cfm", "Compressor", SnowRules.MinCompressorCfm, SnowRules.MaxCfmFor(PumpSpec.House.Hp), 500, _cfm,
                v => { _cfm = v; _setCfm(v, Cfm(v)); Review(); }, "SG-06: the air its guns share; 0 is a pump-only house (HY-11)");
            _setCfm(_cfm, Cfm(_cfm));
            w.RemoveOption("hp");
            _setHp = w.AddSlider("hp", "Pump", SnowRules.MinHouseHp, SnowRules.MaxHouseHp, SnowRules.HouseHpStep, _hp, SetHp,
                "More horsepower holds the pressure for more water; it takes floor from the compressor (HY-11)");
            _setHp(_hp, Hp(_hp));
            Restart();
        }

        static string Hp(int hp) => hp.ToString("N0", CultureInfo.InvariantCulture) + " hp";

        /// <summary>The pump the house is built with: the chosen horsepower, the standard setpoint.</summary>
        public PumpSpec Spec => new PumpSpec(_hp, PumpSpec.House.EfficiencyPermille, PumpSpec.House.BoostPsi, true);

        /// <summary>The slider's move (also for tests): a bigger pump leaves less floor, so the compressor comes down to fit.</summary>
        public void SetHp(int hp)
        {
            _hp = Math.Max(SnowRules.MinHouseHp, Math.Min(SnowRules.MaxHouseHp, hp / SnowRules.HouseHpStep * SnowRules.HouseHpStep));
            _setHp?.Invoke(_hp, Hp(_hp));
            int room = SnowRules.MaxCfmFor(_hp);
            if (_cfm > room) { _cfm = room; _setCfm?.Invoke(_cfm, Cfm(_cfm)); }
            Review();
        }

        static string Cfm(int cfm) => cfm == 0 ? "Pump only" : cfm.ToString("N0", CultureInfo.InvariantCulture) + " cfm";

        void Restart()
        {
            _step = Step.Centre;
            _source = null;
            _name = NextName();
            var w = _ctx.Window;
            w.SetName(_name);
            w.SetRenamable(Rename);
            w.SetStep(0);
            w.SetHint("Place the pump house within 300 ft of a pond, a dam or a lake you use for snowmaking to draw its water, or anywhere on a main to boost it (bring a pipe to its inlet). Ctrl+wheel turns it 15°, Ctrl+Shift+wheel 1°; Page Up / Page Down raise or lower it a foot.");
            w.SetKeys((GameAction.TerminalTurnLeft, "turn"), (GameAction.TerminalTurnRight, "turn"),
                      (GameAction.TerminalLevelUp, "higher"), (GameAction.TerminalLevelDown, "lower"));
            w.SetMessage(null);
            _levelFeet = 0;
            Hold(true);
            w.ShowOption("cfm", false);
            w.SetNext(false, false);
            w.SetCommit(false, false);
            w.ShowReview(null);
            _ctx.Preview.Clear();
        }

        // The house in hand takes the turn (Ctrl + wheel, BP-03) and level (Page Up / Page Down, BF2) keys.
        void Hold(bool on)
        {
            _ctx.Claim(GameAction.TerminalTurnLeft, on);
            _ctx.Claim(GameAction.TerminalTurnRight, on);
            _ctx.Claim(GameAction.TerminalLevelUp, on);
            _ctx.Claim(GameAction.TerminalLevelDown, on);
        }

        string NextName()
        {
            var net = _ctx.History.Document.Snow;
            for (int n = net.Houses.Count + 1; ; n++)
            {
                string name = "Pump house " + n;
                bool taken = false;
                foreach (var h in net.Houses) taken |= h.Name == name;
                if (!taken) return name;
            }
        }

        string Rename(string name)
        {
            if (DesignRules.NameProblem(name) is string p) return p;
            _name = name;
            _ctx.Window.SetName(name);
            return null;
        }

        public void Tick(in ToolInput input)
        {
            bool here = input.HasGround && !input.OverPanel;
            switch (_step)
            {
                case Step.Centre:
                {
                    var at = new Vector2(input.Ground.x, input.Ground.z);
                    if (!_turned && here) _bearing = PlaceBuildingTool.ContourBearing(_ctx.Surface, at, _bearing);   // the contour first, so a turn turns from it
                    int turn = PlaceBuildingTool.TurnOf(input, ref _wheel);
                    if (turn != 0) { _bearing = BuildingFootprint.Wrap(_bearing - turn); _turned = true; }
                    _levelFeet = PlaceBuildingTool.StepLevel(input, _levelFeet);
                    if (!here) { _ctx.Preview.Hide(FootprintSlot); _ctx.Preview.Hide(WaterSlot); _ctx.BuildingGhost?.Hide(); return; }
                    var near = _rule.SourceAt(input.Point);
                    string problem = _rule.Problem(_ctx.History.Document, BuildingKind.PumpHouse, input.Point, _bearing);
                    bool ok = input.InCore && problem == null;
                    DrawHouse(input.Point, _bearing, ok ? PreviewInk.Ok : PreviewInk.Bad);
                    Ghost(at, ok);
                    if (near.HasValue) { _two[0] = SnowSnap.Xz(input.Point); _two[1] = SnowSnap.Xz(near.Value.Water); _ctx.Preview.Line(WaterSlot, _two, 2, PreviewInk.Snap); }
                    else _ctx.Preview.Hide(WaterSlot);
                    if (!input.Click) return;
                    if (!input.InCore) { _ctx.Window.SetMessage("Keep the pump house inside the core.", true); return; }
                    if (problem != null) { _ctx.Window.SetMessage(problem, true); return; }
                    _centre = input.Point;
                    _source = near;
                    _step = Step.Review;
                    Hold(false);   // placed: nothing in hand to turn or level
                    var w = _ctx.Window;
                    w.SetStep(1);
                    w.SetHint(near.HasValue
                        ? "Draws from " + near.Value.Name + ", " + ToolFormat.Length(near.Value.DistanceMetres) + " from the water. Check it and Break ground. Then draw a water line from it (N)."
                        : "Pipe-fed: no water within 300 ft, so it pumps what a pipe brings to its inlet (its water side). Break ground, then draw a main into its inlet (N).");
                    w.SetKeys();
                    w.SetMessage(null);
                    w.ShowOption("cfm", true);
                    _ctx.Preview.Dot(CentreSlot, SnowSnap.Xz(_centre), PreviewInk.Snap);
                    Review();
                    return;
                }
            }
        }

        // The house in hand as its own model (BP-03), on the ground at its centre, raised or lowered with its pad (BF2).
        void Ghost(Vector2 at, bool ok)
        {
            var ghost = _ctx.BuildingGhost;
            if (ghost == null) return;
            float level = _ctx.Surface != null ? _ctx.Surface.HeightAt(at.x, at.y) : 0;
            if (float.IsNaN(level)) level = 0;
            level += BuildingLevel.FromFeet(_levelFeet) / 1000f;
            BuildingFootprint.Axis(_bearing, out double ux, out double uy);
            ghost.Show(BuildingCatalog.Of(BuildingKind.PumpHouse).Model, new Vector3(at.x, level, at.y), level, new Vector3((float)ux, 0, (float)uy),
                       ok ? Presentation.Lifts.GhostTint.Ok : Presentation.Lifts.GhostTint.Bad);
        }

        void DrawHouse(PointMm centre, int bearing, PreviewInk ink)
        {
            int n = SnowSnap.Footprint(centre, bearing, _box);
            _ctx.Preview.Line(FootprintSlot, _box, n, ink, true);
        }

        AddPumpHouse Command(long revision) => new AddPumpHouse(revision, _name, _centre, _bearing, _source?.Id ?? 0, HouseFoundation.Flatten, _cfm, BuildingLevel.FromFeet(_levelFeet), _hp);

        void Review()
        {
            if (_ctx == null || _step != Step.Review) return;
            var spec = Spec;
            double holds = SnowPumps.HoldsGpm(spec);
            var check = Command(_ctx.History.Revision).Apply(_ctx.History.Document);
            _review.Clear();
            if (_source.HasValue) _review.Add("Source", $"{_source.Value.Name} · {ToolFormat.Length(_source.Value.DistanceMetres)} to the water", "WS-05: its intake draws from it");
            else _review.Add("Source", "Pipe-fed: bring a pipe to its inlet", "HY-11: a booster on a main, pumping what the pipe brings");
            _review.Add("Building", (DisplayUnits.Current == Domain.Measure.UnitSystem.Imperial ? "60 × 40 ft" : "18 × 12 m") + " · on a level pad" + PlaceBuildingTool.LevelWords(_levelFeet),
                        "BP-05: cut and filled level at the ground's mean under it, its apron and yard too (BF1); Page Up / Page Down a foot (BF2)");
            var host = _ctx.Earthwork;
            if (host != null && host.Ready && host.Earthwork != null)
            {
                var pad = BuildingEarthwork.Analyse(BuildingKind.PumpHouse, _centre, _bearing, host.Heights, host.Earthwork.Site, BuildingLevel.FromFeet(_levelFeet));
                _review.Add("Pad", $"cut {ToolFormat.Volume(pad.CutCubicMetres)}, fill {ToolFormat.Volume(pad.FillCubicMetres)}", "Graded when you break ground; Ctrl+Z takes it back with the house");
                if (BuildingRules.SiteProblem(pad) is string steep) _review.Warn(steep, null);
            }
            _review.Add("Pump", $"{spec.Hp:N0} hp at {spec.EfficiencyPermille / 10}% · holds {spec.BoostPsi} psi", "HY-05 v2: a pressure setpoint up to its power; set it on its card");
            _review.Add($"Holds {spec.BoostPsi} psi to", ToolFormat.Gpm(holds), $"Past that its {spec.Hp:N0} hp runs out and the pressure falls (3,960 · hp · η ÷ Q ft)");
            _review.Add("Compressor", _cfm == 0 ? "Pump only · no air for guns" : Cfm(_cfm) + $" · about {_cfm / 56} warm or {_cfm / 16} cold guns", "SG-06: 56 cfm a gun at stages 1–3, 16 at 4–5");
            _review.Add("Floor", $"{SnowRules.FloorUsed(spec.Hp, _cfm) / 100:N0} of {SnowRules.FloorHundredths / 100:N0} sq ft", "HY-11: 0.40 sq ft a hp of pump and 0.13 a cfm of compressor");
            if (!check.Accepted) _review.Warn(check.Reason, null, true);
            _review.Ready(check.Accepted, false);
            _ctx.Window.ShowReview(_review);
            _ctx.Window.SetCommit(check.Accepted, false);
        }

        public ToolBackOut Escape()
        {
            if (_step == Step.Review) { Restart(); return ToolBackOut.Stepped; }
            return ToolBackOut.Close;
        }

        public DesignCommand Commit(WorkStage stage, long baseRevision) =>
            stage == WorkStage.Built && _step == Step.Review ? Command(baseRevision) : null;

        public void Committed(CommandResult result)
        {
            _ctx.Notice?.Invoke(_name + " built");
            Restart();
        }

        public void AskBeforeLeaving(Action then) => _ctx.Window.SetAskRow("Leave without building this pump house?", GameAction.ToolNext,
            ("leave", "Leave", () => { _step = Step.Centre; then(); }), ("stay", "Stay", () => _ctx.Window.SetAskRow(null, GameAction.ToolNext)));

        public void Disarm()
        {
            if (_ctx == null) return;
            _ctx.BuildingGhost?.Hide();
            _ctx.Preview.Clear();
            _ctx = null;
        }

        // For tests and scripted captures.
        public bool Reviewing => _step == Step.Review;
        public ulong Source => _source?.Id ?? 0;
        public int Bearing => _bearing;
        public int LevelFeet => _levelFeet;
    }
}
