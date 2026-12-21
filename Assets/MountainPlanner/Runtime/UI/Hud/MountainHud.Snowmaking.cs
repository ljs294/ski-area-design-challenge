using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.UI.Hud;
using MountainPlanner.UI.Tools;
using UnityEngine.UIElements;

namespace MountainPlanner.UI
{
    /// <summary>
    /// Task 4.16 commit 4 (SM-08 v2): Analysis › Snowmaking, the approved mockup's snowTab (round 3). A summary plate, then
    /// Trails | Water and pumps | Problems. A trail's Make snow, priority and target are set from its row exactly as on
    /// its card (<see cref="TrailSnowmakingChosen"/>: one undo step each); sources and pumps are read here and changed on
    /// their cards. A row under the pointer lights its trail, water or pump on the map; a click opens its card. The app
    /// gives a <see cref="SnowTabModel"/> at the live rate; the tab redraws only when it moves, and never under an open menu.
    /// </summary>
    public sealed partial class MountainHud
    {
        VisualElement _snowTab, _snowTabSub, _snowTabSum, _snowTabBody, _snowTabEmpty, _snowTabDot;
        Label _snowTabLead;
        SnowTabModel _snowTabModel;
        bool _snowTabDirty;
        int _snowTabPage;   // 0 Trails, 1 Water and pumps, 2 Problems
        SnowFilter _snowTabFilter = SnowFilter.All;
        readonly List<ToolDropdown> _snowTabDropdowns = new List<ToolDropdown>();

        /// <summary>A row under the pointer (None, 0 when it leaves): the app lights it on the map.</summary>
        public event Action<SnowRowKind, ulong> SnowmakingHovered;
        /// <summary>A source's or a pump's row clicked: the app opens its card (a trail's card the HUD opens itself).</summary>
        public event Action<SnowRowKind, ulong> SnowmakingChosen;
        /// <summary>A problem's Show me: the app lights its parts and flies there, or opens its source's card.</summary>
        public event Action<SnowTabModel.Problem> SnowmakingShowMe;
        /// <summary>A trail was set from the list: the app builds the model again at once.</summary>
        public event Action SnowmakingRefreshWanted;

        /// <summary>The model last given (tests and captures).</summary>
        public SnowTabModel SnowmakingModel => _snowTabModel;
        /// <summary>The page showing (0 Trails, 1 Water and pumps, 2 Problems); captures and tests set it.</summary>
        public int SnowmakingPage
        {
            get => _snowTabPage;
            set { if (value == _snowTabPage || value < 0 || value > 2) return; _snowTabPage = value; FillSnowmaking(); }
        }

        void WireSnowmaking()
        {
            _snowTab = new VisualElement { name = "snowmaking" };
            _snowTab.AddToClassList("gr");
            _snowTab.AddToClassList("sn");
            _snowTab.AddToClassList("hidden");
            _root.Q("analysis-body").Add(_snowTab);
            _snowTabEmpty = Cell(SnowTabModel.EmptyLine, "sn-empty");
            _snowTabEmpty.name = "snowmaking-empty";
            _snowTab.Add(_snowTabEmpty);
            WireSnowMaps();   // BB123 part 2: the Maps menu at the top of the tab
            _snowTab.Add(_snowMapsRow);
            _snowTabSub = new VisualElement { name = "snowmaking-subtabs" };
            _snowTabSub.AddToClassList("gr-sw");
            _snowTab.Add(_snowTabSub);
            _snowTabLead = new Label { name = "snowmaking-lead" };
            _snowTabLead.AddToClassList("gr-lead");
            _snowTabDot = new VisualElement { name = "snowmaking-problems-dot", pickingMode = PickingMode.Ignore };
            _snowTabDot.AddToClassList("gr-alert");
            _snowTabSum = new VisualElement { name = "snowmaking-summary" };
            _snowTabSum.AddToClassList("gr-plate");
            _snowTabSum.AddToClassList("sn-sum");
            _snowTab.Add(_snowTabSum);
            _snowTabBody = new VisualElement { name = "snowmaking-body" };
            _snowTab.Add(_snowTabBody);
            ShowSnowmakingTab();
        }

