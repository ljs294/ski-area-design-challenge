using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Persistence.Saves;

namespace MountainPlanner.App
{
    /// <summary>
    /// Bug Bash 2, BB126 (grooming per trail): the simulation's trails are the player's trails, known by
    /// <see cref="ResolvedTrail.UnitId"/>. Everything on the screen that reads a snapshot's trail id asks here which
    /// trail it is; an id no trail has (before the trails are worked out, or a scripted design) is a painted run's.
    /// </summary>
    public sealed partial class MountainViewer
    {
        TrailSections _simTrailSections;
        readonly Dictionary<ulong, ResolvedTrail> _simTrailById = new Dictionary<ulong, ResolvedTrail>();

        /// <summary>The player's built trail the simulation knows by <paramref name="simId"/>, or null.</summary>
        ResolvedTrail SimTrail(ulong simId)
        {
            if (!ReferenceEquals(_sections, _simTrailSections))
            {
                _simTrailSections = _sections;
                _simTrailById.Clear();
                foreach (var t in TrailUnits.Built(_sections)) _simTrailById[t.UnitId] = t;
            }
            return _simTrailById.TryGetValue(simId, out var trail) ? trail : null;
        }

        /// <summary>The name the player knows a simulation trail by (the trail's, else the painted run's), or null.</summary>
        string SimTrailName(ulong simId)
        {
            var t = SimTrail(simId);
            if (t != null && !string.IsNullOrEmpty(t.Name)) return t.Name;
            return Design?.Document?.FindTrail(new TrailId(simId))?.Name;
        }

        /// <summary>The id the simulation knows a trail row (or a painted run) by.</summary>
        ulong SimIdOfRow(ulong rowId)
        {
            var t = TrailRowOf(rowId);
            return t != null && t.Built && t.UnitId != 0 ? t.UnitId : rowId;
        }

        /// <summary>The painted run under a network edge, or null for a path.</summary>
        static Trail RunOfEdge(Simulation.SimNetwork net, int e, DesignDocument doc)
        {
            if (net == null || doc == null || e < 0 || e >= net.EdgeRun.Length) return null;
            int r = net.EdgeRun[e];
            return r < 0 || r >= net.RunIds.Length ? null : doc.FindTrail(new TrailId(net.RunIds[r]));
        }

        /// <summary>
        /// BB126 (links refreshed by every edit): a trail edit's saved trails read again against the network's geometry, in
        /// the same undo step (<see cref="DesignHistory.MendTrails"/>). Before the first network there is no geometry: the
        /// document goes as the command left it, and the next edit reads it again.
        /// </summary>
        DesignHistory _trailsReadHistory;
        int _trailsReadForLoad = -1;

        /// <summary>
        /// BB126 (repair on open): the first trails worked out for an opened design read its saved trails again, so a save
        /// made before links were kept current (the owner's: Larry's and OMotM ended at landings that had moved) starts
        /// clean. Nothing the player sees changes and a clean save stays clean; the next save writes it. Once a load.
        /// </summary>
        void ReadTrailsAgainOnOpen(DesignDocument doc, TrailSections sections)
        {
            var history = _edits?.History;
            if (history == null || sections == null || (ReferenceEquals(history, _trailsReadHistory) && history.Loads == _trailsReadForLoad)) return;
            if (!ReferenceEquals(doc, history.Document)) return;   // an edit came first: the next network, for the design now
            _trailsReadHistory = history;
            _trailsReadForLoad = history.Loads;
            var read = TrailLines.Relink(doc, sections);
            if (ReferenceEquals(read, doc)) return;
            read = TrailLines.HandDown(doc, read);
            int changed = 0;
            foreach (var line in doc.Lines)
            {
                var now = read.FindLine(line.Id);
                if (now == null || !ReferenceEquals(now, line)) changed++;
            }
            if (!history.Amend(history.Revision, read)) return;
            if (ReferenceEquals(OpenDesign.Current?.History, history)) OpenDesign.Current.ReadAgain(doc);
            UnityEngine.Debug.Log($"[Trails] read again on open: {changed} of {doc.Lines.Count} saved trails named their ends as they are now");
        }

        DesignDocument MendTrailLinks(DesignDocument doc)
        {
            var geometry = _netGeometry;
            if (geometry == null || doc == null) return doc;
            try
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                var mended = TrailLines.Relink(doc, TrailSections.Build(doc, geometry));
                if (!ReferenceEquals(mended, doc))
                    UnityEngine.Debug.Log($"[Trails] saved trails read again after the edit: {mended.Lines.Count} of {doc.Lines.Count} kept, {watch.Elapsed.TotalMilliseconds:F0} ms");
                return mended;
            }
            catch (System.Exception e)
            {
                UnityEngine.Debug.LogException(e);
                return doc;
            }
        }
    }
}
