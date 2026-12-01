using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace MountainPlanner.UI
{
    /// <summary>
    /// Task 4.34: the skip's dialog (owner 2026-11-30: freeze the world behind a dialog that says where it is skipping to,
    /// with a progress bar and the details). The world is a still of the last frame while the simulation runs headless; the
    /// dialog shows the game date reached, the real time so far and an estimate of what's left, and Cancel. Built in code
    /// over the whole HUD, so it covers every panel and takes every click.
    /// </summary>
    public sealed partial class MountainHud
    {
        /// <summary>The dialog's Cancel (or Esc) was chosen.</summary>
        public event Action SkipCancelChosen;

        VisualElement _skip, _skipStill, _skipFill;
        Label _skipTitle, _skipNow, _skipTime, _skipNote;
        Button _skipCancel;

        /// <summary>True while the skip's dialog is up.</summary>
        public bool SkipShown => _skip != null && !_skip.ClassListContains("hidden");

        void BuildSkip()
        {
            if (_skip != null || _root == null) return;
            _skip = new VisualElement { name = "skip", pickingMode = PickingMode.Position };
            _skip.AddToClassList("skip");
            _skip.AddToClassList("hidden");
            _skipStill = new VisualElement { name = "skip-still", pickingMode = PickingMode.Ignore };
            _skipStill.AddToClassList("skip__still");
            _skip.Add(_skipStill);
            var scrim = new VisualElement { pickingMode = PickingMode.Ignore };
            scrim.AddToClassList("skip__scrim");
            _skip.Add(scrim);
            var win = new VisualElement { name = "skip-win" };
            win.AddToClassList("mp-win");
            win.AddToClassList("skip__win");
            var head = new VisualElement();
            head.AddToClassList("mp-head");
            _skipTitle = new Label { name = "skip-title", pickingMode = PickingMode.Ignore };
            _skipTitle.AddToClassList("mp-title");
            head.Add(_skipTitle);
            win.Add(head);
            var body = new VisualElement { pickingMode = PickingMode.Ignore };
            body.AddToClassList("skip__body");
            _skipNow = new Label { name = "skip-now", pickingMode = PickingMode.Ignore };
            _skipNow.AddToClassList("skip__now");
            body.Add(_skipNow);
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("skip__bar");
            _skipFill = new VisualElement { name = "skip-fill", pickingMode = PickingMode.Ignore };
            _skipFill.AddToClassList("skip__fill");
            bar.Add(_skipFill);
            body.Add(bar);
            _skipTime = new Label { name = "skip-time", pickingMode = PickingMode.Ignore };
            _skipTime.AddToClassList("skip__time");
            body.Add(_skipTime);
            _skipNote = new Label { name = "skip-note", pickingMode = PickingMode.Ignore };
            _skipNote.AddToClassList("skip__note");
            body.Add(_skipNote);
            win.Add(body);
            var foot = new VisualElement();
            foot.AddToClassList("skip__foot");
            _skipCancel = new Button { name = "skip-cancel", text = "Cancel", tooltip = "Stop the skip where it is (Esc)" };
            _skipCancel.AddToClassList("mp-ghost");
            _skipCancel.AddToClassList("skip__cancel");
            _skipCancel.clicked += () => SkipCancelChosen?.Invoke();
            foot.Add(_skipCancel);
            win.Add(foot);
            _skip.Add(win);
            _skip.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Escape) return;
                SkipCancelChosen?.Invoke();
                e.StopPropagation();
            });
            (_root.Q("hud") ?? _root).Add(_skip);
        }

        /// <summary>
        /// Opens (or updates) the skip's dialog. <paramref name="still"/> is the world's last frame (null: the dialog stands over
        /// whatever was drawn last); <paramref name="progress"/> 0..1.
        /// </summary>
        public void ShowSkip(string title, string now, float progress, string time, string note, Texture2D still)
        {
            BuildSkip();
            if (_skip == null) return;
            bool opening = !SkipShown;
            if (opening)
            {
                SetDrop(Drop.None);
                _skipStill.style.backgroundImage = still != null ? new StyleBackground(still) : new StyleBackground(StyleKeyword.None);
                _skip.RemoveFromClassList("hidden");
                _skip.BringToFront();
                _skipCancel.Focus();
            }
            if (_skipTitle.text != title) _skipTitle.text = title;
            if (_skipNow.text != now) _skipNow.text = now;
            if (_skipTime.text != time) _skipTime.text = time;
            if (_skipNote.text != (note ?? "")) _skipNote.text = note ?? "";
            _skipNote.EnableInClassList("hidden", string.IsNullOrEmpty(note));
            _skipFill.style.width = UnityEngine.UIElements.Length.Percent(Mathf.Clamp01(progress) * 100);
        }

        Label _banner;

        /// <summary>Task 4.34: a red line across the top that stays (the preview snow's flag); null or empty takes it away.</summary>
        public void ShowBanner(string text)
        {
            if (_root == null) return;
            if (_banner == null)
            {
                if (string.IsNullOrEmpty(text)) return;
                _banner = new Label { name = "banner", pickingMode = PickingMode.Ignore };
                _banner.AddToClassList("hud-banner");
                (_root.Q("hud") ?? _root).Add(_banner);
            }
            _banner.EnableInClassList("hidden", string.IsNullOrEmpty(text));
            if (!string.IsNullOrEmpty(text) && _banner.text != text) _banner.text = text;
        }

        /// <summary>Closes the skip's dialog (the world draws again).</summary>
        public void HideSkip()
        {
            if (!SkipShown) return;
            _skip.AddToClassList("hidden");
            _skipStill.style.backgroundImage = new StyleBackground(StyleKeyword.None);
        }
    }
}
