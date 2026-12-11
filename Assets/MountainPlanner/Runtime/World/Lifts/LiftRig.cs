using UnityEngine;

namespace MountainPlanner.World.Lifts
{
    /// <summary>One of a lift asset's paths (<see cref="LiftRig.Paths"/>).</summary>
    [System.Serializable]
    public struct LiftPath
    {
        public string Name;
        public Vector3[] Points;
    }

    /// <summary>One of a lift asset's number tables (<see cref="LiftRig.Tables"/>).</summary>
    [System.Serializable]
    public struct LiftTable
    {
        public string Name;
        public float[] Values;
    }

    /// <summary>
    /// One head of a fixed-grip terminal (<see cref="LiftRig.Heads"/>): the player chooses which end of the lift drives,
    /// so every fixed-grip terminal carries a head for each end, and a top head comes with a 4, 6 or 8 sheave row for a
    /// gentler or sharper summit. The game shows one head at a time (<see cref="LiftRig.ShowHead"/>).
    /// </summary>
    [System.Serializable]
    public struct LiftHead
    {
        /// <summary>"bottom", "top", "top6" or "top8".</summary>
        public string Key;
        /// <summary>The end it serves: "bottom" (riders get on, the rope held down) or "top" (riders get off).</summary>
        public string End;
        /// <summary>The head the terminal was built with: shown on import, its pivots and sockets under plain names.</summary>
        public bool Default;
        /// <summary>"" for the default head, else the key and an underscore (top6_) on every one of its pivots and
        /// sockets (top6_eq_l, top6_rope_right_out).</summary>
        public string Prefix;
        /// <summary>Indices into <see cref="LiftRig.Pivots"/> of the head's pivots (its steel's fixed <c>&lt;key&gt;_head</c>
        /// pivot and its trains').</summary>
        public int[] Pivots;
        /// <summary>The sockets the head sets, by full name (the default head's plain: rope exits, chair socket).</summary>
        public string[] Sockets;
        /// <summary>Sheaves per rope in its row, or 0 where the build doesn't say.</summary>
        public int Sheaves;
        /// <summary>The row's arc ("flat", "breakover", "station"), or empty.</summary>
        public string Arc;
        /// <summary>The rope's angle leaving the row at rest, degrees (up +), or NaN where the build doesn't say.</summary>
        public float RopeExitDeg;
    }

