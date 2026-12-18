using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace MountainPlanner.UI.Tools
{
    /// <summary>
    /// A dropdown in a tool window (task 09; the mockup's .ldd: "every choice is a dropdown", owner 2026-10-19): a button
    /// showing the choice with a caret, and under it a small menu of the options with a tick on the chosen one; a greyed
    /// option ("Chairworks (comes later)") can't be picked. The menu opens over the window (never pushing it), closes on a
    /// pick, a click elsewhere or Esc, and every option is a button the keyboard reaches. Quiet dropdowns are the Towers
    /// row's plainer pair. The options can change after it's made (the Chair row follows the Type).
    /// </summary>
    public sealed class ToolDropdown
    {
        public readonly Button Button;
        readonly Label _caption;
        readonly VisualElement _host;
        readonly Action<int> _picked;
        readonly string _name;
        readonly EventCallback<GeometryChangedEvent> _hostMoved;
        VisualElement _menu;
        string[] _options = Array.Empty<string>();
        bool[] _disabled;
        string[] _sides, _notes;
        string _foot;
        int _chosen;

        internal ToolDropdown(string name, VisualElement host, bool quiet, Action<int> picked)
        {
            _name = name;
            _host = host;
            _picked = picked;
            Button = new Button(Toggle) { name = "toolwin-dd-" + name };
            Button.AddToClassList("tw-dd");
            if (quiet) Button.AddToClassList("tw-dd--quiet");
            _caption = new Label { name = "toolwin-dd-" + name + "-value", pickingMode = PickingMode.Ignore };
            _caption.AddToClassList("tw-dd__value");
            Button.Add(_caption);
            var caret = new Label("▾") { pickingMode = PickingMode.Ignore };
            caret.AddToClassList("tw-dd__caret");
            Button.Add(caret);
            Button.RegisterCallback<GeometryChangedEvent>(_ => Place());
            // Bug Bash 2 BB109: the host hears of its layout only while the menu is open. Every menu ever made used to stay
            // registered on the HUD for good, and the tables make hundreds of them.
            _hostMoved = _ => Place();
        }

        public bool Open => _menu != null;
        public int Chosen => _chosen;
        public string Caption => _caption.text;

        /// <summary>The options (and which are greyed), the chosen one, and the caption (the chosen option's when null).</summary>
        public void Set(string[] options, int chosen, bool[] disabled = null, string caption = null)
        {
            _options = options ?? Array.Empty<string>();
            _disabled = disabled;
            _chosen = chosen;
            _caption.text = caption ?? (chosen >= 0 && chosen < _options.Length ? _options[chosen] : "");
            if (_menu != null) { _quiet = true; Close(); _quiet = false; Toggle(); }   // the same menu, drawn again: not a close
        }

        /// <summary>Task 4.37 (the push levels): a word at each option's right ("~4.5 h"), a second line under it, and a
        /// line under the whole menu. Set before the menu opens; null leaves the plain one-line menu.</summary>
        public void SetDetail(string[] sides, string[] notes, string foot = null) { _sides = sides; _notes = notes; _foot = foot; }

        /// <summary>Opens the menu as a click on the button would (the keyboard's Enter, tests).</summary>
        public void Show() { if (_menu == null) Toggle(); }

        void Toggle()
        {
            if (_menu != null) { Close(); return; }
            Opened?.Invoke(this);
            _menu = new VisualElement { name = "toolwin-dd-" + _name + "-menu" };
            _menu.AddToClassList("tw-menu");
            if (Button.ClassListContains("tw-dd--quiet")) _menu.AddToClassList("tw-menu--quiet");
            Button first = null;
            for (int i = 0; i < _options.Length; i++)
            {
                int at = i;
                bool off = _disabled != null && i < _disabled.Length && _disabled[i];
                var item = new Button(() => { if (!off) Pick(at); }) { name = $"toolwin-dd-{_name}-{i}" };
                item.AddToClassList("tw-menu__item");
                if (off) { item.AddToClassList("tw-menu__item--dis"); item.focusable = false; }
                var tick = new Label(i == _chosen ? "✓" : "") { pickingMode = PickingMode.Ignore };
                tick.AddToClassList("tw-menu__tick");
                item.Add(tick);
                var text = new Label(_options[i]) { pickingMode = PickingMode.Ignore };
                text.AddToClassList("tw-menu__label");
                string side = _sides != null && i < _sides.Length ? _sides[i] : null, note = _notes != null && i < _notes.Length ? _notes[i] : null;
                if (side == null && note == null) item.Add(text);
                else
                {
                    // Two lines: the option and its figure, then what it does (the mockup's .mi with a <small>).
                    item.AddToClassList("tw-menu__item--two");
                    var body = new VisualElement { pickingMode = PickingMode.Ignore };
                    body.AddToClassList("tw-menu__body");
                    var top = new VisualElement { pickingMode = PickingMode.Ignore };
                    top.AddToClassList("tw-menu__top");
                    top.Add(text);
                    var sideLabel = new Label(side ?? "") { name = $"toolwin-dd-{_name}-{i}-side", pickingMode = PickingMode.Ignore };
                    sideLabel.AddToClassList("tw-menu__side");
                    top.Add(sideLabel);
                    body.Add(top);
                    var noteLabel = new Label(note ?? "") { name = $"toolwin-dd-{_name}-{i}-note", pickingMode = PickingMode.Ignore };
                    noteLabel.AddToClassList("tw-menu__note");
                    body.Add(noteLabel);
                    item.Add(body);
                }
                item.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Escape) { Close(); Button.Focus(); e.StopPropagation(); } });
                _menu.Add(item);
                if (!off && (first == null || i == _chosen)) first = item;
            }
            if (_foot != null)
            {
                var foot = new Label(_foot) { name = $"toolwin-dd-{_name}-foot", pickingMode = PickingMode.Ignore };
                foot.AddToClassList("tw-menu__foot");
                _menu.Add(foot);
            }
            // Over the window, just under the button, as wide as it (a quiet one as wide as it needs); placed once the
            // button has its layout (a menu opened the frame the window appears waits a frame, hidden).
            _menu.style.visibility = Visibility.Hidden;
            _host.Add(_menu);
            _host.RegisterCallback(_hostMoved);
            _menu.RegisterCallback<GeometryChangedEvent>(_ => Place());   // its own size, once laid out, settles which way it opens
            _menu.schedule.Execute(Place).Every(100);   // and it follows its button when the window under it is laid out again
            Place();
            _host.panel?.visualTree.RegisterCallback<PointerDownEvent>(Outside, TrickleDown.TrickleDown);
            if (Button.focusController?.focusedElement == Button) first?.Focus();
        }

        /// <summary>The gap between the button and its menu, and the least the menu keeps from the screen's edges (px).</summary>
        const float Gap = 3, Margin = 4;
        /// <summary>A menu item's height and the menu's own padding in HudTools.uss: its height before its first layout.</summary>
        const float ItemPx = 26, PadPx = 10;

        /// <summary>
        /// Under the button; above it when the menu would pass the status bar or the screen's bottom (owner's finding F2,
        /// 2026-12-02: the Grooming rows' menus opened off screen), and pulled left when it would pass the right edge.
        /// </summary>
        void Place()
        {
            if (_menu == null) return;
            var wb = Button.worldBound;
            if (float.IsNaN(wb.x) || float.IsNaN(wb.width) || wb.width <= 0) return;
            var root = _host.panel?.visualTree;
            float height = _menu.layout.height, width = _menu.layout.width;
            if (float.IsNaN(height) || height <= 0) height = _options.Length * ItemPx + PadPx;   // not laid out yet
            if (float.IsNaN(width) || width < wb.width) width = wb.width;
            var at = TopLeft(wb, root != null ? root.worldBound : default, Floor(root), width, height);
            var local = _host.WorldToLocal(at);
            _menu.style.left = local.x;
            _menu.style.top = local.y;
            _menu.style.minWidth = wb.width;
            _menu.style.visibility = Visibility.Visible;
        }

        /// <summary>The lowest a menu may reach: the status bar's top where the panel has one, else the screen's bottom.</summary>
        static float Floor(VisualElement root)
        {
            if (root == null) return float.NaN;
            float floor = root.worldBound.yMax;
            var bar = root.Q("bar");
            if (bar != null && !float.IsNaN(bar.worldBound.yMin) && bar.worldBound.height > 0) floor = Mathf.Min(floor, bar.worldBound.yMin);
            return floor;
        }

        /// <summary>
        /// Where a menu of this size opens for a button: under it, or above it when it won't fit under and fits above (else
        /// as low as it fits), and inside the screen's sides. With no screen to fit (not laid out yet) it opens under.
        /// </summary>
        internal static Vector2 TopLeft(Rect button, Rect screen, float floor, float width, float height)
        {
            float x = button.xMin, y = button.yMax + Gap;
            if (float.IsNaN(floor) || float.IsNaN(screen.width) || screen.width <= 0) return new Vector2(x, y);
            if (y + height > floor - Margin)
            {
                float above = button.yMin - Gap - height;
                y = above >= screen.yMin + Margin ? above : Mathf.Max(screen.yMin + Margin, floor - Margin - height);
            }
            if (x + width > screen.xMax - Margin) x = Mathf.Max(screen.xMin + Margin, screen.xMax - Margin - width);
            return new Vector2(x, y);
        }

        void Outside(PointerDownEvent e)
        {
            if (_menu == null) return;
            if (e.target is VisualElement v && (_menu.Contains(v) || Button.Contains(v) || v == _menu || v == Button)) return;
            Close();
        }

        void Pick(int i)
        {
            Close();
            Button.Focus();
            _picked?.Invoke(i);
        }

        /// <summary>Closes the menu; true if it was open.</summary>
        public bool Close()
        {
            if (_menu == null) return false;
            _host.panel?.visualTree.UnregisterCallback<PointerDownEvent>(Outside, TrickleDown.TrickleDown);
            _host.UnregisterCallback(_hostMoved);
            _menu.RemoveFromHierarchy();
            _menu = null;
            if (!_quiet) Closed?.Invoke(this);
            return true;
        }

        /// <summary>Picks an option as a click on it would (tests and captures).</summary>
        public void Choose(int i)
        {
            if (i < 0 || i >= _options.Length || (_disabled != null && i < _disabled.Length && _disabled[i])) return;
            Close();
            _picked?.Invoke(i);
        }

        internal event Action<ToolDropdown> Opened;
        /// <summary>
        /// The menu closed (a pick, a click elsewhere, Esc, its button again, or the code closing it). Bug Bash 2 BB110: a
        /// screen that held a redraw while the menu was open does it now, instead of closing the menu under the player's
        /// pointer or waiting for the next figure to move. A pick raises it before the pick is acted on: listeners that
        /// redraw should wait a frame.
        /// </summary>
        internal event Action<ToolDropdown> Closed;
        bool _quiet;
        internal static void CloseAll(List<ToolDropdown> all) { foreach (var d in all) d.Close(); }
    }
}
