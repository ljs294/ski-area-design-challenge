using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Edits;

namespace MountainPlanner.Domain.Design
{
    /// <summary>One revision of the design: what the UI reads (snapshots out).</summary>
    public readonly struct DesignSnapshot
    {
        public readonly long Revision;
        public readonly DesignDocument Document;
        /// <summary>The committed terrain edits that go with this design (task 05, TE2), never null.</summary>
        public readonly TerrainEdits Terrain;
        /// <summary>Counts up whenever <see cref="Terrain"/> changes; never reused (CF-03).</summary>
        public readonly long TerrainRevision;

        public DesignSnapshot(long revision, DesignDocument document) : this(revision, document, TerrainEdits.Empty, 0) { }

        public DesignSnapshot(long revision, DesignDocument document, TerrainEdits terrain, long terrainRevision)
        {
            Revision = revision;
            Document = document;
            Terrain = terrain ?? TerrainEdits.Empty;
            TerrainRevision = terrainRevision;
        }
    }

    /// <summary>
    /// The session's design: the current snapshot, and undo and redo as stacks of earlier immutable documents (CF-05),
    /// so a restore is exact by construction. Commands come in through <see cref="Submit"/>; nothing else changes the
    /// design. Every change, an undo or redo included, gets a new revision number that is never reused, so a result
    /// computed for an older revision can never pass as current (CF-03). Owner ruling P3-03 Q1: 100 steps, kept for
    /// the session only, cleared by <see cref="Load"/>. Not thread-safe: the main thread owns it.
    ///
    /// Each step also holds the terrain edits that went with its document (owner ruling P3-05 TE2), so undo and redo
    /// restore heights and trees exactly by switching edit sets (CF-05, CL-07); the terrain pipeline rebuilds only the
    /// tiles that differ (<see cref="TerrainEdits.Changed"/>).
    /// </summary>
    public sealed class DesignHistory
    {
        public const int UndoDepth = 100;

        readonly List<Step> _undo = new List<Step>();
        readonly List<Step> _redo = new List<Step>();

        public long Revision { get; private set; }
        public DesignDocument Document { get; private set; }
        /// <summary>The committed terrain edits (GR-09); empty for a new area.</summary>
        public TerrainEdits Terrain { get; private set; } = TerrainEdits.Empty;
        /// <summary>The terrain revision analyses are stamped with (CF-03): it moves on whenever <see cref="Terrain"/> changes.</summary>
        public long TerrainRevision { get; private set; } = 1;
        public DesignSnapshot Current => new DesignSnapshot(Revision, Document, Terrain, TerrainRevision);

        /// <summary>Raised after every change with the new snapshot.</summary>
        public event Action<DesignSnapshot> Changed;

        /// <summary>
        /// BB36 (owner, 2026-12-10: a save is a hard line): counts the player's saves this session (<see cref="Settle"/>).
        /// A step from before the latest one holds ground made over an older settled ground, so moving to it rebuilds its
        /// design's ground from the current edits (<see cref="Rebase"/>) instead of restoring its own: the work goes, its
        /// ground and trees stay.
        /// </summary>
        public int Settles { get; private set; }
        int _currentSettle;

        /// <summary>
        /// BB36: the ground for <c>document</c> rebuilt from <c>current</c> over the settled ground (the session's
        /// earthwork: rebuild and accept). Null: undo and redo restore each step's own edits, as before.
        /// </summary>
        public Func<DesignDocument, TerrainEdits, TerrainEdits> Rebase { get; set; }

        /// <summary>
        /// Bug Bash 2, BB126 (links refreshed by every edit): after a command that touched the trails, the saved trails read
        /// again against the design's geometry in the same undo step (the app's: <see cref="TrailLines.Relink"/> over the
        /// sections it works out for the document given). Null, or the same document back, keeps what the command left.
        /// </summary>
        public Func<DesignDocument, DesignDocument> MendTrails { get; set; }

        /// <summary>
        /// BB36: the ground as of the player's last save (or the opened save's): taking work away never goes below it.
        /// Empty for a new area.
        /// </summary>
        public TerrainEdits Settled { get; private set; } = TerrainEdits.Empty;

        /// <summary>BB36: the lift lanes settled with it (CL-10: their trees stay cut).</summary>
        public IReadOnlyList<SettledLane> SettledLanes { get; private set; } = Array.Empty<SettledLane>();

        /// <summary>Raised after <see cref="Settle"/> or <see cref="Load"/> changed the settled ground (the earthwork takes it).</summary>
        public event Action SettledChanged;

