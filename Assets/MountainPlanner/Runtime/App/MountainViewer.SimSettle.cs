using MountainPlanner.Domain.Design;
using MountainPlanner.Simulation;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Task 4.34, the settle gate: a game's clock stays held until every input its design gives the worker is in. Those inputs
    /// are the design with its network, the trails' snow layout, the grooming, the mowing and the snowmaking network. A reopened
    /// save already waited for its network and layout (4.07 B1 part 2c). A new game's clock started without them, and they
    /// landed mid-skip at whatever tick the frame delivered them. So the same design, seed and date gave different bytes from
    /// run to run, and no headless run could match one. Held, each lands at tick 0 in the same order. A minute at most, as
    /// the other waits: then the clock starts without what is still missing, and says so.
    /// </summary>
    public sealed partial class MountainViewer
    {
        const float SettleWaitSeconds = 60;
        float _settleFrom = -1;
        bool _settleGaveUp, _settleSaid;
        /// <summary>The last design sent to the worker carried its network (or needs none).</summary>
        bool _simSentNetworked;
        /// <summary>The trails' layout failed to build (the clock doesn't wait for it).</summary>
        bool _trailSnowFailed;

        /// <summary>A new world: the gate starts again.</summary>
        void ResetSettle()
        {
            _settleFrom = Time.unscaledTime;
            _settleGaveUp = false;
            _settleSaid = false;
            _trailSnowFailed = false;
        }

        static bool HasBuiltWork(DesignDocument doc)
        {
            if (doc == null) return false;
            foreach (var l in doc.Lifts) if (l.Stage == WorkStage.Built) return true;
            foreach (var t in doc.Trails) if (t.Stage == WorkStage.Built) return true;
            return false;
        }

        static bool HasBuiltTrails(DesignDocument doc)
        {
            if (doc == null) return false;
            foreach (var t in doc.Trails) if (t.Stage == WorkStage.Built) return true;
            return false;
        }

        /// <summary>
        /// While held, the grooming and mowing go after the design's network, its trails and their snow layout, so they land
        /// in the same order every run (each frame's sends follow the jobs' timing otherwise).
        /// </summary>
        bool DesignInputsAhead
        {
            get
            {
                if (_simHoldReleased || _settleGaveUp) return false;
                var doc = _simSent.Document;
                if (HasBuiltWork(doc) && (NetworkBusy || SimGraphFor(doc) == null || !_simSentNetworked)) return true;
                if (!HasBuiltTrails(doc)) return false;
                if (_sections == null) return true;
                return !SnowTerrainFailed && _trailSnowSentHash == 0 && !_trailSnowFailed;
            }
        }

        /// <summary>What the gate still waits for, or null (everything is in, or the wait gave up).</summary>
        string SettleMissing()
        {
            if (_settleGaveUp || _sim == null) return null;
            var doc = _simSent.Document;
            if (doc == null) return _editsStarting ? "the design" : null;
            if (!_simWeatherPointsSent && !CoverDone) return "the weather's points";
            if (HasBuiltWork(doc))
            {
                if (NetworkBusy || SimGraphFor(doc) == null) return "the network";
                if (!_simSentNetworked) return "the design's network";
                if (HasBuiltTrails(doc) && _sections == null) return "the trails";
            }
            if (HasBuiltTrails(doc) && _simSnowTerrainSent && _trailSnowSentHash == 0 && !_trailSnowFailed) return "the trails' snow layout";
            if (_groomSent == null || !ReferenceEquals(_groomDoc, doc) || !ReferenceEquals(_groomSections, _sections)) return "the grooming";
            if (_mowSent == null || !ReferenceEquals(_mowDoc, doc) || !ReferenceEquals(_mowSections, _sections)) return "the mowing";
            if (!_simSnowNetSent || (DesignHasSnow && _snowNetBuilt == null)) return "the snowmaking network";
            return null;
        }

        /// <summary>The clock still waits for a design input (part of <see cref="SimInputsMissing"/>).</summary>
        bool DesignInputsMissing
        {
            get
            {
                string missing = SettleMissing();
                if (missing == null)
                {
                    if (!_settleSaid && _settleFrom >= 0 && _sim != null)
                    {
                        _settleSaid = true;
                        Debug.Log($"[Simulation] the design's inputs are in after {Time.unscaledTime - _settleFrom:F1} s: the clock may start");
                    }
                    return false;
                }
                if (_settleFrom >= 0 && Time.unscaledTime - _settleFrom < SettleWaitSeconds) return true;
                Debug.LogWarning($"[Simulation] {missing} didn't come in {SettleWaitSeconds:F0} s; the clock starts without it");
                _settleGaveUp = true;
                return false;
            }
        }
    }
}