    /// <summary>
    /// The attachment points of an imported lift asset (terminal, chair, tower piece or snow gun), filled by Mountain
    /// Planner ▸ Import Lifts. The prefab's local frame is the lift frame: +Z along the line toward the other
    /// terminal, +X to the right looking along +Z, +Y up; the origin is the mast centreline at the 0.00
    /// load/unload level (a chair's origin is its grip on the rope). A snow gun's origin is on its mast (the stick
    /// gun) or under its tripod's pivot (the ground gun) at grade, and +Z is the way it fires.
    ///
    /// Moving parts (bullwheel, sheaves) sit under pivot transforms whose origins are on the real axles;
    /// a future simulation spins a pivot about <see cref="PivotAxes"/> (local). They are static for now. A snow
    /// gun's one moving part is hinged: its lance (stick gun) or its gun (ground gun) tilts about the pivot to aim;
    /// turning the whole gun about +Y is the placement's yaw.
    ///
    /// Posable parts (task P3-07): pivots nest (<see cref="PivotParents"/>), so the game can pose a sheave train level by
    /// level from the rope (equaliser, yokes, rockers, sheaves) and a chair's grip along the rope with its hanger
    /// plumb. Each pivot's transform is a child of its parent pivot's, and at rest every pivot has the identity
    /// rotation.
    /// </summary>
    public sealed class LiftRig : MonoBehaviour
    {
        public string AssetId;
        /// <summary>"terminal", "terminal_footing", "chair", "tower_head", "tower_mast", "tower_base", "snowgun" or "fangun"
        /// (budgets.json kind; others too: the carriers, the carpet's parts).</summary>
        public string Kind;
        /// <summary>The maker's code name (Sessellift, SLE); never a real maker (decision LP3).</summary>
        public string Maker;
        public string CatalogName;
        public Transform[] Pivots;
        public Vector3[] PivotAxes;
        /// <summary>Index into <see cref="Pivots"/> of each pivot's parent pivot, or -1 for none (indexed like Pivots).</summary>
        public int[] PivotParents;
        /// <summary>True where a pivot's part swings about a pin off its middle (a train's yoke, a gun's lance) rather
        /// than turning centred on its axle (indexed like Pivots).</summary>
        public bool[] PivotHinged;
        /// <summary>Safe turn from the rest pose in degrees, (min, max), for Quaternion.AngleAxis(angle, PivotAxes[i]):
        /// beyond it a part meets the structure or a neighbour (the build's clash sweep; wheels get the whole turn).</summary>
        public Vector2[] PivotRange;
        public Transform[] Sockets;
        /// <summary>Renderers whose material carries the player's livery colour (the drive hood).</summary>
        public Renderer[] LiveryRenderers;
        /// <summary>Index into <see cref="Pivots"/> of the pivot each one turns with in the world, whatever its parents do
        /// (a walkway on its links follows its train, G8), or -1 (indexed like Pivots).</summary>
        public int[] PivotFollows;
        /// <summary>
        /// Polylines the game follows, in the prefab's frame (LT41): a detachable terminal's <c>chairs</c>, the way a
        /// carrier's grip runs round the station on its rail, from where it leaves the rope to where it rejoins it.
        /// </summary>
        public LiftPath[] Paths;
        /// <summary>A fixed-grip terminal's heads (drive at either end), the default first; empty for every other asset.
        /// Only the shown head's pivots are active.</summary>
        public LiftHead[] Heads;
        /// <summary>True where a pivot's part turns freely about its axis, round and round (a fan gun's propeller, task
        /// 4.33; indexed like Pivots). Null on a prefab imported before it: nothing spins.</summary>
        public bool[] PivotSpins;
        /// <summary>The build's own numbers for the asset (lifts.json <c>dims</c>: mm, or degrees where the name says a tilt),
        /// by name (<see cref="Dim"/>): a fan gun carriage's tilt range and rest (task 4.33). Null on older prefabs.</summary>
        public string[] DimNames;
        public float[] DimValues;
        /// <summary>The socket each aimed part points at (lifts.json <c>aimAt</c>: a groomer's rams and links, task 4.33
        /// build 4), as an index into <see cref="Sockets"/>, or -1 (indexed like Pivots). Null on older prefabs: nothing
        /// is aimed by the rig's own data (the fan gun's spring is aimed by name).</summary>
        public int[] PivotAimsAt;
        /// <summary>The build's number tables by name (lifts.json <c>tables</c>, <see cref="Table"/>): a groomer's blade
        /// linkage, the yoke's turn against the lift's. Null on older prefabs.</summary>
        public LiftTable[] Tables;

        /// <summary>The socket pivot <paramref name="i"/>'s part points at (<see cref="PivotAimsAt"/>), or null.</summary>
        public Transform AimsAt(int i) =>
            PivotAimsAt != null && i >= 0 && i < PivotAimsAt.Length && PivotAimsAt[i] >= 0 && PivotAimsAt[i] < Sockets.Length ? Sockets[PivotAimsAt[i]] : null;

        /// <summary>One of the build's number tables (<see cref="Tables"/>), or null where the asset has none by that name.</summary>
        public float[] Table(string name)
        {
            if (Tables == null) return null;
            for (int i = 0; i < Tables.Length; i++)
                if (string.Equals(Tables[i].Name, name, System.StringComparison.Ordinal)) return Tables[i].Values;
            return null;
        }

        /// <summary>True when pivot <paramref name="i"/>'s part spins freely (<see cref="PivotSpins"/>).</summary>
        public bool Spins(int i) => PivotSpins != null && i >= 0 && i < PivotSpins.Length && PivotSpins[i];