        /// <summary>
        /// BB36: the player saved <paramref name="ground"/> (null: the current edits): it is now settled with every built
        /// lift's lane, and the steps before it are behind the line.
        /// </summary>
        public void Settle(TerrainEdits ground = null)
        {
            Settled = ground ?? Terrain;
            SettledLanes = LiftLanes.Settle(SettledLanes, Document);
            Settles++;
            _currentSettle = Settles;
            SettledChanged?.Invoke();
        }

        public DesignHistory(DesignDocument document, long firstRevision = 1)
        {
            Document = document ?? throw new ArgumentNullException(nameof(document));
            Revision = firstRevision;
        }

        /// <summary>How many times <see cref="Load"/> has replaced the design (task 08: the earthwork learns a loaded design again).</summary>
        public int Loads { get; private set; }

        public bool CanUndo => _undo.Count > 0;
        public bool CanRedo => _redo.Count > 0;
        public int UndoCount => _undo.Count;
        public int RedoCount => _redo.Count;
        /// <summary>The label of the change Undo would take back ("Add trail"), or null.</summary>
        public string UndoLabel => CanUndo ? _undo[_undo.Count - 1].Label : null;
        public string RedoLabel => CanRedo ? _redo[_redo.Count - 1].Label : null;

        /// <summary>
        /// Runs a command against the current revision. A command made against any other revision is rejected as
        /// stale (CF-05), which also turns away a second confirmation in the same tick (CF-04): the first one moved
        /// the revision on. A rejected command changes nothing, not even the revision.
        /// </summary>
        public CommandResult Submit(DesignCommand command) => Submit(command, null);

        /// <summary>
        /// Runs a command that also changes the ground: <paramref name="terrain"/> is the complete edit set once it is
        /// applied (Break ground's grading and clearing, a deletion's restore). Null keeps the current edits. Undo puts
        /// back both the document and the edits.
        /// </summary>
        public CommandResult Submit(DesignCommand command, TerrainEdits terrain) => Submit(command, terrain, null, null);

        /// <summary>
        /// BB104: the same, for a command the caller has already tried on <paramref name="triedOn"/> (a tool's look at what
        /// it would do): when that is still this very document, its result <paramref name="tried"/> is taken instead of
        /// running the command a second time (a command is a pure function of the document).
        /// </summary>
        public CommandResult Submit(DesignCommand command, TerrainEdits terrain, DesignDocument triedOn, CommandResult tried)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            if (command.BaseRevision != Revision)
                return CommandResult.Reject(Document, RejectionCode.Stale,
                    $"The design changed since this was made (revision {command.BaseRevision}, now {Revision}).");
            var result = tried != null && ReferenceEquals(triedOn, Document) ? tried : command.Apply(Document);
            if (!result.Accepted) return result;
            var next = result.Document;
            if (MendTrails != null && next.Lines.Count > 0 && next.TrailsDifferFrom(Document))
            {
                var mended = MendTrails(next);
                if (mended != null && !ReferenceEquals(mended, next))
                    result = CommandResult.Accept(TrailLines.HandDown(Document, mended), result.Created);
            }
            Push(_undo, new Step(Document, Terrain, command.Label, _currentSettle));
            _redo.Clear();
            _currentSettle = Settles;
            Move(result.Document, terrain ?? Terrain);
            return result;
        }

        /// <summary>
        /// BB126 (repair on open): puts <paramref name="document"/>, the same design read again (nothing the player sees
        /// changes), in place of the current one while the design is still at <paramref name="revision"/>. No undo step, as
        /// a load makes none; a new revision, as every change gets (CF-03). False, and nothing changes, when it moved on.
        /// </summary>
        public bool Amend(long revision, DesignDocument document)
        {
            if (document == null || revision != Revision || ReferenceEquals(document, Document)) return false;
            Move(document, Terrain);
            return true;
        }

        public bool Undo()
        {
            if (!CanUndo) return false;
            var step = Pop(_undo);
            Push(_redo, new Step(Document, Terrain, step.Label, _currentSettle));
            Move(step.Document, TerrainOf(step));
            return true;
        }

        public bool Redo()
        {
            if (!CanRedo) return false;
            var step = Pop(_redo);
            Push(_undo, new Step(Document, Terrain, step.Label, _currentSettle));
            Move(step.Document, TerrainOf(step));
            return true;
        }

