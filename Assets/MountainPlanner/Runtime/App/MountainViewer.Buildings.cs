using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Presentation.Buildings;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.32 (BP-01, BP-05): the design's buildings on the mountain as their own models. That covers the placed
    /// buildings, the snowmaking network's pump houses and its boosters, each along its pipe (BP-04). The view is rebuilt
    /// only when the design document changes; the floors follow the ground a couple of times a second.
    /// </summary>
    public sealed partial class MountainViewer
    {
        BuildingsView _buildingsView;
        /// <summary>BB104: the lists and the ground the models stand for: placed buildings, pump houses, boosters (on their
        /// pipes' lines), not the whole design.</summary>
        object _buildingsFor, _buildingsHouses, _buildingsNodes, _buildingsPipes;
        long _buildingsGround = -1;
        ulong _buildingsHidden;   // BP-09: the building in hand, its placed model hidden while its ghost moves
        readonly List<BuildingsView.Placement> _buildingPlacements = new List<BuildingsView.Placement>();

        void TickBuildingsView()
        {
            if (_resort == null) return;
            var doc = Design?.Document;
            if (doc == null) return;
            ulong hidden = BuildingInHand;
            long ground = Design.TerrainRevision;
            if (!ReferenceEquals(doc.Buildings, _buildingsFor) || !ReferenceEquals(doc.Snow.Houses, _buildingsHouses) || !ReferenceEquals(doc.Snow.Nodes, _buildingsNodes)
                || !ReferenceEquals(doc.Snow.Pipes, _buildingsPipes) || ground != _buildingsGround || hidden != _buildingsHidden)
            {
                _buildingsFor = doc.Buildings;
                _buildingsHouses = doc.Snow.Houses;
                _buildingsNodes = doc.Snow.Nodes;
                _buildingsPipes = doc.Snow.Pipes;
                _buildingsGround = ground;
                _buildingsHidden = hidden;
                _buildingPlacements.Clear();
                foreach (var b in doc.Buildings) if (b.Id.Value != hidden) AddPlacement(b.Id.Value, b.Spec.Model, b.Centre, b.BearingCentideg, b.Spec.FloorOverPadMm);
                var snow = doc.Snow;
                string house = BuildingCatalog.Of(BuildingKind.PumpHouse).Model, booster = BuildingCatalog.Of(BuildingKind.Booster).Model;
                foreach (var h in snow.Houses) AddPlacement(h.Id.Value, house, h.Centre, h.BearingCentideg);
                foreach (var n in snow.Nodes)
                    if (n.Kind == SnowNodeKind.Pump) AddPlacement(n.Id.Value, booster, n.At, BuildingEarthwork.BoosterBearing(snow, n));
                if (_buildingPlacements.Count > 0 && _buildingsView == null && Presentation.Lifts.LiftView.Buildings != null)
                    _buildingsView = new BuildingsView(_resort.Root.transform, Presentation.Lifts.LiftView.Buildings, _resort.Surface, PadLevel);
                _buildingsView?.Show(_buildingPlacements);
            }
            _buildingsView?.Tick(_layers != null && _layers.SnowOn ? _layers.SiteSnow : 0, Time.unscaledDeltaTime);
        }

        void AddPlacement(ulong key, string model, PointMm centre, int bearingCentideg, int floorOverPadMm = 0) =>
            _buildingPlacements.Add(new BuildingsView.Placement
            {
                Key = key, Model = model, Xz = new Vector2((float)centre.XMetres, (float)centre.YMetres), BearingDeg = bearingCentideg / 100f,
                FloorOverGround = floorOverPadMm / 1000f,
            });

        // BF6: a model stands at its graded pad's level (origin over the pad), never the ground sampled at its centre.
        double? PadLevel(ulong key) => (_edits?.Earthwork?.DetailOf(key) as BuildingPad)?.ModelMetres;

        void DisposeBuildingsView()
        {
            _buildingsView?.Dispose();
            _buildingsView = null;
            _buildingsFor = null;
        }
    }
}
