using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Edits;
using MountainPlanner.Domain.Measure;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Design;
using UnityEngine;

namespace MountainPlanner.UI.Tools
{
    public enum TrailToolMode { New, Edit, Remove }

    /// <summary>
    /// The Trails tab's tools (TF-01 to TF-09; P3-06's tool contract, task 08's analysis), one class in three modes.
    ///
    /// <b>New:</b> step 1 paints the trail's area: left-drag paints, Shift-drag erases, [ and ] change the brush, Ctrl+Z
    /// undoes a stroke; after each stroke the footprint, its area and the estimated rating (TD-06) are worked out off the
    /// main thread (CF-02, CF-03), and a second separate patch blocks Next. Step 2 takes the head and the tail, each
    /// snapping within 30 ft (TR-05); then the whole trail is analysed against the design's earthwork (TL3): the automatic
    /// centreline (TR-03), the grade when the player chose Graded (GR-14: a new trail starts Natural), clearing (CL-01,
    /// CL-02, CL-08), the rating (TD-01 v2, TD-02), the yellow pending contours (CF-08) and red stretches too steep to bench
    /// (GR-07). Break ground submits <see cref="AddTrail"/> with the edits.
    ///
    /// <b>Edit</b> (TF-07, owner TL16): click a trail; Repaint and Move ends reopen its own steps, Natural or Graded and
    /// Rename go straight to review; Apply submits one <see cref="EditTrail"/>, and grading runs again only where something
    /// changed (TL3). The trail keeps its setting (GR-14). <b>Remove</b>: click a trail; its review restores the ground and
    /// trees (CL-07) with <see cref="DeleteTrail"/>.
    /// </summary>
    public partial class TrailTool : IDesignTool
    {
        static readonly string[] NewSteps = { "Paint", "Head and tail", "Review" };
        static readonly string[] EditSteps = { "Pick", "Paint", "Head and tail", "Review" };
        static readonly string[] RemoveSteps = { "Pick", "Remove" };
        const int MinFeet = 25, MaxFeet = 400, StepFeet = 5;

        // The brush width is remembered for the session (the mockup's S.trailWidth).
        static int _lastFeet = DefaultFeet;
        const int DefaultFeet = 100;

        /// <summary>Bug Bash 2 BB117: forgets the session's brush width, so one test's brush can't reach the next.</summary>
        internal static void ForgetBrush() => _lastFeet = DefaultFeet;

        enum Step { Pick, Paint, Ends, Review }

        /// <summary>A painted footprint and what step 1 shows.</summary>
        sealed class Paint
        {
            public TrailShape Shape;
            public TrailFootprint Footprint;
            public double Estimate = double.NaN;
        }

        /// <summary>The whole trail worked out (step 2 onward).</summary>
        public sealed class Analysis
        {
            public DesignEarthwork.Result Rebuild;
            public TrailBuild Build;
            public TrailRating.Result Rating;
            public List<double> Contours;
            public long BaseRevision;
            public bool Graded;
            public string Problem;
        }

        readonly TrailToolMode _mode;
        ToolContext _ctx;
        Step _step;
        int _feet;
        bool _graded;
        string _name;
        Trail _target;
        // Sections finding 7: a trail keeps its clearing's shape; strokes live only here, while painting. Edit paints onto
        // the picked trail's shape (_base), New onto nothing; _shape is the worked-out result the commands send.
        TrailShape _base, _shape;
        readonly List<Stroke> _strokes = new List<Stroke>();
        readonly List<PointMm> _live = new List<PointMm>();
        bool _painting, _liveErase;
        Vector2 _lastXz;
        Vector2[] _left = new Vector2[64], _right = new Vector2[64];
        TrailFootprint _raster;
        double _estimate = double.NaN;
        bool _analysing, _wantAnalysis;
        Analysis _analysis;
        SnapHit _head, _tail;
        bool _hasHead, _hasTail;
        float _headZ, _tailZ;
        readonly ReviewModel _review = new ReviewModel();
        readonly Vector2[] _pair = new Vector2[2];
        Vector2[] _line = new Vector2[64];
        System.Action<int, string> _setWidth;
        (System.Action<bool> Set, UnityEngine.UIElements.Button Box) _grading;
        // TD-07 (owner R1, R2): the sign the player posts, picked in the window; nothing preselected, and none builds.
        SlopeBands.Band? _posted;
        System.Action<int> _setPosted;
        UnityEngine.UIElements.Button[] _editButtons;
        TrailProfileStrip _strip;
        // Footprints of the design's trails, for picking (Edit, Remove); kept while each trail is unchanged.
        readonly Dictionary<TrailId, (Trail trail, TrailFootprint fp)> _picks = new Dictionary<TrailId, (Trail, TrailFootprint)>();
        Trail _hover;

        // Preview slots: 0 brush, 1 live stroke, 4 snap, 5–7 ends, 8 centreline, 10–199 strokes, 200+ red stretches.
        const int CentrelineSlot = 8, StrokeSlots = 10, RedSlots = 200;

        protected TrailTool(TrailToolMode mode) { _mode = mode; }

        public string Id => _mode == TrailToolMode.New ? NewTrailTool.ToolId : _mode == TrailToolMode.Edit ? EditTrailTool.ToolId : RemoveTrailTool.ToolId;
        public string Name => _mode == TrailToolMode.New ? "New trail" : _mode == TrailToolMode.Edit ? "Edit trail" : "Remove trail";
        public bool HasWork => _mode == TrailToolMode.New ? _strokes.Count > 0 || _painting : (_target != null && _step != Step.Pick) || _session?.Changed == true;

        public void Arm(ToolContext context)
        {
            _ctx = context;
            _ctx.Earthwork?.Start();   // the ground's session, if this area hasn't one yet (task 08)
            _feet = _lastFeet;
            _graded = false;           // GR-14: grading only when the player chooses it
            _posted = null;            // TD-07: nothing preselected
            var w = context.Window;
            if (_mode == TrailToolMode.New)
            {
                _name = NextName(context.History.Document);
                w.SetName(_name);
                w.SetRenamable(Rename);   // sections finding 3: the name is renamed by clicking it (or F2)
                AddBrushAndGrading(w);
                w.AddNote("kind", "Run · trees cleared", "TR-06: Glades and Zones, and Thin or no clearing, come later");
                w.AddStrip(_strip = new TrailProfileStrip());
                w.SetSteps(NewSteps);
                SetFeet(_feet);
                Go(Step.Paint);
                return;
            }
            w.SetName(null);
            if (_mode == TrailToolMode.Edit)
            {
                AddBrushAndGrading(w);
                var change = w.AddButtons("edit", new[] { "Repaint", "Move ends" }, EditAction,
                    new[] { "TF-07: the trail's strokes open in Paint", "TF-07: click a new head, then a new tail" });
                AddSectionsControls(w);   // NT25: Edit sections (P3-10 B2)
                _editButtons = new[] { change[0], change[1] };
                w.AddStrip(_strip = new TrailProfileStrip());
                w.SetSteps(EditSteps);
                SetFeet(_feet);
            }
            else w.SetSteps(RemoveSteps);
            Go(Step.Pick);
        }