        /// <summary>
        /// Replaces the design (a load or a new area), with its saved terrain edits, and clears undo and redo. BB36: the
        /// settled ground is <paramref name="settled"/> (null: the edits themselves, as a save the player made holds) with
        /// <paramref name="lanes"/> (null: every built lift's lane).
        /// </summary>
        public void Load(DesignDocument document, TerrainEdits terrain = null, TerrainEdits settled = null, IReadOnlyList<SettledLane> lanes = null)
        {
            Loads++;
            _undo.Clear();
            _redo.Clear();
            _currentSettle = Settles;
            if (document == null) throw new ArgumentNullException(nameof(document));
            Settled = settled ?? terrain ?? TerrainEdits.Empty;
            SettledLanes = lanes ?? LiftLanes.Records(document);
            SettledChanged?.Invoke();
            Move(document, terrain ?? TerrainEdits.Empty);
        }

        /// <summary>The stamp an analysis started now carries (CF-03).</summary>
        public AnalysisStamp Stamp(long terrainRevision, long inputSequence) => new AnalysisStamp(Revision, terrainRevision, inputSequence);

        /// <summary>The stamp an analysis started now carries, against the current terrain revision (CF-03).</summary>
        public AnalysisStamp Stamp(long inputSequence) => new AnalysisStamp(Revision, TerrainRevision, inputSequence);

        void Move(DesignDocument next, TerrainEdits terrain)
        {
            Document = next;
            Revision++;
            if (!ReferenceEquals(terrain, Terrain))
            {
                Terrain = terrain;
                TerrainRevision++;
            }
            Changed?.Invoke(Current);
        }

        // BB36: a step's own edits, or, from before the latest save, its design's ground rebuilt over the settled ground.
        TerrainEdits TerrainOf(Step step)
        {
            var terrain = step.Settle == Settles || Rebase == null ? step.Terrain : Rebase(step.Document, Terrain) ?? step.Terrain;
            _currentSettle = Settles;
            return terrain;
        }

        static void Push(List<Step> stack, Step step)
        {
            if (stack.Count == UndoDepth) stack.RemoveAt(0);
            stack.Add(step);
        }

        static Step Pop(List<Step> stack)
        {
            var step = stack[stack.Count - 1];
            stack.RemoveAt(stack.Count - 1);
            return step;
        }

        readonly struct Step
        {
            public readonly DesignDocument Document;
            public readonly TerrainEdits Terrain;
            public readonly string Label;
            /// <summary>BB36: the save count its edits were made under (<see cref="Settles"/>).</summary>
            public readonly int Settle;
            public Step(DesignDocument document, TerrainEdits terrain, string label, int settle) { Document = document; Terrain = terrain; Label = label; Settle = settle; }
        }
    }

    /// <summary>
    /// What an analysis (a grading preview, a tower layout, a trail's rating) was computed against (CF-03): the design
    /// revision, the terrain revision (task 05 owns it) and the tool's own input sequence (its cursor or stroke count).
    /// A result whose stamp isn't the current one is dropped, never merged.
    /// </summary>
    public readonly struct AnalysisStamp : IEquatable<AnalysisStamp>
    {
        public readonly long DesignRevision;
        public readonly long TerrainRevision;
        public readonly long InputSequence;

        public AnalysisStamp(long designRevision, long terrainRevision, long inputSequence)
        {
            DesignRevision = designRevision;
            TerrainRevision = terrainRevision;
            InputSequence = inputSequence;
        }

        public bool Equals(AnalysisStamp o) => DesignRevision == o.DesignRevision && TerrainRevision == o.TerrainRevision && InputSequence == o.InputSequence;
        public override bool Equals(object obj) => obj is AnalysisStamp o && Equals(o);
        public override int GetHashCode() => DesignRevision.GetHashCode() ^ (TerrainRevision.GetHashCode() * 31) ^ (InputSequence.GetHashCode() * 17);
        public static bool operator ==(AnalysisStamp a, AnalysisStamp b) => a.Equals(b);
        public static bool operator !=(AnalysisStamp a, AnalysisStamp b) => !a.Equals(b);
        public override string ToString() => $"design r{DesignRevision}, terrain r{TerrainRevision}, input {InputSequence}";
    }

    /// <summary>An analysis result with the stamp it was computed against.</summary>
    public readonly struct Stamped<T>
    {
        public readonly AnalysisStamp Stamp;
        public readonly T Value;
        public Stamped(AnalysisStamp stamp, T value) { Stamp = stamp; Value = value; }

        /// <summary>CF-03: the value, only if it was computed against <paramref name="current"/>.</summary>
        public bool TryTake(AnalysisStamp current, out T value)
        {
            if (Stamp == current)
            {
                value = Value;
                return true;
            }
            value = default;
            return false;
        }
    }
}