        /// <summary>The newest snowmaking (the app calls it at the live rate; the tab redraws only when it differs).</summary>
        public void SetSnowmaking(SnowTabModel m)
        {
            if (!ReferenceEquals(m, _snowTabModel)) { _snowTabModel = m; _snowTabDirty = true; }
            FlushSnowmaking();
        }

        void FlushSnowmaking()
        {
            if (!_snowTabDirty || _snowTab == null) return;
            foreach (var d in _snowTabDropdowns) if (d.Open) return;   // a menu open: after it closes
            _snowTabDirty = false;
            if (_analysisTab == "snow") FillSnowmaking();
        }

        /// <summary>The tab shows on Analysis › Snowmaking.</summary>
        void ShowSnowmakingTab()
        {
            if (_snowTab == null) return;
            bool on = _analysisTab == "snow";
            bool was = !_snowTab.ClassListContains("hidden");
            _snowTab.EnableInClassList("hidden", !on);
            if (on)
            {
                _analysisEmpty.text = "";
                _analysisEmpty.EnableInClassList("hidden", true);
                FillSnowmaking();
            }
            else if (was)
            {
                foreach (var d in _snowTabDropdowns) d.Close();
                SnowmakingHovered?.Invoke(SnowRowKind.None, 0);
            }
            ShowSnowView(on);   // BB123 part 2: the tab's view follows it (Analysis open on this tab)
        }

        // ---------- filling ----------

        void FillSnowmaking()
        {
            if (_snowTab == null) return;
            var m = _snowTabModel ?? new SnowTabModel();
            foreach (var d in _snowTabDropdowns) d.Close();
            _snowTabDropdowns.Clear();
            _snowTabDirty = false;
            _snowTabEmpty.EnableInClassList("hidden", !m.Empty);
            _snowMapsRow?.EnableInClassList("hidden", m.Empty);
            _snowTabSub.EnableInClassList("hidden", m.Empty);
            _snowTabSum.EnableInClassList("hidden", m.Empty);
            _snowTabBody.EnableInClassList("hidden", m.Empty);
            _snowTabSub.Clear();
            _snowTabSum.Clear();
            _snowTabBody.Clear();
            if (m.Empty) return;

            void Page(int p) { _snowTabPage = p; FillSnowmaking(); }
            var sub = Seg("snowmaking-tabs", ("Trails", _snowTabPage == 0, null, () => Page(0)), ("Water and pumps", _snowTabPage == 1, null, () => Page(1)),
                          ("Problems", _snowTabPage == 2, null, () => Page(2)));
            sub.RemoveFromClassList("lift-sched__seg");
            sub.AddToClassList("gr-seg");
            _snowTabSub.Add(sub);
            _snowTabLead.text = m.Lead;
            _snowTabLead.EnableInClassList("gr-warn", m.LeadWarn);
            _snowTabSub.Add(_snowTabLead);
            // the Problems tab's dot (red when a problem stops guns): beside the button, which is measured by its words
            _snowTabDot.EnableInClassList("hidden", !m.ProblemDot);
            _snowTabDot.EnableInClassList("sn-alert--bad", m.ProblemDotBad);
            _snowTabSub.Add(_snowTabDot);
            var last = sub[2];
            void PlaceDot()
            {
                _snowTabDot.style.left = sub.layout.x + last.layout.xMax - 8;
                _snowTabDot.style.top = sub.layout.y + last.layout.y + 3;
            }
            last.RegisterCallback<GeometryChangedEvent>(_ => PlaceDot());
            sub.RegisterCallback<GeometryChangedEvent>(_ => PlaceDot());

            FillSnowSummary(m);
            if (_snowTabPage == 1) FillSnowWater(m);
            else if (_snowTabPage == 2) FillSnowProblems(m);
            else FillSnowTrails(m);
        }