        void AddBrushAndGrading(ToolWindow w)
        {
            _setWidth = w.AddSlider("brush", "Brush", MinFeet, MaxFeet, StepFeet, _feet, SetFeet, "TR-01: 25–400 ft, in 5 ft steps; one trail can mix widths");
            _grading = w.AddCheck("grading", "Grading", "Graded", false, SetGraded, GradingTip);
            _setPosted = w.AddSwitch("posted", "Posted", PostedSigns, -1, i => SetPosted((SlopeBands.Band)i), PostedTip);
        }

        static readonly string[] PostedSigns = { "●", "■", "◆", "◆◆" };

        const string PostedTip = "TD-07: the sign guests read, your call: ● Easiest, ■ More difficult, ◆ Most difficult, ◆◆ Experts only. " +
                                 "Post one before you break ground; a regrade never changes it";

        void ShowPosted(SlopeBands.Band? posted)
        {
            _posted = posted;
            _setPosted?.Invoke(posted.HasValue ? (int)posted.Value : -1);
        }

        void SetPosted(SlopeBands.Band band)
        {
            if (_posted == band) return;
            ShowPosted(band);
            if (_mode == TrailToolMode.Edit && _target != null && _step == Step.Pick) { Go(Step.Review); return; }
            if (_step == Step.Review) { BuildReview(); _ctx.Window.ShowReview(_review); }
        }

        /// <summary>A posted sign as the player reads it ("■ More difficult"); "not posted" for none.</summary>
        public static string Posted(SlopeBands.Band? posted) =>
            posted.HasValue ? $"{Symbol(posted.Value)} {SlopeBands.Names[(int)posted.Value]}" : "not posted";

        /// <summary>
        /// The dev switch's line (R6): the game's own rating against the sign, e.g. "◆ Most difficult, 47% (easier on the
        /// sign than it skis)".
        /// </summary>
        public static string GameRates(double percent, SlopeBands.Band? posted)
        {
            if (double.IsNaN(percent)) return "—";
            string s = Rating(percent);
            if (!posted.HasValue) return s;
            var band = SlopeBands.Of(percent);
            return band == posted.Value ? s + " (as posted)" : s + (posted.Value < band ? " (easier on the sign than it skis)" : " (harder on the sign than it skis)");
        }

        const string GradingTip = "TR-06, GR-14: unticked keeps the ground and clears the trees; Graded benches the trail level across. NT47: permanent once built";

        // NT47: a built graded trail stays graded, so its box is ticked and locked.
        void LockGrading(bool locked)
        {
            if (_grading.Box == null) return;
            _grading.Box.SetEnabled(!locked);
            _grading.Box.tooltip = locked ? "Grading is permanent once built (NT47)" : GradingTip;
        }

        static string NextName(DesignDocument doc) => "Run " + (doc.Trails.Count + 1);

        // The name clicked and typed (sections finding 3). New trail keeps it for its Break ground; Edit trail renames the
        // picked trail at once, one undo step: a shaped trail as a trail (NT43), a run's own trail as the run.
        string Rename(string name)
        {
            string trimmed = name?.Trim();
            if (string.IsNullOrEmpty(trimmed)) return "A trail needs a name.";
            if (DesignRules.NameProblem(trimmed) is string problem) return problem;
            if (_mode == TrailToolMode.New) { _name = trimmed; return null; }
            if (_target == null || _session != null) return "Pick a trail first.";
            if (trimmed == _name) return null;
            var r = RenamePicked(trimmed);
            if (r == null || !r.Accepted) return r?.Reason ?? "Can't rename it now.";
            _name = trimmed;
            _ctx.Notice?.Invoke(trimmed + ": renamed");
            if (_ctx.History.Document.FindTrail(_target.Id) is Trail now) _target = now;
            _ctx.Window.SetName(trimmed);
            if (_step == Step.Pick) PickStatus();
            return null;
        }

        void SetFeet(int feet)
        {
            _feet = _lastFeet = Mathf.Clamp(feet, MinFeet, MaxFeet);
            _setWidth?.Invoke(_feet, ToolFormat.Feet(_feet));
        }

        void SetGraded(bool graded)
        {
            if (_graded == graded) return;
            if (!graded && _target != null && _target.Stage == WorkStage.Built && _target.Settings.Grading == TrailGrading.Graded) return;   // NT47
            _graded = graded;
            _grading.Set?.Invoke(graded);
            if (_mode == TrailToolMode.Edit && _target != null && _step == Step.Pick) { Go(Step.Review); return; }
            if (_step != Step.Paint && _hasHead && _hasTail) Analyse();
        }

        // Edit's buttons (TF-07): Repaint, Move ends; the name renames by a click on it (sections finding 3); Edit sections
        // is its own row (TrailTool.Sections).
        void EditAction(int i)
        {
            if (_target == null) return;
            switch (i)
            {
                case 0: Go(Step.Paint); break;
                case 1: _hasHead = _hasTail = false; Go(Step.Ends); break;
            }
        }

        int WindowStep => _mode == TrailToolMode.New ? (int)_step - 1 : _mode == TrailToolMode.Remove ? (_step == Step.Pick ? 0 : 1) : (int)_step;

