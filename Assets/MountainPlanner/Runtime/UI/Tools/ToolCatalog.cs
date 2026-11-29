using System;
using System.Collections.Generic;

namespace MountainPlanner.UI.Tools
{
    /// <summary>
    /// The tools that work (P3-06). A tray tile whose id is here is live; the rest stay greyed ("comes in Phase 3").
    /// Tasks 08–10 add their tools with one line each (Edit and Remove lift and trail, Split, Join) and never touch
    /// the HUD's files.
    /// </summary>
    public static class ToolCatalog
    {
        public readonly struct Entry
        {
            public readonly string Id, Glyph, Badge;
            public readonly Func<IDesignTool> Make;
            public Entry(string id, string glyph, string badge, Func<IDesignTool> make) { Id = id; Glyph = glyph; Badge = badge; Make = make; }
        }

        static readonly List<Entry> Entries = new List<Entry>
        {
            new Entry(NewLiftTool.ToolId, "s-lift", "new", () => new NewLiftTool()),
            new Entry(EditLiftTool.ToolId, "s-lift", "edit", () => new EditLiftTool()),
            new Entry(RemoveLiftTool.ToolId, "s-lift", "remove", () => new RemoveLiftTool()),
            new Entry(NewTrailTool.ToolId, "s-trail", "new", () => new NewTrailTool()),
            new Entry(EditTrailTool.ToolId, "s-trail", "edit", () => new EditTrailTool()),       // task 08 (TF-07)
            new Entry(RemoveTrailTool.ToolId, "s-trail", "remove", () => new RemoveTrailTool()), // task 08 (TF-07, CL-07)
            new Entry(TerrainIds.Raise, "s-raise", null, () => new RaiseLowerTool()),           // task 15 (TB-01)
            new Entry(TerrainIds.Flatten, "s-flatten", null, () => new FlattenTool()),
            new Entry(TerrainIds.Smooth, "s-smooth", null, () => new SmoothTool()),
            new Entry(TerrainIds.Slope, "s-slope", null, () => new SlopeTool()),
            new Entry(PondTool.ToolId, "s-pond", null, () => new PondTool()),                    // task 4.14 (PD-01…04)
            new Entry(DamTool.ToolId, "s-dam", null, () => new DamTool()),                       // task 4.14 (PD-05…07)
            new Entry(WaterSourceTool.ToolId, "s-source", null, () => new WaterSourceTool()),    // task 4.14 (WS-01, LK-02)
            new Entry(EditWaterTool.ToolId, "s-pond", "edit", () => new EditWaterTool()),
            new Entry(RemoveWaterTool.ToolId, "s-pond", "remove", () => new RemoveWaterTool()),  // task 4.14 (PD-08)
            new Entry(PumpHouseTool.ToolId, "s-pump", null, () => new PumpHouseTool()),          // task 4.15 (HY-01, HY-05 v2)
            new Entry(WaterLineTool.ToolId, "s-pipe", null, () => new WaterLineTool()),          // task 4.15 (HY-01…04)
            new Entry(InlinePumpTool.ToolId, "s-pump", "inline", () => new InlinePumpTool()),
            new Entry(SnowGunTool.ToolId, "s-gun", null, () => new SnowGunTool()),               // task 4.15 (SG-01…04, SM-02)
            new Entry(CheckNetworkTool.ToolId, "s-check", null, () => new CheckNetworkTool()),   // task 4.15 (HY-09)
            new Entry(PlaceBuildingTool.GarageId, "s-hammer", null, () => new PlaceBuildingTool(Domain.Design.BuildingKind.Garage)),        // task 4.32 (BP-01…08)
            new Entry(PlaceBuildingTool.PatrolHutId, "s-lodge", null, () => new PlaceBuildingTool(Domain.Design.BuildingKind.PatrolHut)),
        };

        public static IReadOnlyList<Entry> All => Entries;

        public static bool IsLive(string id) => Find(id, out _);

        public static bool Find(string id, out Entry entry)
        {
            foreach (var e in Entries)
                if (e.Id == id) { entry = e; return true; }
            entry = default;
            return false;
        }

        /// <summary>Adds or replaces a tool (tasks 08–10, and tests' fake tools). Returns a handle that undoes it.</summary>
        public static IDisposable Register(string id, string glyph, string badge, Func<IDesignTool> make)
        {
            int at = Entries.FindIndex(e => e.Id == id);
            var old = at >= 0 ? Entries[at] : (Entry?)null;
            var entry = new Entry(id, glyph, badge, make);
            if (at >= 0) Entries[at] = entry; else Entries.Add(entry);
            return new Undo(() =>
            {
                int i = Entries.FindIndex(e => e.Id == id);
                if (i < 0) return;
                if (old.HasValue) Entries[i] = old.Value; else Entries.RemoveAt(i);
            });
        }

        sealed class Undo : IDisposable
        {
            Action _a;
            public Undo(Action a) { _a = a; }
            public void Dispose() { _a?.Invoke(); _a = null; }
        }
    }
}