        void FillSnowSummary(SnowTabModel m)
        {
            var l1 = new VisualElement { name = "snowmaking-summary-1" };
            l1.AddToClassList("sn-sum__l1");
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            l1.Add(SnowPair("snowmaking-guns", m.GunsRunning.ToString("N0", inv), " of " + m.Guns.ToString("N0", inv) + " guns making snow"
                + (m.CanRunAtOnce >= 0 ? " · can run about " + m.CanRunAtOnce.ToString("N0", inv) + " at once" : ""), null, true));
            var wb = new VisualElement { name = "snowmaking-wetbulb", tooltip = "The wet bulb decides whether, and how hard, a gun can make snow" };
            wb.AddToClassList("sn-sum__wb");
            wb.Add(Cell("Wet bulb", "sn-sum__t sn-gap-r"));
            wb.Add(Cell(m.WetBulbBase, "sn-sum__b"));
            wb.Add(Cell(" base", "sn-sum__s"));
            wb.Add(Cell("/", "sn-sum__s sn-gap-l sn-gap-r"));
            wb.Add(Cell(m.WetBulbSummit, "sn-sum__b"));
            wb.Add(Cell(" summit", "sn-sum__s"));
            l1.Add(wb);
            _snowTabSum.Add(l1);
            var l2 = new VisualElement { name = "snowmaking-summary-2" };
            l2.AddToClassList("sn-sum__l2");
            l2.Add(SnowPair("snowmaking-flow", "Water flow ", m.WaterFlow, null, false));
            l2.Add(SnowPair("snowmaking-pumping", "Pumping ", m.Pumping, m.PumpingTip.Length > 0 ? m.PumpingTip : "Pump power in use of the power installed", false));
            l2.Add(SnowPair("snowmaking-compressors", "Compressors ", m.Compressors, m.CompressorsTip.Length > 0 ? m.CompressorsTip : "Hill air made of what the compressors can make", false));
            _snowTabSum.Add(l2);
        }

        /// <summary>Two words on a line, one of them strong (the first when <paramref name="firstStrong"/>).</summary>
        static VisualElement SnowPair(string name, string a, string b, string tip, bool firstStrong)
        {
            var box = new VisualElement { name = name, tooltip = tip ?? "" };
            box.AddToClassList("sn-sum__pair");
            box.Add(Cell(a, firstStrong ? "sn-sum__b" : "sn-sum__t"));
            box.Add(Cell(b, firstStrong ? "sn-sum__t sn-gap-l" : "sn-sum__b sn-gap-l"));
            return box;
        }

        // ---------- Trails ----------

        void FillSnowTrails(SnowTabModel m)
        {
            var tools = new VisualElement { name = "snowmaking-tools" };
            tools.AddToClassList("an-tools");
            (string, bool, string, Action) F(SnowFilter f, string word) => ($"{word}  {m.CountFor(f)}", _snowTabFilter == f, null, () => { _snowTabFilter = f; FillSnowmaking(); });
            var filt = Seg("snowmaking-filter", F(SnowFilter.All, "All"), F(SnowFilter.Running, "Making snow"), F(SnowFilter.Waiting, "Waiting"), F(SnowFilter.Off, "Off"));
            filt.RemoveFromClassList("lift-sched__seg");
            filt.AddToClassList("gr-seg");
            filt.AddToClassList("gr-seg--mini");
            tools.Add(filt);
            tools.Add(Cell("By priority", "gr-tools__hint"));
            _snowTabBody.Add(tools);

            var table = new VisualElement { name = "snowmaking-trails" };
            table.AddToClassList("gr-tbl");
            var head = GrRow(true);
            head.Add(Col(Cell("Trail", "gr-head"), 1.25f));
            head.Add(Col(Cell("", "gr-head"), 0, 22));
            head.Add(Col(Cell("Prio", "gr-head"), 0, 40));
            head.Add(Col(Cell("Target", "gr-head"), 0, 62));
            head.Add(Col(Cell("Guns", "gr-head"), 1.5f));
            head.Add(Col(Cell("Depth", "gr-head", true), 0, 50));
            head.Add(Col(Cell("At target", "gr-head sn-pad-l"), 0.75f));
            head.Add(Col(Cell("gpm", "gr-head", true), 0, 46));
            head.Add(Col(Cell("cfm", "gr-head", true), 0, 38));
            table.Add(head);
            // BB109: the rows are kept between fills; only a row that shows something new is built again.
            _snowRows ??= new KeptRows("gr-rows");
            _snowRows.Begin();
            var shown = m.RowsFor(_snowTabFilter);
            foreach (var r in shown)
            {
                var row = r;
                _snowTabDropdowns.AddRange(_snowRows.Row(row.Loose ? ulong.MaxValue : row.Id, SnowRowSig(row), keep => SnowTrailRow(row, keep)));
            }
            _snowRows.End(shown.Count == 0 ? Cell("No trails here.", "gr-cell--lead") : null);
            table.Add(_snowRows.View);
            table.Add(Cell(SnowTabModel.TrailsFoot, "sn-foot"));
            _snowTabBody.Add(table);
        }