        void Go(Step step)
        {
            _step = step;
            var w = _ctx.Window;
            w.SetStep(WindowStep);
            if (_mode == TrailToolMode.Edit) SetSectionsButton();
            bool painting = step == Step.Paint;
            _ctx.Claim(GameAction.BrushNarrower, painting);
            _ctx.Claim(GameAction.BrushWider, painting);
            _ctx.ClaimBrushWheel(painting);
            _ctx.Claim(GameAction.UndoStroke, painting);
            _ctx.Claim(GameAction.Erase, painting);
            w.SetGoLabel(_mode == TrailToolMode.Remove ? (_target != null ? "Remove " + _target.Name : "Remove")
                : _mode == TrailToolMode.Edit && _target?.Stage == WorkStage.Built ? "Apply" : null);
            switch (step)
            {
                case Step.Pick:
                    DropAnalysis();
                    w.SetKeys();
                    w.ShowReview(null);
                    w.SetCommit(false, false);
                    w.SetNext(false, false);
                    PickStatus();
                    break;
                case Step.Paint:
                    _hasHead = _hasTail = false;
                    DropAnalysis();
                    w.SetKeys((GameAction.BrushNarrower, ""), (GameAction.BrushWider, "width (or Ctrl + wheel)"), (GameAction.Erase, "erases"), (GameAction.UndoStroke, "undoes a stroke"));
                    w.ShowReview(null);
                    w.SetCommit(false, false);
                    // Repaint shows the trail's own clearing as paint at once (the pick cleared it, finding 1).
                    if (_raster != null && !_analysing) ShowPaint();
                    else if (HasPaint && !_analysing) Restroke();
                    PaintStatus();
                    break;
                case Step.Ends:
                    _ctx.Preview.Hide(0);   // the brush ring belongs to painting
                    w.SetKeys((GameAction.ToolNext, "review"));
                    w.ShowReview(null);
                    w.SetCommit(false, false);
                    EndsStatus();
                    break;
                case Step.Review:
                    w.SetHint(null);
                    w.SetMessage(null);
                    w.SetKeys();   // Break ground shows its own key
                    w.SetNext(false, false);
                    if (_mode != TrailToolMode.New && (_analysis == null || _wantAnalysis || _analysing)) Analyse();
                    BuildReview();
                    w.ShowReview(_review);
                    break;
            }
            DrawEnds();
            if (step != Step.Pick && _mode != TrailToolMode.New) DrawTarget();
            else if (step == Step.Pick) { _ctx.Paint?.Clear(); DrawLit(PickedLit(), true); }
        }

        void PickStatus()
        {
            var w = _ctx.Window;
            bool edit = _mode == TrailToolMode.Edit;
            if (_target == null)
            {
                LockGrading(false);
                w.SetHint(edit ? "Click a trail to edit it." : "Click the trail to remove.");
                w.SetMessage(null);
                SetEditButtons(false);
                return;
            }
            string facts = Facts(_target);
            w.SetHint(edit ? $"{facts}{TrailFacts()} Change its posted sign above, or regrade or repaint it. Grading runs again only where something changes."
                           : facts);
            w.SetMessage(null);
            SetEditButtons(true);
        }

        void SetEditButtons(bool on)
        {
            if (_editButtons == null) return;
            _editButtons[0].SetEnabled(on);
            _editButtons[1].SetEnabled(on);
            if (_mode == TrailToolMode.Edit) _ctx.Window.SetRenamable(on && _session == null ? Rename : null);
            SetSectionsButton();
        }

        // A built trail's card line (TF-08): length, vertical and rating, from its last grade; its profile in the strip.
        string Facts(Trail t)
        {
            var build = _ctx.Earthwork?.Earthwork?.DetailOf(t.Id.Value) as TrailBuild;
            var heights = _ctx.Earthwork?.Heights;
            if (build?.Grade == null || heights == null) return $"{t.Name}.";
            var r = TrailRating.Rate(heights, build.Footprint, build.Grade);
            _strip?.Show(build.Grade, r);
            var posted = _trail != null ? _trail.Posted : t.Posted;
            string game = TrueRating.Shown ? $" Game rates {t.Name} {GameRates(r.ValuePercent, posted)}." : "";   // R6
            return $"{t.Name}: posted {Posted(posted)}, {ToolFormat.Length(build.Grade.LengthMetres)}, {ToolFormat.Length(System.Math.Abs(r.DropMetres))} vertical.{game}";
        }

        void PaintStatus()
        {
            var w = _ctx.Window;
            if (_raster == null || _raster.Cells == 0)
            {
                w.SetHint(_strokes.Count == 0
                    ? "Drag on the mountain to paint the trail. Paint wider or narrower stretches as you go; leave holes for islands of trees."
                    : "Working out the area…");
                w.SetMessage(null);
                w.SetNext(true, false);
                return;
            }
            string rating = double.IsNaN(_estimate) || !TrueRating.Shown ? "" : $" Game estimates {Rating(_estimate)} (TD-06).";   // R6
            w.SetHint($"Area {ToolFormat.Area(_raster.AreaSquareMetres)}.{rating} Keep painting, or go on to the head and tail.");
            int extra = _raster.Patches - 1;
            w.SetMessage(extra > 0 ? $"{extra} separate patch{(extra > 1 ? "es" : "")}: join or erase {(extra > 1 ? "them" : "it")}" : null);
            w.SetNext(true, !_analysing && extra == 0);
        }

        /// <summary>A rating as the player reads it: symbol, name and grade ("■ More difficult, 32%").</summary>
        public static string Rating(double percent)
        {
            var band = SlopeBands.Of(percent);
            return $"{Symbol(band)} {SlopeBands.Names[(int)band]}, {System.Math.Round(percent):0}%";
        }

        public static string Symbol(SlopeBands.Band band) =>
            band == SlopeBands.Band.Green ? "●" : band == SlopeBands.Band.Blue ? "■" : band == SlopeBands.Band.Black ? "◆" : "◆◆";

        void EndsStatus()
        {
            var w = _ctx.Window;
            bool ready = _ctx.Earthwork == null || _ctx.Earthwork.Ready;
            w.SetHint(!_hasHead ? "Click the head, where the trail starts at the top. Ends within 30 ft of a lift's top or bottom, or of another trail, join it."
                : !_hasTail ? "Now click the tail, where it ends at the bottom."
                : !ready ? "Preparing the ground…"
                : _analysing || _wantAnalysis ? "Working out the centreline, grading and rating…"
                : _analysis?.Problem ?? "Review it, or move an end: Esc takes it back.");
            w.SetNext(true, NextReady);
        }

        bool NextReady => _hasHead && _hasTail && !_analysing && !_wantAnalysis && (_ctx.Earthwork == null || _analysis != null);

        public void Tick(in ToolInput input)
        {
            if ((_mode == TrailToolMode.Edit && (_step == Step.Pick || _session != null)) || _mode == TrailToolMode.Remove) TickSections();
            if (_session != null) { TickSession(input); return; }
            if (_wantAnalysis && !_analysing) Analyse();
            if (_step == Step.Pick) TickPick(input);
            else if (_step == Step.Paint) TickPaint(input);
            else if (_step == Step.Ends) TickEnds(input);
        }

        // ---------- Pick (Edit, Remove) ----------

        /// <summary>The trail under a design point: the first, in ID order, whose painted footprint holds it.</summary>
        Trail TrailAt(PointMm p)
        {
            var site = Site;
            foreach (var t in _ctx.History.Document.Trails)
            {
                if (!_picks.TryGetValue(t.Id, out var e) || !ReferenceEquals(e.trail, t))
                    _picks[t.Id] = e = (t, TrailFootprint.Build(t.Shape, site.Lattice, site.OriginX, site.OriginY));
                if (e.fp.Contains(p)) return t;
            }
            return null;
        }

