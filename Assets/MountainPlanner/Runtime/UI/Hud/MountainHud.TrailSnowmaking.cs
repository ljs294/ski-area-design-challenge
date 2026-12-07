using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.UI.Hud;
using MountainPlanner.UI.Tools;
using UnityEngine.UIElements;

namespace MountainPlanner.UI
{
    /// <summary>
    /// Task 4.16 commit 3 (SM-02 v5): the trail card's Snow guns row under More details, beside Grooming: Make snow on or
    /// off (which resets the trail's guns: on Auto, off Off), the priority (1 first, 5 last) and the target depth, each one
    /// undoable edit, a warning of how many guns a switch resets, and a live line from the worker (its guns, how many run,
    /// the share at target).
    /// </summary>
    public sealed partial class MountainHud
    {
        /// <summary>A built trail's snowmaking as the design has it now, or null to hide the row.</summary>
        public Func<ulong, TrailSnowmaking?> TrailSnowmakingOf;
        /// <summary>A trail's Make snow, priority or target (one undoable SetTrailSnowmaking; null parts keep theirs); null or why not.</summary>
        public Func<ulong, bool?, byte?, byte?, string> TrailSnowmakingChosen;
        /// <summary>The trail's live snowmaking line ("12 guns · 8 running · 63 % at 24 in, target 75 %"), or null.</summary>
        public Func<ulong, string> TrailSnowmakingLine;
        /// <summary>SM-02 v5: the warning under Make snow ("Changing Make snow resets all 13 guns · 3 were set by hand"), or null.</summary>
        public Func<ulong, string> TrailSnowmakingResetLine;

        internal static readonly string[] MakeNames = { "Make snow", "No snowmaking" };
        internal static readonly string[] SnowPriorityNames = { "Priority 1 · first", "Priority 2", "Priority 3", "Priority 4", "Priority 5 · last" };

        VisualElement _trailCardSnowmaking;
        readonly List<ToolDropdown> _trailCardSnowMenus = new List<ToolDropdown>();

        internal static string[] TargetNames()
        {
            var t = TrailSnowmaking.Targets;
            var names = new string[t.Length];
            for (int i = 0; i < t.Length; i++) names[i] = $"Target {t[i]} in";
            return names;
        }

        void FillTrailSnowmaking(TrailRow t)
        {
            if (_trailCardSnowmaking == null)
            {
                _trailCardSnowmaking = new VisualElement { name = "trail-card-snowmaking" };
                _trailCardSnowmaking.AddToClassList("lift-sched");
                var after = (VisualElement)_trailCardGroom ?? _trailCardSnowKv;
                _trailCard.Insert(_trailCard.IndexOf(after) + 1, _trailCardSnowmaking);
            }
            foreach (var d in _trailCardSnowMenus) d.Close();
            _trailCardSnowMenus.Clear();
            _trailCardSnowmaking.Clear();
            var s = t.Built ? TrailSnowmakingOf?.Invoke(t.Id) : null;
            _trailCardSnowmaking.EnableInClassList("hidden", !s.HasValue || !_trailCardMoreOpen);
            if (!s.HasValue) return;
            ulong id = t.Id;
            var row = new VisualElement();
            row.AddToClassList("lift-sched__row");
            // Task 4.16 commit 3: the generic snowflake before the key (owner 2026-12-06).
            var k = new VisualElement();
            k.AddToClassList("lift-sched__k");
            k.AddToClassList("gr-card__k");
            k.AddToClassList("snow-k");
            k.Add(new HudIcon("s-snowflake"));
            k.Add(new Label("Snow guns"));
            row.Add(k);
            var make = new ToolDropdown("trail-card-snow-make", _root.Q("hud"), false, i => ChooseSnowmaking(id, i == 0, null, null));
            make.Set(MakeNames, s.Value.Make ? 0 : 1);
            AddSnowMenu(row, make);
            _trailCardSnowmaking.Add(row);
            // Three menus don't fit one line of the card: priority and target go on a second, under Make snow.
            row = new VisualElement();
            row.AddToClassList("lift-sched__row");
            var gap = new Label("");
            gap.AddToClassList("lift-sched__k");
            gap.AddToClassList("gr-card__k");
            gap.AddToClassList("snow-k");
            row.Add(gap);
            var pri = new ToolDropdown("trail-card-snow-prio", _root.Q("hud"), false, i => ChooseSnowmaking(id, null, (byte)(i + 1), null));
            pri.Set(SnowPriorityNames, Math.Max(0, Math.Min(4, s.Value.Priority - 1)));
            AddSnowMenu(row, pri);
            var target = new ToolDropdown("trail-card-snow-target", _root.Q("hud"), false, i => ChooseSnowmaking(id, null, null, TrailSnowmaking.Targets[i]));
            target.Set(TargetNames(), Math.Max(0, Array.IndexOf(TrailSnowmaking.Targets, s.Value.TargetIn)));
            AddSnowMenu(row, target);
            _trailCardSnowmaking.Add(row);
            if (TrailSnowmakingResetLine?.Invoke(id) is string reset)
            {
                var warn = new Label(reset) { name = "trail-card-snowmaking-reset" };
                warn.AddToClassList("lift-sched__hint");
                _trailCardSnowmaking.Add(warn);
            }
            var line = new Label(TrailSnowmakingLine?.Invoke(id) ?? "No guns on this trail yet") { name = "trail-card-snowmaking-line" };
            line.AddToClassList("lift-sched__hint");
            _trailCardSnowmaking.Add(line);
        }

        void AddSnowMenu(VisualElement row, ToolDropdown d)
        {
            d.Button.AddToClassList("gr-card__dd");
            _trailCardSnowMenus.Add(d);
            row.Add(d.Button);
        }

        void ChooseSnowmaking(ulong id, bool? make, byte? priority, byte? target)
        {
            string problem = TrailSnowmakingChosen?.Invoke(id, make, priority, target);
            if (problem != null) Toast(problem);
            FillTrailCard();
        }
    }
}
