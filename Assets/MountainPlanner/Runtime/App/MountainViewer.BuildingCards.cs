using System.Collections.Generic;
using System.Threading.Tasks;
using MountainPlanner.Domain.Costs;
using MountainPlanner.Domain.Design;
using MountainPlanner.UI;
using MountainPlanner.UI.Tools;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.32 BP-09: a placed building's card. With no tool armed, a click on a garage or patrol hut (anywhere on its pad,
    /// apron and deck included) opens its card in the water card's panel, as a pump house's does: what it is, its size, its
    /// level and pad, its price, and Move (the CS2 relocate: its ghost back on the pointer) and Remove (it and its pad go,
    /// one undo step). It picks after snowmaking and before water.
    /// </summary>
    public sealed partial class MountainViewer
    {
        const string KindBuilding = "building";
        ulong _buildingHover, _buildingPress;
        Vector2 _buildingPressAt;
        bool _buildingPressed, _buildingCardPadPending;
        Task<(RemoveBuilding Cmd, DesignEarthwork.Result Rebuild, string Problem)> _buildingRemoving;
        long _buildingRemovingRevision;

        void UpdateBuildingHover()
        {
            FinishBuildingRemove();
            CloseFinishedMove();
            if (Hud == null || _resort == null) return;
            WireWaterCard();
            var cam = Camera != null ? Camera.GetComponent<UnityEngine.Camera>() : null;
            var mouse = UnityEngine.InputSystem.Mouse.current;
            var doc = Design?.Document;
            bool picking = cam != null && mouse != null && doc != null && doc.Buildings.Count > 0 && !_scriptedRun && !_networkOn && !_snowTabOn && !PhotoOpen
                           && (_tools == null || !_tools.Armed) && _hoveredId == 0 && _hoveredTrailRow == 0 && _snowHover.IsNone;
            Vector2 pos = mouse != null ? mouse.position.ReadValue() : default;
            ulong hit = picking && !PointerOverUi(pos) ? BuildingUnder(cam, pos, doc) : 0;
            _buildingHover = hit;

            // The water card follows the design (an undo, Remove); this also redraws it once its pad is graded.
            if (_buildingCardPadPending && Hud.WaterCardKey is string open && open.StartsWith(KindBuilding + ":", System.StringComparison.Ordinal)
                && Parse(open, out _, out ulong cardId) && Ground != null && Ground.Ready && Ground.Earthwork?.DetailOf(cardId) is BuildingPad)
                ShowWaterCardFor(open);

            if (!picking) { _buildingPressed = false; return; }
            if (mouse.leftButton.wasPressedThisFrame && !PointerOverUi(pos) && !SkierTookPress)
            {
                _buildingPressed = hit != 0;
                _buildingPressAt = pos;
                _buildingPress = hit;
            }
            if (!_buildingPressed || !mouse.leftButton.wasReleasedThisFrame) return;
            _buildingPressed = false;
            if ((pos - _buildingPressAt).sqrMagnitude <= 36 && hit == _buildingPress) ShowWaterCardFor(KindBuilding + ":" + Hex(hit));
        }

        /// <summary>The placed building whose pad is under a screen point (the nearest centre where pads meet), or 0.</summary>
        ulong BuildingUnder(UnityEngine.Camera cam, Vector2 screen, DesignDocument doc)
        {
            var ray = cam.ScreenPointToRay(screen);
            float along = Camera.GroundAlong(ray, 30000);
            if (float.IsNaN(along)) return 0;
            var g = ray.GetPoint(along);
            ulong best = 0;
            double bestD = double.MaxValue;
            foreach (var b in doc.Buildings)
            {
                // In the pad's own frame: u along the bearing, v = (uy, −ux) to the yard side.
                var c = BuildingFootprint.PadCentre(b.Centre, b.BearingCentideg, b.Spec);
                BuildingFootprint.Axis(b.BearingCentideg, out double ux, out double uy);
                double dx = g.x - c.XMetres, dy = g.z - c.YMetres;
                double a = dx * ux + dy * uy, v = dx * uy - dy * ux;
                if (System.Math.Abs(a) > b.Spec.PadLengthMm / 2000.0 || System.Math.Abs(v) > b.Spec.PadWidthMm / 2000.0) continue;
                double ex = g.x - b.Centre.XMetres, ey = g.z - b.Centre.YMetres, d = ex * ex + ey * ey;
                if (d < bestD) { bestD = d; best = b.Id.Value; }
            }
            return best;
        }

        /// <summary>The card's model for a placed building (the "building:" keys), or null once it's gone.</summary>
        WaterCardModel? BuildingCardFor(DesignDocument doc, ulong id, string key)
        {
            var b = doc.FindBuilding(new BuildingId(id));
            if (b == null) return null;
            var spec = b.Spec;
            var rows = new List<(string, string)>
            {
                ("Size", $"{ToolFormat.Length(spec.LengthMm / 1000.0)} × {ToolFormat.Length(spec.WidthMm / 1000.0)}"),
                ("Level", b.LevelOffsetMm == 0 ? "the ground's mean" : PlaceBuildingTool.LevelWords(BuildingLevel.Feet(b.LevelOffsetMm)).TrimStart(' ', '·', ' ')),
            };
            var pad = Ground != null && Ground.Ready ? Ground.Earthwork?.DetailOf(id) as BuildingPad : null;
            _buildingCardPadPending = pad == null;
            rows.Add(("Pad", pad != null ? $"cut {ToolFormat.Volume(pad.CutCubicMetres)}, fill {ToolFormat.Volume(pad.FillCubicMetres)}" : "working out…"));
            rows.Add(("Building", LiftCostSummary.Money(BuildingCost.Of(b.Kind, default).TotalUsd)));
            return new WaterCardModel
            {
                Key = key, Kind = spec.Name, Name = string.IsNullOrEmpty(b.Name) ? spec.Name : b.Name, Renamable = false,
                Rows = rows.ToArray(),
                Actions = new[] { ("move", "Move", false), ("remove", "Remove", false) },
                Hint = "Move picks it up: click where it goes. Remove takes it and its pad away. Ctrl+Z undoes either.",
            };
        }

        void BuildingCardAction(ulong id, string action)
        {
            var history = Design;
            var b = history?.Document.FindBuilding(new BuildingId(id));
            if (b == null) { Hud.CloseWaterCardIfOpen(); return; }
            if (action == "move")
            {
                // BP-09, the CS2 relocate: the building's own tool, its ghost back on the pointer at its turn and level.
                Hud.CloseWaterCardIfOpen();
                Hud.SetToolboxTab("infra");
                Hud.SetToolbox(true);
                if (_tools != null && _tools.Choose(PlaceBuildingTool.ToolIdOf(b.Kind)) && _tools.Active is PlaceBuildingTool place) place.Choose(b);
                return;
            }
            if (action == "remove") RemoveBuildingWithPad(b);
        }

        /// <summary>
        /// BP-09's Remove: the design's earthwork folded without the building off the main thread, then submitted with the
        /// command, so its pad goes back to the ground in the same undo step (with no ground session, the command alone).
        /// </summary>
        void RemoveBuildingWithPad(PlacedBuilding b)
        {
            if (_buildingRemoving != null) return;
            var history = Design;
            var cmd = new RemoveBuilding(history.Revision, b.Id);
            var host = Ground;
            var fold = host != null && host.Ready ? host.Earthwork : null;
            var doc = history.Document;
            var committed = history.Terrain;
            _buildingRemovingRevision = history.Revision;
            Hud.CloseWaterCardIfOpen();
            _buildingRemoving = Task.Run(() =>
            {
                var after = cmd.Apply(doc);
                if (!after.Accepted) return (cmd, (DesignEarthwork.Result)null, after.Reason);
                return (cmd, fold?.Rebuild(after.Document, committed), (string)null);
            });
        }

        void FinishBuildingRemove()
        {
            if (_buildingRemoving == null || !_buildingRemoving.IsCompleted) return;
            var t = _buildingRemoving;
            _buildingRemoving = null;
            if (t.IsFaulted) { Debug.LogException(t.Exception); Hud?.Toast("Couldn't remove it."); return; }
            var (cmd, rebuild, problem) = t.Result;
            var history = Design;
            if (problem != null) { Hud?.Toast(problem); return; }
            if (history == null || history.Revision != _buildingRemovingRevision) { Hud?.Toast("The design changed; try Remove again."); return; }
            var name = history.Document.FindBuilding(cmd.Id) is PlacedBuilding b ? (string.IsNullOrEmpty(b.Name) ? b.Spec.Name : b.Name) : "Building";
            var r = history.Submit(cmd, rebuild?.Edits);
            if (!r.Accepted) { Hud?.Toast(r.Reason); return; }
            if (rebuild != null && ReferenceEquals(history.Terrain, rebuild.Edits)) Ground?.Earthwork?.Accept(rebuild);
            Hud?.Toast(name + " removed");
        }

        // A move placed (BP-09): the tool is done, so it closes, as the card's Move opened it.
        void CloseFinishedMove()
        {
            if (_tools != null && _tools.Active is PlaceBuildingTool { MoveDone: true }) _tools.Close();
            if (_tools != null && _tools.Active is SnowGunTool { MoveDone: true }) _tools.Close();   // a gun's Move, the same
        }

        /// <summary>The building being moved, whose placed model hides while its ghost is in hand (BP-09), or 0.</summary>
        ulong BuildingInHand => _tools?.Active is PlaceBuildingTool p ? p.MovingKey : 0;
    }
}