        void TickPick(in ToolInput input)
        {
            if (!input.HasGround) return;
            var t = TrailAt(input.Point);
            _hover = t;
            // Finding 1: the hover lights the trail a click picks (Remove: the run it removes), else the picked one.
            var lit = t != null ? LitAt(t, DesignFrame.ToLocal(input.Point)) : PickedLit();
            if (!ReferenceEquals(lit, _litSegs)) DrawLit(lit);
            if (input.Click && t != null) { _pickedAt = input.Point; Select(t); }
            if (input.Pressed(ToolKeys.Delete) && _mode == TrailToolMode.Remove && _target != null) Go(Step.Review);
        }

        void Select(Trail t)
        {
            _target = t;
            _name = t.Name;
            _ctx.Window.SetName(t.Name);
            _graded = t.Settings.Grading == TrailGrading.Graded;
            _grading.Set?.Invoke(_graded);
            LockGrading(_graded && t.Stage == WorkStage.Built);
            ShowPosted(t.Posted);   // the run's own sign until its trail is worked out (TrailFromPick shows a shaped trail's)
            _base = t.Shape;
            _strokes.Clear();
            if (t.HasEnds)
            {
                _head = SnapHit.None(t.Head.Value);
                _tail = SnapHit.None(t.Tail.Value);
                _hasHead = _hasTail = true;
                _headZ = _ctx.HeightAt(DesignFrame.ToLocal(_head.At));
                _tailZ = _ctx.HeightAt(DesignFrame.ToLocal(_tail.At));
            }
            _analysis = null;
            Restroke();
            if (_mode != TrailToolMode.New) TrailFromPick();   // BB36: Remove takes the shaped trail picked, as Edit edits it
            DrawLit(PickedLit());
            if (_mode == TrailToolMode.Remove) Go(Step.Review);
            else PickStatus();
        }

        // ---------- Paint ----------

        void TickPaint(in ToolInput input)
        {
            if (input.Pressed(ToolKeys.BrushNarrower)) SetFeet(_feet - StepFeet);
            if (input.Pressed(ToolKeys.BrushWider)) SetFeet(_feet + StepFeet);
            if (input.BrushNotches != 0) SetFeet(_feet + input.BrushNotches * StepFeet);   // Ctrl + wheel (BB19)
            if (input.Pressed(ToolKeys.UndoStroke) && !_painting && _strokes.Count > 0)
            {
                _strokes.RemoveAt(_strokes.Count - 1);
                Restroke();
            }
            if (input.Pressed(ToolKeys.Next) && !_painting && _raster != null && _raster.Patches == 1 && !_analysing)
            {
                Go(Step.Ends);
                return;
            }

            var preview = _ctx.Preview;
            var paint = _ctx.Paint;
            float radius = DesignUnits.FeetToMm(_feet) / 2000f;
            AlignPaint();
            if (input.HasGround)
            {
                var at = DesignFrame.ToLocal(input.Point);   // the point as the stroke stores it, so the paint is the footprint's
                bool inside = _ctx.InCore(at);
                bool rubbing = _painting ? _liveErase : input.Erase && HasPaint;
                // The brush on the ground: the paint shader draws it (a soft disc in a crisp ring, red to rub out); the
                // preview's ring only without a paint map (tests).
                if (paint != null) { paint.Cursor(at, radius, rubbing || !inside, true); preview.Hide(0); }
                else preview.Ring(0, at, radius, !inside ? PreviewInk.Bad : rubbing ? PreviewInk.Bad : PreviewInk.Brush);
                if (input.Click && inside && !_painting)
                {
                    // A new trail starts with paint, so its very first stroke can't erase; an edit can rub out its own.
                    _painting = true;
                    _liveErase = input.Erase && HasPaint;
                    _live.Clear();
                    _live.Add(input.Point);
                    _lastXz = at;
                    _pointerXz = at;   // the stroke's own start: a dab (a click with no drag) stays a dab
                    _pointerMm = input.Point;
                    paint?.Stamp(at, at, radius, _liveErase);   // the brush paints where it lands
                }
                else if (_painting && input.Drag && inside)
                {
                    // The owner's report (2026-10-20, "laggy"): the brush painted only every half radius. Now the stroke keeps
                    // a point every quarter brush (1 m at least) and the paint is stamped on every frame, the stored stretch
                    // by stretch (the very capsules the footprint paints) and a tail out to the pointer, so the paint is under
                    // the brush at once and nothing changes when the stroke ends.
                    if (Vector2.Distance(at, _lastXz) >= Mathf.Max(1f, radius / 4))
                    {
                        paint?.Stamp(_lastXz, at, radius, _liveErase);
                        _live.Add(input.Point);
                        _lastXz = at;
                    }
                    else paint?.Stamp(_lastXz, at, radius, _liveErase);
                    _pointerXz = at;
                    _pointerMm = input.Point;
                    if (paint == null) DrawStroke(1, _live, _feet, _liveErase);
                }
            }
            else
            {
                preview.Hide(0);
                paint?.Cursor(Vector2.zero, 0, false, false);
            }

            if (_painting && (input.Release || !input.Drag))
            {
                _painting = false;
                // The tail the brush painted out to the pointer is part of the stroke.
                if (_live.Count > 0 && Vector2.Distance(_pointerXz, _lastXz) > 0.05f && !_pointerMm.Equals(_live[_live.Count - 1])) _live.Add(_pointerMm);
                _strokes.Add(new Stroke(DesignUnits.FeetToMm(_feet), _liveErase, _live.ToArray()));
                _live.Clear();
                Restroke();
            }
        }

        Vector2 _pointerXz;
        PointMm _pointerMm;
        (double west, double north, double ox, double oy) _paintSite = (double.NaN, 0, 0, 0);

        // The paint's cells are the lattice's: (re)align when the design's site is known, and show the strokes again.
        void AlignPaint()
        {
            var paint = _ctx.Paint;
            if (paint == null || _ctx.Earthwork?.Earthwork == null) return;
            var site = Site;
            var key = (site.Lattice.West, site.Lattice.North, site.OriginX, site.OriginY);
            if (key.Equals(_paintSite)) return;
            _paintSite = key;
            paint.Align(site.Lattice, site.OriginX, site.OriginY);
            if (HasPaint && !_painting) Restroke();
        }

        /// <summary>Something to show or rub out: a stroke painted, or the picked trail's own clearing.</summary>
        bool HasPaint => _strokes.Count > 0 || _base != null;

        EarthworkSite Site => _ctx.Earthwork?.Earthwork?.Site ?? new EarthworkSite(new EditLattice(0, 0), 0, 0);

