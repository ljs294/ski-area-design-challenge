using System;
using System.Collections.Generic;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Edits;
using MountainPlanner.Domain.Geo;
using MountainPlanner.Presentation.Buildings;
using MountainPlanner.World.Buildings;
using MountainPlanner.World.Lifts;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MountainPlanner.Presentation.Lifts
{
    // Task 4.50 phase 6, slice 2 (owner 2026-11-25): every terminal ships with its operator hut, and a fixed grip's top (drive
    // or return) with its stop gate, pedestal and (raised 5 ft or more) its unload ramp; what each end gets is Domain's
    // TerminalExtras.
    public sealed partial class LiftView
    {
        /// <summary>The imported buildings (Editor BuildingImport) under Resources.</summary>
        public const string BuildingSetName = "BuildingModels";
        /// <summary>Owner 2026-11-23: a hut's front stands about 4 ft clear of the passing chairs (or the terminal).</summary>
        public const float HutClearMetres = TerminalExtrasLayout.HutClearMetres;

        static LiftModelSet _buildings;
        static bool _buildingsTried;

        /// <summary>The buildings' set, loaded once (null when not imported: the lifts draw without their extras).</summary>
        public static LiftModelSet Buildings
        {
            get
            {
                if (!_buildingsTried)
                {
                    _buildingsTried = true;
                    _buildings = Resources.Load<LiftModelSet>(BuildingSetName);
                }
                return _buildings;
            }
            set { _buildings = value; _buildingsTried = true; }
        }

        /// <summary>What each end was given in the last build (tests, captures and the log): the hut's object, and a fixed
        /// grip's top's ramp, gate and pedestal (null where there's none).</summary>
        public sealed class EndPieces
        {
            public EndExtras Extras;
            /// <summary>The terminal they belong to.</summary>
            public GameObject Terminal;
            public GameObject Hut, Ramp, Gate, Pedestal;
            /// <summary>Whether the hut is drawn mirrored (the other hand, its door on the far end from the line).</summary>
            public bool Mirrored;
            /// <summary>How far the top stood over its ground (a fixed grip's top), metres.</summary>
            public double Raise;
        }

        public EndPieces BottomExtras { get; private set; }
        public EndPieces TopExtras { get; private set; }

        GameObject Building(string id)
        {
            if (id == null) return null;
            var set = Buildings;
            return (set != null ? set.Find(id) : null) ?? Model(id);   // the T-bar's hut is a lift model
        }

        /// <summary>Places both ends' extras once the terminals stand (and the top shows the row the rope picked).</summary>
        void PlaceExtras(LiftType type, GameObject bottomGo, GameObject topGo, Func<Vector3, double> height, IHeightSource ground,
                         LocalFrame frame, Vector3 bottom, Vector3 top, LiftLivery livery)
        {
            BottomExtras = TopExtras = null;
            _spawning = PartBottom;
            BottomExtras = PlaceEnd(type, false, bottomGo, height, null, livery);
            // The ramp's 5 ft: the top's level over the ground as it stands (LF-12 v6: a top raised 5 ft or more gets no pad, so
            // its ground is what the build measured; a padded top stands level with its pad, so it shows no ramp).
            double raise = 0;
            if (topGo != null && TerminalExtras.For(type, true).UnloadEnd)
            {
                var t = frame.ToAlbers(top.x, top.z);
                var b = frame.ToAlbers(bottom.x, bottom.z);
                raise = TerminalExtras.UnloadRaise(type, ground, t.X, t.Y, b.X - t.X, b.Y - t.Y, topGo.transform.position.y);
            }
            _spawning = PartTop;
            TopExtras = PlaceEnd(type, true, topGo, height, (float)raise, livery);
        }

        readonly ExtraPose[] _poses = new ExtraPose[TerminalExtrasLayout.MaxPieces];

        // The end's pieces as TerminalExtrasLayout lays them (shared with the terminal ghost, task 4.32 BF5).
        EndPieces PlaceEnd(LiftType type, bool top, GameObject terminal, Func<Vector3, double> height, float? raise, LiftLivery livery)
        {
            var e = TerminalExtras.For(type, top);
            var pieces = new EndPieces { Extras = e, Terminal = terminal, Raise = raise ?? 0 };
            if (terminal == null) return pieces;
            int n = TerminalExtrasLayout.Lay(type, top, terminal.transform, terminal.GetComponent<LiftRig>(), height, raise ?? 0, Building, _poses);
            for (int i = 0; i < n; i++)
            {
                var p = _poses[i];
                var go = SpawnExtra(p.Prefab, p.Position, p.Rotation, p.Building, livery);
                if (p.Mirrored) go.transform.localScale = new Vector3(1, 1, -1);
                if (p.HideLegs) foreach (var r in go.GetComponentsInChildren<Renderer>(true)) if (r.name.Contains("_legs_")) r.enabled = false;
                switch (p.Role)
                {
                    case ExtraRole.Hut: pieces.Hut = go; pieces.Mirrored = p.Mirrored; break;
                    case ExtraRole.Ramp: pieces.Ramp = go; break;
                    case ExtraRole.Gate: pieces.Gate = go; break;
                    case ExtraRole.Pedestal: pieces.Pedestal = go; break;
                }
            }
            return pieces;
        }

        GameObject SpawnExtra(GameObject prefab, Vector3 position, Quaternion rotation, bool building, LiftLivery livery)
        {
            var go = Object.Instantiate(prefab, position, rotation, Root.transform);
            _partOf[go] = _spawning;
            if (building) _materials?.ApplyPlain(go, _hutsInUse);
            else _materials?.Apply(go, livery);
            // Slice 3: a building with lights glows by its schedules (BuildingGlow), in use while the lift runs.
            var lights = go.GetComponent<BuildingLights>();
            if (lights != null) go.AddComponent<BuildingGlowState>().Init(lights, _hutsInUse);
            return go;
        }

        bool _hutsInUse;

        /// <summary>Whether the huts are in use (task 4.50 slice 3: the lift is running, so their windows and downlights
        /// glow as the light fails; after closing only the door sconces burn). Swaps the huts' lit and dark material
        /// copies, only when it changes; a rebuilt lift's huts start in this state.</summary>
        public bool HutsInUse
        {
            get => _hutsInUse;
            set
            {
                if (_hutsInUse == value) return;
                _hutsInUse = value;
                foreach (var end in new[] { BottomExtras, TopExtras })
                {
                    if (end?.Hut == null) continue;
                    if (end.Hut.GetComponent<BuildingLights>() != null) _materials?.ApplyPlain(end.Hut, value);
                    var state = end.Hut.GetComponent<BuildingGlowState>();
                    if (state != null) state.InUse = value;
                }
            }
        }
    }
}
