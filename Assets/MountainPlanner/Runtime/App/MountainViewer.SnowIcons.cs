using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Snowmaking;
using MountainPlanner.Simulation;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.16 commit 3 (owner 2026-12-06): every snow gun's status pin (<see cref="SnowGunIconsView"/>) with the Snow guns
    /// map layer: green making snow, yellow waiting (with "!" when short of pressure, air or water), red Off (with "!" with no
    /// hydrant). Built from the design, the game's last solve and the worker's hour (<see cref="GunStatus.Of"/>) when any of
    /// them changes, and once a second for the guns' heights (they stand on the snow); the hovered gun lit. A pin the
    /// ground hides from the camera isn't drawn, by the map names' own test (<see cref="UI.LabelSight"/>).
    /// </summary>
    public sealed partial class MountainViewer
    {
        SnowGunIconsView _snowIcons;
        DesignDocument _snowIconsDoc;
        SnowSolution _snowIconsSol;
        SimGunFigures _snowIconsFigures;
        float _snowIconsRegrounded;
        SnowGunIconsView.Icon[] _snowIconArray = new SnowGunIconsView.Icon[0];
        /// <summary>A scripted capture's hovered gun (no pointer there), else none.</summary>
        SnowId _snowIconShotHover;

        void TickSnowIcons(Camera cam)
        {
            if (_resort == null || _layers == null) return;
            var doc = Design?.Document;
            bool shown = doc != null && doc.Snow.Guns.Count > 0 && _layers.SnowGunsShown && !PhotoOpen;
            if (!shown)
            {
                if (_snowIcons != null) _snowIcons.Visible = false;
                return;
            }
            _snowIcons ??= new SnowGunIconsView { Sight = SnowPinHidden };
            _snowIcons.Visible = true;
            _snowIcons.Dots = MapOptions.GunDots;   // BB123: Settings › Interface › Snow gun icons, live
            var s = _simNow;
            var sol = s?.Snowmaking;
            if (sol != null && (_snowNetBuilt == null || !ReferenceEquals(sol.Graph, _snowNetBuilt.Graph))) sol = _snowIconsSol;   // an edit on its way
            var figures = s?.GunFigures;
            long slow = SlowLog.Now;
            if (!ReferenceEquals(doc, _snowIconsDoc) || !ReferenceEquals(sol, _snowIconsSol) || !ReferenceEquals(figures, _snowIconsFigures)
                || Time.unscaledTime - _snowIconsRegrounded > 1f)
            {
                _snowIconsDoc = doc;
                _snowIconsSol = sol;
                _snowIconsFigures = figures;
                _snowIconsRegrounded = Time.unscaledTime;
                BuildSnowIcons(doc, sol, figures);
            }
            var hover = _snowIconShotHover.IsNone ? _snowLitHover : _snowIconShotHover;
            _snowIcons.Hover(!hover.IsNone && doc.Snow.FindGun(hover) != null ? hover.Value : 0);
            SlowLog.Lap(ref slow, "snow gun pins set");
            _snowIcons.Follow(cam);
            SlowLog.Lap(ref slow, "snow gun pins drawn");
        }

        /// <summary>Whether the ground (with its snow) hides a pin from the eye, both world space.</summary>
        bool SnowPinHidden(Vector3 eye, Vector3 at)
        {
            if (_resort == null) return false;
            var root = _resort.Root.transform;
            long from = UI.LabelSight.Ticks;
            bool hidden = UI.LabelSight.Hidden(root.InverseTransformPoint(eye), root.InverseTransformPoint(at), _resort.Surface);
            _snowSightTicks += UI.LabelSight.Ticks - from;
            return hidden;
        }

        void BuildSnowIcons(DesignDocument doc, SnowSolution sol, SimGunFigures figures)
        {
            var guns = doc.Snow.Guns;
            if (_snowIconArray.Length != guns.Count) _snowIconArray = new SnowGunIconsView.Icon[guns.Count];
            for (int i = 0; i < guns.Count; i++)
            {
                var g = guns[i];
                int fi = figures?.IndexOf(g.Id.Value) ?? -1;
                int gi = sol != null ? sol.GunIndex(g.Id) : -1;
                bool making = fi >= 0 && figures.SnowNowFt3[fi] > 0;
                var state = gi >= 0 ? sol.GunStates[gi] : GunState.Idle;
                Vector3 top;
                if (_snowGunsView == null || !_snowGunsView.TopOf(g.Id.Value, out top))
                {
                    float x = (float)g.At.XMetres, z = (float)g.At.YMetres, h = _resort.Surface.HeightAt(x, z);
                    top = _resort.Root.transform.TransformPoint(new Vector3(x, float.IsNaN(h) ? 0 : h + 3f, z));
                }
                _snowIconArray[i] = new SnowGunIconsView.Icon
                {
                    Key = g.Id.Value, Model = g.Model, Top = top,
                    Status = GunStatus.Of(g.Override, !g.Hydrant.IsNone, making, state, GunStatus.OverLimit(sol, g, out _)),   // BB123 part 2: "!" over the pipe limit
                };
            }
            _snowIcons.Set(_snowIconArray);
        }

        void DisposeSnowIcons()
        {
            _snowIcons?.Dispose();
            _snowIcons = null;
            _snowIconsDoc = null;
            _snowIconsSol = null;
            _snowIconsFigures = null;
        }
    }
}