        /// <summary>The trail-map colours of the difficulty bands (TD-03), for style C's paint.</summary>
        static Color BandTint(SlopeBands.Band band) => band switch
        {
            SlopeBands.Band.Green => new Color(0.20f, 0.62f, 0.30f),
            SlopeBands.Band.Blue => new Color(0.18f, 0.42f, 0.82f),
            _ => new Color(0.22f, 0.24f, 0.30f),   // black runs: a dark slate that still reads as paint
        };

        // Works out the clearing and its footprint again (after a stroke, an undo, or a step back): the strokes painted onto
        // the picked trail's shape, off the main thread.
        void Restroke()
        {
            var preview = _ctx.Preview;
            preview.Hide(1);
            preview.Hide(2);
            DrawStrokes();
            _raster = null;
            _shape = null;
            _estimate = double.NaN;
            if (!HasPaint) { _analysing = false; _ctx.Paint?.Clear(); PaintStatus(); return; }
            _analysing = true;
            if (_step == Step.Paint) PaintStatus();
            var baseShape = _base;
            var strokes = _strokes.ToArray();
            var site = Site;
            var heights = _ctx.Earthwork != null && _ctx.Earthwork.Ready ? _ctx.Earthwork.Heights : null;
            _ctx.Analyse(() =>
            {
                var shape = TrailShape.FromStrokes(baseShape, strokes);
                var p = new Paint { Shape = shape, Footprint = TrailFootprint.Build(shape, site.Lattice, site.OriginX, site.OriginY) };
                if (heights != null) p.Estimate = TrailRating.Estimate(heights, p.Footprint);
                return p;
            }, p =>
            {
                _raster = p.Footprint;
                _shape = p.Shape;
                // Its outline, which the commands and the save send, worked out off the main thread ahead of a commit.
                var shape = p.Shape;
                System.Threading.Tasks.Task.Run(() => shape.Rings);
                _estimate = p.Estimate;
                _analysing = false;
                // The painted ground, exactly as the trail will store it: a patch apart red (TF-02). Style C tints it with
                // the live estimate's difficulty (TD-06). Not while a new stroke is painting: the redraw replays only the
                // finished strokes and would wipe the live one's paint (findings 2026-10-20, #3); its own let-go redraws.
                if (_mode != TrailToolMode.Remove && !_painting) ShowPaint();
                if (_step == Step.Paint) PaintStatus();
            });
        }

        // The painted ground, exactly as the trail will store it; not while picking, where the pick lights the trail
        // itself rather than the run's paint (finding 1).
        void ShowPaint()
        {
            if (_step == Step.Pick || _raster == null) { if (_step == Step.Pick) _ctx.Paint?.Clear(); return; }
            _ctx.Paint?.Redraw(_base, _strokes, _raster);
            if (!double.IsNaN(_estimate) && TrueRating.Shown) _ctx.Paint?.Tint(BandTint(SlopeBands.Of(_estimate)));   // R6
        }

        void DrawStrokes()
        {
            ClearLit();
            int slot = StrokeSlots;
            if (_ctx.Paint != null || _mode == TrailToolMode.Remove)
            {
                // The paint on the ground shows the strokes (TrailPaintMap): no edge lines.
                for (int k = slot; k < RedSlots; k++) _ctx.Preview.Hide(k);
                return;
            }
            foreach (var s in _strokes)
            {
                if (slot + 1 >= RedSlots) break;
                DrawStroke(slot, s.Points, s.WidthMm / DesignUnits.FiveFeetMm * 5, s.Erase);
                slot += 2;
            }
            for (int k = slot; k < RedSlots; k++) _ctx.Preview.Hide(k);
        }

        void DrawTarget()
        {
            if (_mode == TrailToolMode.Remove) { DrawLit(PickedLit()); return; }   // the run it removes, along its centreline
            DrawStrokes();
            if (!_painting && !_analysing) ShowPaint();
        }

        // The clearing as the trail will store it: worked out by Restroke, or the picked trail's own while nothing is painted.
        TrailShape Shape() => _shape ?? (_strokes.Count == 0 ? _base : TrailShape.FromStrokes(_base, _strokes));

        // A stroke drawn as its two edges, half the brush either side of its path (the mockup's dashed edge).
        void DrawStroke(int slot, IReadOnlyList<PointMm> points, int feet, bool erase)
        {
            int n = points.Count;
            if (_left.Length < n) { _left = new Vector2[n * 2]; _right = new Vector2[n * 2]; }
            float r = DesignUnits.FeetToMm(feet) / 2000f;
            DesignFrame.Edges(points, r, _left, _right);
            var ink = erase ? PreviewInk.Bad : PreviewInk.Paint;
            if (n == 1)
            {
                _ctx.Preview.Ring(slot, DesignFrame.ToLocal(points[0]), r, ink);
                _ctx.Preview.Hide(slot + 1);
                return;
            }
            _ctx.Preview.Line(slot, _left, n, ink);
            _ctx.Preview.Line(slot + 1, _right, n, ink);
        }

        // ---------- Head and tail ----------

        void TickEnds(in ToolInput input)
        {
            var preview = _ctx.Preview;
            if (input.Pressed(ToolKeys.Next) && NextReady) { Go(Step.Review); return; }
            if (_hasTail && !_analysing && !_wantAnalysis) EndsStatus();   // the ground may have become ready
            if (!input.HasGround) { preview.Hide(4); return; }
            var snap = _ctx.Snap(input.Point, SnapTargets.All, _target?.Id.Value ?? 0);
            var at = DesignFrame.ToLocal(snap.At);
            bool onTrail = snap.Snapped || (_raster != null && _raster.Contains(input.Point));
            if (snap.Snapped) preview.Ring(4, at, _ctx.SnapReachMm / 1000f, PreviewInk.Snap);
            else preview.Hide(4);
            if (!input.Click) return;
            if (!onTrail)
            {
                _ctx.Window.SetMessage("Click on the painted trail, or on a lift's end or another trail");
                return;
            }
            _ctx.Window.SetMessage(null);
            float z = _ctx.HeightAt(at);
            if (!_hasHead || _hasTail)
            {
                _head = snap; _headZ = z; _hasHead = true; _hasTail = false;
                DropAnalysis();
            }
            else
            {
                if (snap.At == _head.At) { _ctx.Window.SetMessage("The head and tail can't be the same point"); return; }
                _tail = snap; _tailZ = z; _hasTail = true;
                Analyse();
            }
            EndsStatus();
            DrawEnds();
        }

