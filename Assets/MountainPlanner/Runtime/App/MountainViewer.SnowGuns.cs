using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Presentation.Snowmaking;
using MountainPlanner.Simulation;
using MountainPlanner.UI.Tools;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.16 (owner 2026-12-01): the design's snow guns on the mountain as their models, and a plume from each one the
    /// worker runs this hour. The models are rebuilt only when the design document changes; the plumes follow the
    /// snapshot's gun figures, which change once a face hour.
    /// </summary>
    public sealed partial class MountainViewer
    {
        SnowGunsView _snowGunsView;
        /// <summary>BB104: the gun list and the ground the models stand for (not the whole design: a trail edit moves no gun).</summary>
        object _snowGunsFor;
        long _snowGunsGround = -1;
        readonly List<SnowGunsView.Placement> _snowGunPlacements = new List<SnowGunsView.Placement>();
        ulong _snowGunInHand;

        void TickSnowGuns()
        {
            if (_resort == null) return;
            var doc = Design?.Document;
            if (doc == null) return;
            long ground = Design.TerrainRevision;
            // A gun in hand for a Move (its card; SG-11) rides the pointer as a ghost, so its placed model hides meanwhile,
            // as a building's does (BP-09).
            ulong inHand = _tools?.Active is SnowGunTool move ? move.MovingKey : 0;
            if (!ReferenceEquals(doc.Snow.Guns, _snowGunsFor) || ground != _snowGunsGround || inHand != _snowGunInHand)
            {
                _snowGunsFor = doc.Snow.Guns;
                _snowGunsGround = ground;
                _snowGunInHand = inHand;
                _snowGunPlacements.Clear();
                foreach (var g in doc.Snow.Guns)
                    if (g.Id.Value != inHand) _snowGunPlacements.Add(new SnowGunsView.Placement
                    {
                        Key = g.Id.Value, Model = g.Model, Xz = new Vector2((float)g.At.XMetres, (float)g.At.YMetres), AimDeg = g.AimCentideg / 100f,
                        Forced = g.Override == GunOverride.On,
                    });
                if (_snowGunPlacements.Count > 0 && _snowGunsView == null)
                {
                    if (Lifts != null && _liftMaterials != null)
                        _snowGunsView = new SnowGunsView(_resort.Root.transform, Lifts, _liftMaterials, _resort.Surface);
                    else _snowGunsFor = null;   // the models aren't loaded yet: try again next frame
                }
                _snowGunsView?.Show(_snowGunPlacements);
            }
            if (_snowGunsView == null) return;
            var s = _simNow;
            _snowGunsView.SetFigures(s?.GunFigures);
            _snowGunsView.Tick(Camera != null ? Camera.GetComponent<UnityEngine.Camera>() : null, Time.unscaledDeltaTime,
                               s != null && s.Skip != SkipKind.None, true);
        }

        /// <summary>The gun model under the pointer (task 4.16 round 2: guns stay clickable while the lines are hidden).</summary>
        ulong SnowGunUnder(UnityEngine.Camera cam, Vector2 screen) => _snowGunsView?.GunAt(cam, screen, SnowPickPx) ?? 0;

        void DisposeSnowGuns()
        {
            _snowGunsView?.Dispose();
            _snowGunsView = null;
            _snowGunsFor = null;
        }
    }
}