        KeptRows _snowRows;

        /// <summary>Everything a trail's row in the tab shows (BB109): the row is built again only when this changes.</summary>
        static string SnowRowSig(SnowTabModel.TrailRow r) =>
            $"{r.Id}|{r.Name}|{r.Symbol}|{r.Loose}|{r.Make}|{r.Priority}|{r.TargetIn}|{r.Guns}|{r.Running}|{(int)r.State}|{(int)r.Lamp}|{r.Now}|{r.NowTail}|{r.MakeTip}|{r.Depth}|{r.Gpm}|{r.Cfm}|{r.AtTargetPercent}";

        VisualElement SnowTrailRow(SnowTabModel.TrailRow r, List<ToolDropdown> keep)
        {
            var row = GrRow(false);
            ulong id = r.Id;
            row.name = r.Loose ? "snowmaking-row-loose" : "snowmaking-row-" + id;
            row.EnableInClassList("gr-row--item", !r.Loose);
            row.EnableInClassList("gr-row--dis", r.State == SnowTrailState.Off);
            var name = Cell(r.Symbol.Length > 0 ? $"{r.Symbol}  {r.Name}" : r.Name, r.Loose ? "gr-cell gr-cell--lead" : "gr-cell");
            row.Add(Col(name, 1.25f));
            if (r.Loose)
            {
                row.Add(Col(new VisualElement(), 0, 22));
                row.Add(Col(new VisualElement(), 0, 40));
                row.Add(Col(new VisualElement(), 0, 62));
            }
            else
            {
                bool make = r.Make;
                string trail = r.Name;
                var chk = new Button(() => ChooseSnowRow(id, !make, null, null, $"{trail}: {(make ? "no snowmaking" : "makes snow again")}; its guns follow (one undo step)"))
                {
                    name = "snowmaking-make-" + id, tooltip = r.MakeTip,
                };
                chk.AddToClassList("gr-chk");
                chk.EnableInClassList("row--on", make);
                var box = new VisualElement { pickingMode = PickingMode.Ignore };
                box.AddToClassList("chk");
                var tick = new VisualElement { pickingMode = PickingMode.Ignore };
                tick.AddToClassList("chk__tick");
                box.Add(tick);
                chk.Add(box);
                row.Add(Col(chk, 0, 22));
                var pri = HudMenu("snowmaking-prio-" + id, true, i => ChooseSnowRow(id, null, (byte)(i + 1), null, null));
                int p = Math.Max(0, Math.Min(4, r.Priority - 1));
                pri.Set(SnowPriorityNames, p, null, (p + 1).ToString());
                pri.Button.tooltip = "Who gets water, air and power first when they run short: 1 first, 5 last";
                pri.Button.EnableInClassList("gr-dd--set", r.Priority != TrailSnowmaking.DefaultPriority);
                keep.Add(pri);
                row.Add(Col(pri.Button, 0, 40));
                var target = HudMenu("snowmaking-target-" + id, true, i => ChooseSnowRow(id, null, null, TrailSnowmaking.Targets[i], null));
                target.Set(TargetNames(), Math.Max(0, Array.IndexOf(TrailSnowmaking.Targets, r.TargetIn)), null, SnowTabModel.TargetShort(r.TargetIn));
                target.Button.tooltip = r.TargetIn == TrailSnowmaking.NoTarget ? "No target: the guns keep making snow whenever they can" : "Its Auto guns stop when the trail is at this depth";
                target.Button.EnableInClassList("gr-dd--set", r.TargetIn != TrailSnowmaking.DefaultTargetIn);
                keep.Add(target);
                row.Add(Col(target.Button, 0, 62));
            }
            var now = new VisualElement { pickingMode = PickingMode.Ignore };
            now.AddToClassList("sn-now");
            if (r.Lamp != SnowLamp.None) now.Add(SnowLampOf(r.Lamp));
            var what = Cell(r.Now, "gr-cell");
            what.EnableInClassList("gr-cell--lead", r.State == SnowTrailState.Off);
            now.Add(what);
            if (r.NowTail.Length > 0) now.Add(Cell(" · " + r.NowTail, "gr-cell gr-cell--nm gr-warn"));
            row.Add(Col(now, 1.5f));
            var depth = Mono(r.Loose ? "" : r.Depth, true);
            if (!r.Loose) { depth.pickingMode = PickingMode.Position; depth.tooltip = "The trail's average snow depth now"; }
            row.Add(Col(depth, 0, 50));
            if (r.AtTargetPercent >= 0) row.Add(Col(SnowBar(r.AtTargetPercent, false, "The share of the trail at its target depth"), 0.75f));
            else { var dash = Mono(r.Loose ? "" : "—", false); dash.AddToClassList("sn-pad-l"); row.Add(Col(dash, 0.75f)); }
            row.Add(Col(Mono(r.Gpm, true), 0, 46));
            row.Add(Col(Mono(r.Cfm, true), 0, 38));
            if (r.Loose) return row;
            SnowRowLinks(row, SnowRowKind.Trail, id);
            return row;
        }