        /// <summary>
        /// The command the window commits. <paramref name="whatIf"/> is for the analysis and the network check, which build
        /// the trail before it's posted: an unposted one stands in as ■ there, never in the design (TD-07).
        /// </summary>
        DesignCommand Command(long revision, WorkStage stage, bool whatIf = false)
        {
            var settings = _graded ? TrailSettings.GradedRun : TrailSettings.NaturalRun;
            var posted = _posted ?? (whatIf ? SlopeBands.Band.Blue : (SlopeBands.Band?)null);
            switch (_mode)
            {
                case TrailToolMode.New: return new AddTrail(revision, _name, settings, Shape(), _head.At, _tail.At, stage, posted);
                case TrailToolMode.Edit:
                    // A shaped trail's name is the trail's (NT43): the run keeps its own. So is its sign (TD-07).
                    return new EditTrail(revision, _target.Id, _trail?.Line != null ? _target.Name : _name, Shape(), _head.At, _tail.At, settings,
                                         stage == WorkStage.Built || _target.Stage == WorkStage.Built ? WorkStage.Built : WorkStage.Plan,
                                         posted, _trail?.Line?.Id);
                default: return RemoveCommand(revision);
            }
        }

        string _removeProblem;

        // BB36 (owner, 2026-12-09): Remove takes out the shaped trail picked, its stretches of the runs and nothing else.
        // Without worked-out sections (no ground session: unit tests), the run goes whole as before.
        DesignCommand RemoveCommand(long revision)
        {
            _removeProblem = null;
            var geo = _geo;
            if (_trail == null || _resolved == null || geo == null || _resolved.Doc != _ctx.History.Document)
                return _ctx.Earthwork == null ? new DeleteTrail(revision, _target.Id) : null;
            var cmd = TrailStretchCut.Remove(revision, _resolved.Doc, _trail, _resolved.Sections, geo, Site, out _removeProblem);
            return cmd;
        }

        /// <summary>
        /// The whole trail against the design's earthwork, off the main thread (CF-02): what Break ground (or Apply, or
        /// Remove) would build, with every built trail and lift it touches folded in order (TL3).
        /// </summary>
        void Analyse()
        {
            DropAnalysis();
            var host = _ctx.Earthwork;
            if (host == null) { EndsStatus(); return; }   // no ground session (unit tests): ends only
            if (!host.Ready) { _wantAnalysis = true; if (_step == Step.Ends) EndsStatus(); return; }
            _wantAnalysis = false;
            _analysing = true;
            if (_step == Step.Ends) EndsStatus();
            var history = _ctx.History;
            long revision = history.Revision;
            var cmd = Command(revision, WorkStage.Built, whatIf: true);
            if (cmd == null)
            {
                _analysing = false;
                // Remove waits for the trail's sections (they're being worked out), or can't cut its stretch out.
                if (_removeProblem != null) { _analysis = new Analysis { BaseRevision = revision, Problem = _removeProblem }; if (_step == Step.Review) { BuildReview(); _ctx.Window.ShowReview(_review); } }
                else _wantRemove = true;
                return;
            }
            ulong key = _target?.Id.Value ?? 0;
            bool remove = _mode == TrailToolMode.Remove;
            var doc = history.Document;
            var committed = history.Terrain;
            var earthwork = host.Earthwork;
            var heights = host.Heights;
            double interval = host.ContourInterval;
            bool graded = _graded;
            _ctx.Analyse(() =>
            {
                var a = new Analysis { BaseRevision = revision, Graded = graded };
                var after = cmd.Apply(doc);
                if (!after.Accepted) { a.Problem = after.Reason; return a; }
                a.Rebuild = earthwork.Rebuild(after.Document, committed);
                var pending = new EditedHeights(heights.Source, heights.Lattice, a.Rebuild.Edits);
                // The contours on other threads while the rating runs here (CF-09's budget on a 1 km run, TL18).
                var contours = System.Threading.Tasks.Task.Run(() => Contours(heights, pending, a.Rebuild.Changed, interval));
                if (remove) { a.Contours = contours.Result; return a; }
                ulong id = key != 0 ? key : after.Created[0];
                // A change that moves no ground (a rename) regrades nothing: the trail's last grade stands.
                a.Build = (a.Rebuild.DetailOf(id) ?? earthwork.DetailOf(id)) as TrailBuild;
                if (a.Build?.Grade == null) { a.Problem = "No way through the painted area joins the head to the tail."; return a; }
                a.Rating = TrailRating.Rate(pending, a.Build.Footprint, a.Build.Grade);
                a.Contours = contours.Result;
                return a;
            }, a =>
            {
                _analysing = false;
                _analysis = a;
                _ctx.PendingTerrain = a.Problem == null ? a.Rebuild.Edits : null;
                if (a.Contours != null) host.ShowPending(a.Contours);
                DrawAnalysis();
                if (a.Build?.Grade != null && a.Rating != null) _strip?.Show(a.Build.Grade, a.Rating);
                if (_step == Step.Review) { BuildReview(); _ctx.Window.ShowReview(_review); }
                else if (_step == Step.Ends) EndsStatus();
            });
        }

        /// <summary>
        /// The pending contours (CF-08), a tile at a time across threads, joined in tile order: the same segments as one
        /// <see cref="PendingContours.Build"/> over all of them.
        /// </summary>
        public static List<double> Contours(EditedHeights current, EditedHeights pending, IReadOnlyList<EditTileKey> tiles, double interval)
        {
            var parts = new List<double>[tiles.Count];
            System.Threading.Tasks.Parallel.For(0, tiles.Count, k =>
            {
                var part = new List<double>();
                PendingContours.Build(current, pending, new[] { tiles[k] }, interval, part);
                parts[k] = part;
            });
            var all = new List<double>();
            foreach (var part in parts) all.AddRange(part);
            return all;
        }

        void DropAnalysis()
        {
            _analysis = null;
            _strip?.ShowWaiting(_step == Step.Paint || _step == Step.Pick
                ? "Paint the trail, then set its head and tail: the trail shows here from the side."
                : "Click the head, then the tail: the trail shows here from the side.");
            _ctx.PendingTerrain = null;
            _ctx.Earthwork?.ClearPending();
            _ctx.Preview.Hide(CentrelineSlot);
            _ctx.Preview.HideFrom(RedSlots);
        }