        /// <summary>One of the build's numbers (<see cref="DimNames"/>), or <paramref name="fallback"/> where the asset has none.</summary>
        public float Dim(string name, float fallback)
        {
            if (DimNames == null || DimValues == null) return fallback;
            for (int i = 0; i < DimNames.Length && i < DimValues.Length; i++)
                if (string.Equals(DimNames[i], name, System.StringComparison.Ordinal)) return DimValues[i];
            return fallback;
        }

        /// <summary>The head shown now: its index into <see cref="Heads"/>, or -1 (no heads).</summary>
        public int ShownHead = -1;

        /// <summary>Shows the head <paramref name="key"/> and hides every other (their pivots inactive); false, and nothing
        /// changed, when the asset has no such head.</summary>
        public bool ShowHead(string key)
        {
            int shown = Heads == null ? -1 : System.Array.FindIndex(Heads, h => h.Key == key);
            if (shown < 0) return false;
            for (int h = 0; h < Heads.Length; h++)
                if (h != shown) foreach (int p in Heads[h].Pivots) Pivots[p].gameObject.SetActive(false);
            foreach (int p in Heads[shown].Pivots) Pivots[p].gameObject.SetActive(true);
            ShownHead = shown;
            return true;
        }

        /// <summary>A socket as the shown head has it, by its plain name (rope_right_out): the head's own, else the body's
        /// (rope_right_bw); null where only a hidden head has one (the default head's rope_right_hold).</summary>
        public Transform HeadSocket(string name) => HeadSocket(ShownHead, name);

        /// <summary>The head <paramref name="key"/>'s index into <see cref="Heads"/>, or -1 (no such head, or null).</summary>
        public int HeadIndex(string key) => key == null || Heads == null ? -1 : System.Array.FindIndex(Heads, h => h.Key == key);

        /// <summary>A socket as head <paramref name="head"/> (an index into <see cref="Heads"/>, -1 for the asset as built) has it,
        /// shown or not: a prefab's measurements for any of its heads (LD9).</summary>
        public Transform HeadSocket(int head, string name)
        {
            if (head < 0 || Heads[head].Default) return Socket(name);
            var own = Socket(Heads[head].Prefix + name);
            if (own != null) return own;
            foreach (var h in Heads)
                if (h.Default && System.Array.IndexOf(h.Sockets, name) >= 0) return null;
            return Socket(name);
        }

        /// <summary>A named path's points, or null.</summary>
        public Vector3[] Path(string name)
        {
            if (Paths == null) return null;
            foreach (var p in Paths) if (p.Name == name) return p.Points;
            return null;
        }

        public Transform Socket(string name) => Find(Sockets, ref _namedSockets, ref _socketNames, "_socket_" + name);

        public Transform Pivot(string name) => Find(Pivots, ref _namedPivots, ref _pivotNames, "_pivot_" + name);

        // Task 4.26 BB18: the names, read once per placed rig (Unity makes a new string for every name read, and a tower drag's
        // redraw looked sockets up by name dozens of times a head). Matched ordinally: the names are ASCII identifiers.
        [System.NonSerialized] Transform[] _namedSockets, _namedPivots;
        [System.NonSerialized] string[] _socketNames, _pivotNames;

        static Transform Find(Transform[] items, ref Transform[] seen, ref string[] names, string suffix)
        {
            if (items == null) return null;
            if (!ReferenceEquals(items, seen) || names == null || names.Length != items.Length)
            {
                seen = items;
                names = new string[items.Length];
                for (int i = 0; i < items.Length; i++) names[i] = items[i] != null ? items[i].name : null;
            }
            for (int i = 0; i < items.Length; i++)
                if (names[i] != null && items[i] != null && names[i].EndsWith(suffix, System.StringComparison.Ordinal)) return items[i];
            return null;
        }
    }
}