        /// <summary>Hover lights the row's thing on the map; a click (not on one of its buttons) opens its card.</summary>
        void SnowRowLinks(VisualElement row, SnowRowKind kind, ulong id)
        {
            row.RegisterCallback<PointerEnterEvent>(_ => SnowmakingHovered?.Invoke(kind, id));
            row.RegisterCallback<PointerLeaveEvent>(_ => SnowmakingHovered?.Invoke(SnowRowKind.None, 0));
            row.RegisterCallback<ClickEvent>(e =>
            {
                for (var t = e.target as VisualElement; t != null && t != row; t = t.hierarchy.parent) if (t is Button) return;
                ChooseSnowmakingRow(kind, id);
            });
        }

        /// <summary>A row's click: a trail's card from the HUD's own rows, a source's or a pump's from the app.</summary>
        public void ChooseSnowmakingRow(SnowRowKind kind, ulong id)
        {
            if (kind == SnowRowKind.Trail) { if (_trailRows.ContainsKey(id)) OpenTrailCard(id); }
            else if (kind != SnowRowKind.None) SnowmakingChosen?.Invoke(kind, id);
        }

        void ChooseSnowRow(ulong id, bool? make, byte? priority, byte? target, string done)
        {
            string problem = TrailSnowmakingChosen?.Invoke(id, make, priority, target);
            if (problem != null) Toast(problem);
            else if (done != null) Toast(done);
            if (_trailCardId != 0) FillTrailCard();
            SnowmakingRefreshWanted?.Invoke();
        }

        /// <summary>A row's Make snow, as a click on its tick (tests).</summary>
        public void ChooseSnowmakingForTest(ulong id, bool? make, byte? priority, byte? target) => ChooseSnowRow(id, make, priority, target, null);

        static VisualElement SnowLampOf(SnowLamp lamp)
        {
            var l = new VisualElement { pickingMode = PickingMode.Ignore };
            l.AddToClassList("sn-lamp");
            l.AddToClassList(lamp == SnowLamp.Good ? "sn-lamp--good" : lamp == SnowLamp.Warn ? "sn-lamp--warn" : lamp == SnowLamp.Bad ? "sn-lamp--bad" : "sn-lamp--quiet");
            return l;
        }