        // The centreline dashed white (TF-03) and each stretch too steep to bench in red (GR-07).
        void DrawAnalysis()
        {
            var p = _ctx.Preview;
            p.HideFrom(RedSlots);
            var g = _analysis?.Build?.Grade;
            if (g == null) { p.Hide(CentrelineSlot); return; }
            var site = Site;
            int n = g.Stations.Length / 2;
            if (_line.Length < n) _line = new Vector2[n * 2];
            for (int k = 0; k < n; k++)
                _line[k] = new Vector2((float)(g.Stations[2 * k] - site.OriginX), (float)(g.Stations[2 * k + 1] - site.OriginY));
            p.Line(CentrelineSlot, _line, n, PreviewInk.Line);
            if (!g.IsGraded) return;
            int slot = RedSlots;
            for (int k = 0; k < n;)
            {
                if (g.Benched[k]) { k++; continue; }
                int end = k;
                while (end + 1 < n && !g.Benched[end + 1]) end++;
                int a = System.Math.Max(0, k - 1), b = System.Math.Min(n - 1, end + 1);
                var red = new Vector2[b - a + 1];
                System.Array.Copy(_line, a, red, 0, red.Length);
                p.Line(slot++, red, red.Length, PreviewInk.Bad);
                k = end + 1;
            }
        }

        void DrawEnds()
        {
            var p = _ctx.Preview;
            if (_step == Step.Paint || _step == Step.Pick || !_hasHead) { p.Hide(5); p.Hide(6); p.Hide(7); return; }
            var h = DesignFrame.ToLocal(_head.At);
            p.Dot(5, h, _head.Snapped ? PreviewInk.Snap : PreviewInk.Line);
            if (!_hasTail) { p.Hide(6); p.Hide(7); return; }
            var t = DesignFrame.ToLocal(_tail.At);
            p.Dot(6, t, _tail.Snapped ? PreviewInk.Snap : PreviewInk.Line);
            if (_analysis?.Build?.Grade != null) { p.Hide(7); return; }   // the centreline replaces the straight line
            _pair[0] = h;
            _pair[1] = t;
            p.Line(7, _pair, 2, PreviewInk.Line);
        }

        // ---------- Review ----------

        // Task 4.01: the trail's site works. Its forest is the cells its writes clear that nothing else had cleared: the
        // committed ground's clearing, less this trail's own when it's being edited (its old writes).
        Domain.Costs.SiteWorks SiteWorksOf(TrailBuild build, TrailGrader.Graded g)
        {
            var host = _ctx.Earthwork;
            var committed = host?.Heights;
            if (committed == null) return new Domain.Costs.SiteWorks(g.CutCubicMetres, g.FillCubicMetres, 0);
            var old = _mode == TrailToolMode.Edit && _target != null ? host.Earthwork?.DetailOf(_target.Id.Value) as TrailBuild : null;
            var oldWrites = old?.Writes;
            var edits = committed.Edits;
            double forest = Domain.Costs.SiteWorks.NewForest(build.Writes ?? g.Writes,
                (c, r) => edits.IsClearedAt(c, r) && (oldWrites == null || !oldWrites.Clears(c, r)), committed.Lattice, host.Trees);
            return new Domain.Costs.SiteWorks(g.CutCubicMetres, g.FillCubicMetres, forest);
        }

        void BuildReview()
        {
            _review.Clear();
            var a = _analysis;
            if (_mode == TrailToolMode.Remove)
            {
                // BB36: built ground and cleared trees are permanent once the game is saved; work since then still rolls back.
                _review.Add("Trail", _trail?.Name ?? _target?.Name ?? "—")
                    .Add("Ground and trees", _target?.Stage == WorkStage.Built ? "stay as built if saved; work since your last save goes back" : "unchanged: it's only a plan", "CL-07, TF-07, BB36")
                    .Add("Undo", "Ctrl+Z brings it back", "CF-05");
                if (a?.Problem != null) _review.Warn(a.Problem, null, blocks: true);
                _review.Ready(a != null && a.Problem == null && !_analysing || _ctx.Earthwork == null, false);
                return;
            }
            var g = a?.Build?.Grade;
            if (g == null)
            {
                // No ground session (unit tests), or the analysis isn't in: the straight head to tail.
                float run = Vector2.Distance(DesignFrame.ToLocal(_head.At), DesignFrame.ToLocal(_tail.At));
                float drop = _headZ - _tailZ;
                _review.Add("Area", _raster != null ? ToolFormat.Area(_raster.AreaSquareMetres) : "—", "TR-02")
                    .Add("Head to tail", ToolFormat.Length(run), "TR-03")
                    .Add("Vertical", ToolFormat.Length(Mathf.Abs(drop)))
                    .Reserved("Network", "NW-12: No lift serves this, Leads nowhere (task 10)", ReviewModel.NetworkSlot);
                if (a?.Problem != null) _review.Warn(a.Problem, "TR-03", blocks: true);
                if (drop < 0) _review.Warn("The head is lower than the tail: the trail runs uphill", "TR-03");
                if (!_posted.HasValue && (_mode == TrailToolMode.New || _target?.Stage == WorkStage.Built || _trail?.Built == true))
                    _review.Warn("Pick its posted rating", "TD-07: a trail is posted before it's built", blocks: true);
                bool ready = _ctx.Earthwork == null || (a != null && a.Problem == null);
                _review.Ready(ready, ready && PlanAllowed);
                return;
            }
            var r = a.Rating;
            _review.Add("Posted", _posted.HasValue ? Posted(_posted) : "— pick one above", "TD-07: your sign, the one guests read");
            // R6: the game's own rating only with the dev switch; its steepest 150 ft would give it away.
            if (TrueRating.Shown) _review.Add("Game rates it", GameRates(r.ValuePercent, _posted), "TD-01 v2, TD-02 v2, TD-03 (-truerating)");
            _review.Add("Length", ToolFormat.Length(g.LengthMetres), "TR-03: along the centreline")
                .Add("Vertical", ToolFormat.Length(System.Math.Abs(r.DropMetres)))
                .Add("Average grade", $"{System.Math.Round(r.MeanPercent):0}%", "TD-02: the length-weighted mean")
                .Add("Area", ToolFormat.Area(a.Build.Footprint.AreaSquareMetres), "TR-02");
            if (a.Graded)
            {
                double cut = g.CutCubicMetres, fill = g.FillCubicMetres;
                _review.Add("Cut · fill", $"{ToolFormat.Volume(cut)} · {ToolFormat.Volume(fill)}", "GR-08")
                    .Add("Balance", ToolFormat.Volume(cut - fill, signed: true), "GR-08: cut − fill");
                if (g.UngradedStations > 0) _review.Add("Ungraded", ToolFormat.Length(g.UngradedMetres), "GR-07: too steep to bench, kept natural");
            }
            else _review.Add("Grading", "natural, none", "TF-06, GR-14");
            var works = SiteWorksOf(a.Build, g);
            _review.Add("Trees cleared", ToolFormat.Area(works.ForestSquareMetres), "CL-01, CL-02: the forest it clears, the ragged edge keeping some at the treeline")
                .Add("Cost", LiftCostSummary.Trail(works, a.Graded), LiftCostSummary.TrailRule(works, a.Graded))
                .Reserved("Network", "NW-12: No lift serves this, Leads nowhere", ReviewModel.NetworkSlot);
            // NW-04: the trail as if built, in the network of everything else (task P3-10); warnings never block.
            NetworkCheck.Fill(_review, NetworkCheck.Warnings(_ctx.History.Document, Command(_ctx.History.Revision, WorkStage.Built, whatIf: true),
                                                             _mode == TrailToolMode.Edit && _target != null ? _target.Id.Value : 0, _ctx.Earthwork?.Earthwork, _ctx.Earthwork?.Heights?.Source));
            if (a.Graded && g.UngradedStations > 0)
                _review.Warn($"{ToolFormat.Length(g.UngradedMetres)} is too steep to bench and stays natural (red)", "GR-07");
            if (r.DropMetres < 0) _review.Warn("The head is lower than the tail: the trail runs uphill", "TR-03");
            if (g.LengthMetres < 30.48) _review.Warn("A trail is at least 100 ft long", "TR-04", blocks: true);
            if (!_posted.HasValue && (_mode == TrailToolMode.New || _target?.Stage == WorkStage.Built || _trail?.Built == true))
                _review.Warn("Pick its posted rating", "TD-07: a trail is posted before it's built", blocks: true);
            _review.Ready(true, PlanAllowed);
        }