        /// <summary>A bar and its percent ("62%"); amber when <paramref name="warn"/>.</summary>
        static VisualElement SnowBar(int percent, bool warn, string tip)
        {
            var box = new VisualElement { tooltip = tip ?? "" };
            box.AddToClassList("sn-bar");
            var track = new VisualElement { pickingMode = PickingMode.Ignore };
            track.AddToClassList("sn-bar__track");
            var fill = new VisualElement { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("sn-bar__fill");
            fill.EnableInClassList("sn-bar__fill--warn", warn);
            fill.style.width = UnityEngine.UIElements.Length.Percent(Math.Max(0, Math.Min(100, percent)));
            track.Add(fill);
            box.Add(track);
            var pct = Mono(percent + "%", true);
            pct.AddToClassList("sn-bar__pct");
            box.Add(pct);
            return box;
        }

        // ---------- Water and pumps ----------

        void FillSnowWater(SnowTabModel m)
        {
            _snowTabBody.Add(Cell("Water sources", "sn-hd"));
            var src = new VisualElement { name = "snowmaking-sources" };
            src.AddToClassList("gr-tbl");
            var head = GrRow(true);
            head.Add(Col(Cell("Source", "gr-head"), 1.35f));
            head.Add(Col(Cell("Usable water", "gr-head"), 1.25f));
            head.Add(Col(Cell("Left", "gr-head", true), 0, 92));
            head.Add(Col(Cell("In, gpm", "gr-head", true), 0, 58));
            head.Add(Col(Cell("Out, gpm", "gr-head", true), 0, 58));
            var rt = Cell("Runtime left", "gr-head", true);
            rt.pickingMode = PickingMode.Position;
            rt.tooltip = "How long its usable water lasts at the flow in and out now";
            head.Add(Col(rt, 0, 76));
            src.Add(head);
            if (m.Sources.Count == 0) src.Add(Cell("No pump house draws on a pond, dam or lake yet.", "gr-cell--lead"));
            foreach (var s in m.Sources)
            {
                var row = GrRow(false);
                row.name = "snowmaking-source-" + s.Id;
                row.AddToClassList("gr-row--item");
                row.Add(Col(SnowName(s.Name, s.Kind), 1.35f));
                if (s.UsablePercent >= 0) row.Add(Col(SnowBar(s.UsablePercent, s.Low, s.UsableTip), 1.25f));
                else row.Add(Col(Cell(s.Note, "gr-cell gr-cell--lead"), 1.25f));
                row.Add(Col(Mono(s.Left, true), 0, 92));
                row.Add(Col(Mono(s.In, true), 0, 58));
                row.Add(Col(Mono(s.Out, true), 0, 58));
                var left = Mono(s.Runtime, true);
                left.EnableInClassList("gr-warn", s.Low);
                row.Add(Col(left, 0, 76));
                SnowRowLinks(row, SnowRowKind.Source, s.Id);
                src.Add(row);
            }
            src.Add(Cell(SnowTabModel.SourcesFoot, "sn-foot"));
            _snowTabBody.Add(src);

            _snowTabBody.Add(Cell("Pumps", "sn-hd sn-hd--rule"));
            var pumps = new VisualElement { name = "snowmaking-pumps" };
            pumps.AddToClassList("gr-tbl");
            head = GrRow(true);
            head.Add(Col(Cell("Pump", "gr-head"), 1.75f));
            head.Add(Col(Cell("gpm", "gr-head", true), 0, 50));
            var adds = Cell("Adds", "gr-head", true);
            adds.pickingMode = PickingMode.Position;
            adds.tooltip = "The head the pump adds";
            head.Add(Col(adds, 0, 78));
            var load = Cell("Pump load", "gr-head sn-pad-l");
            load.pickingMode = PickingMode.Position;
            load.tooltip = "Pump power in use of the power installed";
            head.Add(Col(load, 1.05f));
            var air = Cell("Air", "gr-head", true);
            air.pickingMode = PickingMode.Position;
            air.tooltip = "Hill air made of what its compressor can make";
            head.Add(Col(air, 0, 40));
            head.Add(Col(Cell("Status", "gr-head", true), 0, 104));
            pumps.Add(head);
            if (m.Pumps.Count == 0) pumps.Add(Cell("No pumps yet.", "gr-cell--lead"));
            foreach (var p in m.Pumps)
            {
                var row = GrRow(false);
                row.name = "snowmaking-pump-" + p.Id;
                row.AddToClassList("gr-row--item");
                row.EnableInClassList("gr-row--dis", p.Off);
                row.Add(Col(SnowName(p.Name, p.Kind), 1.75f));
                row.Add(Col(Mono(p.Gpm, true), 0, 50));
                var a = Mono(p.Adds, true);
                if (p.AddsTip.Length > 0) { a.pickingMode = PickingMode.Position; a.tooltip = p.AddsTip; }
                row.Add(Col(a, 0, 78));
                if (p.LoadPercent >= 0) row.Add(Col(SnowBar(p.LoadPercent, p.LoadFull, p.LoadTip), 1.05f));
                else row.Add(Col(Mono("—", false), 1.05f));
                var ar = Mono(p.Air, true);
                if (p.AirTip.Length > 0) { ar.pickingMode = PickingMode.Position; ar.tooltip = p.AirTip; }
                row.Add(Col(ar, 0, 40));
                var st = new VisualElement { pickingMode = PickingMode.Ignore };
                st.AddToClassList("sn-now");
                st.AddToClassList("sn-now--end");
                if (p.Lamp != SnowLamp.None) st.Add(SnowLampOf(p.Lamp));
                st.Add(Cell(p.Status, "gr-cell"));
                row.Add(Col(st, 0, 104));
                SnowRowLinks(row, SnowRowKind.Part, p.Id);
                pumps.Add(row);
            }
            pumps.Add(Cell(SnowTabModel.PumpsFoot, "sn-foot"));
            _snowTabBody.Add(pumps);
        }

        /// <summary>A name with its kind after it in small print ("Summit Pond  Pond").</summary>
        static VisualElement SnowName(string name, string kind)
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.AddToClassList("sn-now");
            box.Add(Cell(name, "gr-cell"));
            if (!string.IsNullOrEmpty(kind)) box.Add(Cell("  " + kind, "gr-cell gr-cell--lead sn-kind"));
            return box;
        }