        // Save plan: a new trail or a planned one; a built trail stays built (EditTrail).
        bool PlanAllowed => _mode == TrailToolMode.New || (_mode == TrailToolMode.Edit && _target?.Stage == WorkStage.Plan);

        public ToolBackOut Escape()
        {
            if (_session != null) return SessionEscape();
            switch (_step)
            {
                case Step.Review:
                    if (_mode == TrailToolMode.New) Go(Step.Ends);
                    else if (_mode == TrailToolMode.Remove) { _target = null; Go(Step.Pick); }
                    else Go(Step.Pick);
                    return ToolBackOut.Stepped;
                case Step.Ends:
                    if (_hasTail) { _hasTail = false; DropAnalysis(); }
                    else if (_hasHead) _hasHead = false;
                    else { Go(Step.Paint); return ToolBackOut.Stepped; }
                    EndsStatus();
                    DrawEnds();
                    return ToolBackOut.Stepped;
                case Step.Paint:
                    if (_painting)
                    {
                        _painting = false;
                        _live.Clear();
                        Restroke();
                        return ToolBackOut.Stepped;
                    }
                    if (_mode == TrailToolMode.Edit) { Select(_target); Go(Step.Pick); return ToolBackOut.Stepped; }
                    return ToolBackOut.Close;
                default:
                    if (_target != null) { _target = null; _trail = null; _hover = null; ClearLit(); PickStatus(); return ToolBackOut.Stepped; }
                    return ToolBackOut.Close;
            }
        }

        public DesignCommand Commit(WorkStage stage, long baseRevision)
        {
            if (_step != Step.Review) return null;
            if (_mode != TrailToolMode.New && _target == null) return null;
            return Command(baseRevision, stage);
        }

        public void Committed(CommandResult result)
        {
            if (_analysis?.Rebuild != null && _ctx.History.Terrain == _analysis.Rebuild.Edits) _ctx.Earthwork?.Earthwork?.Accept(_analysis.Rebuild);
            _ctx.Earthwork?.ClearPending();
            _ctx.Preview.HideFrom(0);
            _analysis = null;
            _strokes.Clear();
            _base = _shape = null;
            _raster = null;
            if (_mode == TrailToolMode.New)
            {
                var trail = result.Document.FindTrail(new TrailId(result.Created[0]));
                _ctx.Notice?.Invoke(_name + (trail?.Stage == WorkStage.Built ? ": ground broken" : ": saved as a plan"));
                _name = NextName(result.Document);
                ShowPosted(null);   // the next trail starts unposted (R1)
                _ctx.Window.SetName(_name);
                Go(Step.Paint);
                return;
            }
            _ctx.Notice?.Invoke(_mode == TrailToolMode.Remove ? _target.Name + " removed" : _name + ": changed");
            _target = null;
            _trail = null;
            _hover = null;
            _ctx.Window.SetName(null);
            Go(Step.Pick);
        }

        public void Disarm()
        {
            if (_session != null) { _session = null; ViewCamera.RightButtonClaimed = false; }
            _painting = false;
            _ctx?.Earthwork?.ClearPending();
            _ctx = null;
        }

        /// <summary>Picks Natural or Graded as the window's switch does (tests and captures).</summary>
        public void ChooseGraded(bool graded) => SetGraded(graded);

        /// <summary>Repaint, as its button does (captures).</summary>
        public void RepaintForCapture() => EditAction(0);

        /// <summary>Picks a posted sign as a click on its chip would (captures and tests, TD-07).</summary>
        public void PostForCapture(SlopeBands.Band band) => SetPosted(band);

        /// <summary>Opens the window's name for typing, or puts it back (captures).</summary>
        public void RenameTitleForCapture(bool open) { if (open) _ctx?.Window.BeginRename(); else _ctx?.Window.EndRename(false); }

        /// <summary>Selects a trail as a click on it does (Edit, Remove; tests and captures).</summary>
        public void ChooseTrail(Trail t, PointMm? at = null) { if (_step == Step.Pick && _session == null && t != null) { _pickedAt = at; Select(t); } }

        /// <summary>Edit's buttons by index (0 Repaint, 1 Move ends; tests and captures).</summary>
        public void PressEdit(int i) => EditAction(i);

        // For tests and captures.
        public int CurrentStep => WindowStep;
        public int Strokes => _strokes.Count;
        public int BrushFeet => _feet;
        public TrailFootprint Raster => _raster;
        public bool Analysing => _analysing || _wantAnalysis;
        public bool Graded => _graded;
        public Analysis Result => _analysis;
        public Trail Target => _target;
    }

    /// <summary>Toolbox › Trails › New (TF-01 to TF-05).</summary>
    public sealed class NewTrailTool : TrailTool
    {
        public const string ToolId = "new-trail";
        public NewTrailTool() : base(TrailToolMode.New) { }
    }

    /// <summary>Toolbox › Trails › Edit (TF-07).</summary>
    public sealed class EditTrailTool : TrailTool
    {
        public const string ToolId = "edit-trail";
        public EditTrailTool() : base(TrailToolMode.Edit) { }
    }

    /// <summary>Toolbox › Trails › Remove (TF-07, CL-07).</summary>
    public sealed class RemoveTrailTool : TrailTool
    {
        public const string ToolId = "remove-trail";
        public RemoveTrailTool() : base(TrailToolMode.Remove) { }
    }
}