        // ---------- Problems ----------

        void FillSnowProblems(SnowTabModel m)
        {
            var list = new VisualElement { name = "snowmaking-problems" };
            list.AddToClassList("gr-tbl");
            if (m.Problems.Count == 0)
            {
                list.Add(Cell(SnowTabModel.NoProblems, "gr-cell--lead"));
                _snowTabBody.Add(list);
                return;
            }
            var rows = new ScrollView(ScrollViewMode.Vertical);
            rows.AddToClassList("gr-rows");
            for (int i = 0; i < m.Problems.Count; i++)
            {
                var p = m.Problems[i];
                var row = new VisualElement { name = "snowmaking-problem-" + i };
                row.AddToClassList("sn-prob");
                var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                dot.AddToClassList("sn-lamp");
                dot.AddToClassList(p.Error ? "sn-lamp--bad" : "sn-lamp--warn");
                row.Add(dot);
                var words = new VisualElement { pickingMode = PickingMode.Ignore };
                words.AddToClassList("sn-prob__tx");
                words.Add(Cell(p.Text, "sn-prob__t"));
                words.Add(Cell(p.Sub, "sn-prob__s"));
                row.Add(words);
                if (p.Parts.Length > 0 || p.Source != 0)
                {
                    var show = new Button(() => SnowmakingShowMe?.Invoke(p)) { text = "Show me", name = "snowmaking-problem-show-" + i };
                    show.AddToClassList("mp-ghost");
                    show.AddToClassList("tw-prob__btn");
                    row.Add(show);
                }
                rows.Add(row);
            }
            list.Add(rows);
            list.Add(Cell(SnowTabModel.ProblemsFoot, "sn-foot"));
            _snowTabBody.Add(list);
        }
    }
}
