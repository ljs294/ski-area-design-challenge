using MountainPlanner.World.Lifts;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MountainPlanner.Presentation.Lifts
{
    /// <summary>
    /// Task 4.33 build 4: a groomer built from one or two lift assets, the machine (<c>skogkatt_800</c>: hull, cab, tracks,
    /// blade and tiller) and, on the winch machine, its winch (<c>skogkatt_800_winch</c>) on the body's <c>winch</c>
    /// socket. The winch's renderers join the body's LODGroup (<see cref="LiftLods"/>), so the whole machine switches
    /// detail together.
    ///
    /// Its parts move as the real ones do. <see cref="Set"/> holds a part at an angle inside its measured stops and
    /// <see cref="Apply"/> poses the machine: the blade's yoke follows the lift by the build's linkage table, so the blade
    /// stays upright, and every ram's barrel and rod turn on their pins to point at each other (the rig's aim sockets).
    /// <see cref="Drive"/> rolls each track on its own by the distance it has run: the grouser bars travel round the
    /// track in the shader (LiftStructure's _TRACK_ROLL, one number a track in a property block), the road wheels and
    /// idler turn by distance over radius and the sprocket by one tooth a bar, so teeth and bars stay meshed.
    /// <see cref="SpinTiller"/> turns the tiller's shaft. Set, Apply, Drive and SpinTiller allocate nothing.
    ///
    /// The winch's boom rests low over the cab, so as the turret leaves its rest the boom is lifted to
    /// <see cref="BoomClear"/> at least, as a driver lifts it before swinging: it clears the roof's lamps and the rear
    /// lamp mast all the way round (<see cref="BoomDegrees"/> is where it stands).
    /// </summary>
    public sealed class Snowcat : MonoBehaviour
    {
        public const string Body = "skogkatt_800", Winch = "skogkatt_800_winch";
        /// <summary>The body's socket the winch's turret ring sits on.</summary>
        public const string WinchSocket = "winch";
        /// <summary>The red the machine wears until the player can choose a groomer's colour (owner, 2026-12-09).</summary>
        public static readonly Color Red = new Color32(0xD2, 0x26, 0x1C, 0xFF);

        /// <summary>The parts a groomer's driver moves.</summary>
        public enum Part
        {
            BladeLift, BladeAngle, BladeTilt, WingLeft, WingRight,
            TillerLift, TillerRoll, FinisherLeft, FinisherRight,
            WinchTurn, BoomPitch,
        }

        public const int PartCount = 11;
        static readonly string[] Pivots =
        {
            "blade_lift", "blade_angle", "blade_tilt", "blade_wing_l", "blade_wing_r",
            "tiller_lift", "tiller_roll", "tiller_fin_l", "tiller_fin_r",
            "winch_turret", "winch_boom",
        };
        static readonly string[] Names =
        {
            "blade lift", "blade angle", "blade tilt", "blade left wing", "blade right wing",
            "tiller lift", "tiller roll", "tiller left finisher", "tiller right finisher",
            "winch turn", "winch boom",
        };

        /// <summary>A part's plain name, for a readout.</summary>
        public static string Name(Part part) => Names[(int)part];

        /// <summary>What a groomer on the mountain is doing (task 4.33 Gate 4, GO-13 v2).</summary>
        public enum Work : byte { Parked, Travel, Till, Push }

        /// <summary>Where the blade's wings are usually held, degrees forward of straight (owner 2026-12-10: the blade
        /// has a bit of a curve by default): every machine starts with them there, and holds them there parked,
        /// tilling and pushing, so the blade is a shallow cup and not a straight wall.</summary>
        public const float WingSet = 25f;

        // The pose a driver holds for each job, degrees a part (the winch's two aside; Set keeps each inside its stops):
        // parked with the blade and tiller on the snow; travelling with both raised and folded; tilling with the blade
        // floating just clear and the tiller down; pushing with the blade down and angled, the tiller raised.
        static readonly float[][] WorkPoses =
        {
            new float[] { 0f, 0f, 0f, WingSet, WingSet, 0f, 0f, 0f, 0f },
            new float[] { 24f, 0f, 0f, 90f, 90f, 36f, 0f, 90f, 90f },
            new float[] { 5f, 0f, 0f, WingSet, WingSet, 0f, 0f, 0f, 0f },
            new float[] { 0f, 14f, 0f, WingSet, WingSet, 36f, 0f, 90f, 90f },
        };

        /// <summary>Where a driver holds <paramref name="part"/> for <paramref name="work"/>, degrees (0 for the winch's parts).</summary>
        public static float WorkPose(Work work, Part part) => (int)part < WorkPoses[(int)work].Length ? WorkPoses[(int)work][(int)part] : 0f;

        static readonly int TrackRollId = Shader.PropertyToID("_TrackRoll");
        static MaterialPropertyBlock _block;

        public LiftRig Rig { get; private set; }
        /// <summary>The winch's rig, or null on the plain machine.</summary>
        public LiftRig WinchRig { get; private set; }
        public bool HasWinch => WinchRig != null;
        /// <summary>The bars' mean pitch round the track, m.</summary>
        public float Pitch { get; private set; }
        /// <summary>Half the distance between the two tracks' middles, m.</summary>
        public float HalfGauge { get; private set; } = 1.289f;
        /// <summary>How far each track has run, in bars, held in one turn of the sprocket (left, right).</summary>
        public float LeftBars { get; private set; }
        public float RightBars { get; private set; }
        public bool LampsOn { get; private set; }
        /// <summary>The boom's pitch that swings clear of the roof's lamps and the rear lamp mast, degrees (the winch's
        /// <c>boomSwingPitch</c>, else 14: the model's clearance check).</summary>
        public float BoomClear { get; private set; } = 14f;
        /// <summary>Where the boom stands now, degrees: as held, or lifted to swing clear.</summary>
        public float BoomDegrees { get; private set; }

        readonly Transform[] _part = new Transform[PartCount];
        readonly Quaternion[] _partRest = new Quaternion[PartCount];
        readonly Vector3[] _partAxis = new Vector3[PartCount];
        readonly Vector2[] _range = new Vector2[PartCount];
        readonly float[] _angle = new float[PartCount];

        Transform _level;                 // the blade's yoke, which follows the lift
        Quaternion _levelRest;
        Vector3 _levelAxis;
        float[] _liftTable = System.Array.Empty<float>(), _levelTable = System.Array.Empty<float>();

        struct Aimed
        {
            public Transform Pivot, Frame, Target;
            public Quaternion Rest;
            public Vector3 Along;          // the way it points at rest, in its frame
        }

        Aimed[] _aimed = System.Array.Empty<Aimed>();

        struct Spinner
        {
            public Transform Pivot;
            public Quaternion Rest;
            public Vector3 Axis;
            public bool Sprocket;          // turns one tooth a bar; a road wheel or the idler turns by distance over radius
            public bool Left;
        }

        Spinner[] _wheels = System.Array.Empty<Spinner>();
        Transform _drum;
        Quaternion _drumRest;
        Vector3 _drumAxis;
        float _drumTurn;
        int _teeth = 14;
        float _radius = 0.2858f;          // the tyres', m
        float _leftWheels, _rightWheels;  // the road wheels' turn now, degrees
        Renderer[] _leftTrack = System.Array.Empty<Renderer>(), _rightTrack = System.Array.Empty<Renderer>();

        /// <summary>
        /// Makes a placed <paramref name="body"/> (a <c>skogkatt_800</c>) a groomer, with a copy of
        /// <paramref name="winchPrefab"/> on its winch socket, or none for the plain machine. Null (and nothing changed)
        /// when the body has no rig.
        /// </summary>
        public static Snowcat Assemble(GameObject body, GameObject winchPrefab)
        {
            var rig = body != null ? body.GetComponent<LiftRig>() : null;
            if (rig == null) return null;
            LiftRig winchRig = null;
            var socket = rig.Socket(WinchSocket);
            if (winchPrefab != null && socket != null && winchPrefab.GetComponent<LiftRig>() != null)
            {
                var parent = socket.parent != null ? socket.parent : body.transform;
                var winch = Object.Instantiate(winchPrefab, parent, false);
                winch.name = winchPrefab.name;
                winch.transform.localPosition = parent.InverseTransformPoint(socket.position);
                winch.transform.localRotation = Quaternion.identity;
                LiftLods.Merge(body, winch);
                winchRig = winch.GetComponent<LiftRig>();
            }
            var cat = body.AddComponent<Snowcat>();
            cat.Init(rig, winchRig);
            return cat;
        }

        void Init(LiftRig rig, LiftRig winch)
        {
            Rig = rig;
            WinchRig = winch;
            for (int i = 0; i < PartCount; i++)
            {
                var owner = Pivots[i].StartsWith("winch_", System.StringComparison.Ordinal) ? winch : rig;
                var pivot = owner != null ? owner.Pivot(Pivots[i]) : null;
                if (pivot == null) continue;
                int at = System.Array.IndexOf(owner.Pivots, pivot);
                _part[i] = pivot;
                _partRest[i] = pivot.localRotation;
                _partAxis[i] = owner.PivotAxes[at];
                _range[i] = owner.PivotRange[at];
            }
            if (winch != null) BoomClear = Mathf.Clamp(winch.Dim("boomSwingPitch", BoomClear), _range[(int)Part.BoomPitch].x, _range[(int)Part.BoomPitch].y);
            _level = rig.Pivot("blade_level");
            if (_level != null)
            {
                _levelRest = _level.localRotation;
                _levelAxis = rig.PivotAxes[System.Array.IndexOf(rig.Pivots, _level)];
                _liftTable = rig.Table("bladeLift") ?? _liftTable;
                _levelTable = rig.Table("bladeLevel") ?? _levelTable;
            }

            int aimed = 0, wheels = 0;
            for (int i = 0; i < rig.Pivots.Length; i++)
            {
                if (rig.AimsAt(i) != null) aimed++;
                if (rig.Spins(i) && OnATrack(rig.Pivots[i].name)) wheels++;
            }
            _aimed = new Aimed[aimed];
            _wheels = new Spinner[wheels];
            Pitch = rig.Dim("grouserPitch", 181.5f) * 0.001f;
            HalfGauge = Mathf.Max(0.3f, (rig.Dim("overTracks", 4226f) - rig.Dim("trackWidth", 1648f)) * 0.0005f);
            _radius = Mathf.Max(0.01f, rig.Dim("wheelRadius", 285.8f) * 0.001f);
            _teeth = Mathf.Max(1, Mathf.RoundToInt(rig.Dim("sprocketTeeth", 14f)));
            for (int i = 0, a = 0, w = 0; i < rig.Pivots.Length; i++)
            {
                var pivot = rig.Pivots[i];
                var target = rig.AimsAt(i);
                if (target != null)
                {
                    var frame = pivot.parent != null ? pivot.parent : transform;
                    _aimed[a++] = new Aimed
                    {
                        Pivot = pivot, Frame = frame, Target = target, Rest = pivot.localRotation,
                        Along = (frame.InverseTransformPoint(target.position) - pivot.localPosition).normalized,
                    };
                }
                if (!rig.Spins(i)) continue;
                string name = pivot.name;
                if (OnATrack(name))
                    _wheels[w++] = new Spinner
                    {
                        Pivot = pivot, Rest = pivot.localRotation, Axis = rig.PivotAxes[i],
                        Sprocket = name.Contains("_pivot_sprocket"),
                        Left = name.EndsWith("_l", System.StringComparison.Ordinal),
                    };
                else if (name.EndsWith("_pivot_tiller_drum", System.StringComparison.Ordinal))
                {
                    _drum = pivot;
                    _drumRest = pivot.localRotation;
                    _drumAxis = rig.PivotAxes[i];
                }
            }
            _leftTrack = TrackRenderers(rig.Pivot("track_l"));
            _rightTrack = TrackRenderers(rig.Pivot("track_r"));
            Set(Part.WingLeft, WingSet);   // the blade's usual curve
            Set(Part.WingRight, WingSet);
            Apply();
            Roll();
        }

        static bool OnATrack(string pivotName) =>
            pivotName.Contains("_pivot_wheel") || pivotName.Contains("_pivot_idler") || pivotName.Contains("_pivot_sprocket");

        static Renderer[] TrackRenderers(Transform pivot) =>
            pivot != null ? pivot.GetComponentsInChildren<Renderer>(true) : System.Array.Empty<Renderer>();

        /// <summary>True when the machine has the part (the plain machine has no winch).</summary>
        public bool Has(Part part) => _part[(int)part] != null;

        /// <summary>A part's stops, degrees from the rest pose (min, max).</summary>
        public Vector2 Range(Part part) => _range[(int)part];

        /// <summary>Where a part is held now, degrees from the rest pose.</summary>
        public float Angle(Part part) => _angle[(int)part];

        /// <summary>Holds a part at <paramref name="degrees"/> from its rest pose, kept inside its stops; the winch's turn
        /// goes round and round. Nothing moves until <see cref="Apply"/>. No allocation.</summary>
        public void Set(Part part, float degrees)
        {
            int i = (int)part;
            if (_part[i] == null) return;
            var range = _range[i];
            _angle[i] = part == Part.WinchTurn && range.y - range.x >= 359.9f
                ? Mathf.Repeat(degrees - range.x, 360f) + range.x
                : Mathf.Clamp(degrees, range.x, range.y);
        }

        /// <summary>Holds a part and poses the machine (<see cref="Set"/>, <see cref="Apply"/>).</summary>
        public void Pose(Part part, float degrees)
        {
            Set(part, degrees);
            Apply();
        }

        /// <summary>The yoke's turn that keeps the blade upright with the lift at <paramref name="lift"/> degrees: the
        /// build's linkage table, read between its rows.</summary>
        public float LevelFor(float lift)
        {
            int n = Mathf.Min(_liftTable.Length, _levelTable.Length);
            if (n == 0) return -lift;
            if (lift <= _liftTable[0]) return _levelTable[0];
            for (int i = 1; i < n; i++)
                if (lift <= _liftTable[i])
                    return Mathf.Lerp(_levelTable[i - 1], _levelTable[i], Mathf.InverseLerp(_liftTable[i - 1], _liftTable[i], lift));
            return _levelTable[n - 1];
        }

        /// <summary>Poses the machine as its parts are held: every part on its pivot, the blade's yoke by the linkage, then
        /// every ram and link pointed at its pin. No allocation.</summary>
        public void Apply()
        {
            for (int i = 0; i < PartCount; i++)
            {
                if (_part[i] == null) continue;
                float angle = _angle[i];
                if (i == (int)Part.BoomPitch)   // lifted clear once the turret is 3 to 12 degrees off its rest
                {
                    float off = Mathf.Abs(Mathf.DeltaAngle(0f, _angle[(int)Part.WinchTurn]));
                    BoomDegrees = angle = Mathf.Max(angle, BoomClear * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(3f, 12f, off)));
                }
                _part[i].localRotation = _partRest[i] * Quaternion.AngleAxis(angle, _partAxis[i]);
            }
            if (_level != null)
                _level.localRotation = _levelRest * Quaternion.AngleAxis(LevelFor(_angle[(int)Part.BladeLift]), _levelAxis);
            for (int i = 0; i < _aimed.Length; i++)
            {
                var a = _aimed[i];
                var to = a.Frame.InverseTransformPoint(a.Target.position) - a.Pivot.localPosition;
                if (to.sqrMagnitude < 1e-8f) continue;
                a.Pivot.localRotation = Quaternion.FromToRotation(a.Along, to.normalized) * a.Rest;
            }
        }

        /// <summary>How far an aimed part's pin is from the line the part lies along, m (tests: a ram stays on its pins),
        /// for the aimed part at <paramref name="index"/> of <see cref="AimedCount"/>.</summary>
        public float AimError(int index)
        {
            var a = _aimed[index];
            var to = a.Frame.InverseTransformPoint(a.Target.position) - a.Pivot.localPosition;
            var along = a.Pivot.localRotation * Quaternion.Inverse(a.Rest) * a.Along;
            return Vector3.Cross(along, to).magnitude;
        }

        public int AimedCount => _aimed.Length;

        /// <summary>Runs the left and right tracks on by a distance each, metres (forward positive; opposite signs turn the
        /// machine on the spot): the bars roll round, the wheels and sprockets turn. No allocation.</summary>
        public void Drive(float leftMetres, float rightMetres)
        {
            if (Pitch <= 0f) return;
            LeftBars = Mathf.Repeat(LeftBars + leftMetres / Pitch, _teeth);
            RightBars = Mathf.Repeat(RightBars + rightMetres / Pitch, _teeth);
            _leftWheels = Mathf.Repeat(_leftWheels + leftMetres / _radius * Mathf.Rad2Deg, 360f);
            _rightWheels = Mathf.Repeat(_rightWheels + rightMetres / _radius * Mathf.Rad2Deg, 360f);
            Roll();
        }

        void Roll()
        {
            for (int i = 0; i < _wheels.Length; i++)
            {
                var w = _wheels[i];
                if (w.Pivot == null) continue;
                float turn = w.Sprocket ? (w.Left ? LeftBars : RightBars) * (360f / _teeth) : w.Left ? _leftWheels : _rightWheels;
                w.Pivot.localRotation = w.Rest * Quaternion.AngleAxis(turn, w.Axis);
            }
            _block ??= new MaterialPropertyBlock();
            SetRoll(_leftTrack, LeftBars);
            SetRoll(_rightTrack, RightBars);
        }

        static void SetRoll(Renderer[] track, float bars)
        {
            _block.SetFloat(TrackRollId, Mathf.Repeat(bars, 1f));
            for (int i = 0; i < track.Length; i++)
                if (track[i] != null) track[i].SetPropertyBlock(_block);
        }

        /// <summary>Turns the tiller's shaft on by <paramref name="dt"/> seconds at <paramref name="turnsPerSecond"/>. No
        /// allocation.</summary>
        public void SpinTiller(float dt, float turnsPerSecond)
        {
            if (_drum == null) return;
            _drumTurn = Mathf.Repeat(_drumTurn + dt * turnsPerSecond * 360f, 360f);
            _drum.localRotation = _drumRest * Quaternion.AngleAxis(_drumTurn, _drumAxis);
        }

        static readonly int LensBeatId = Shader.PropertyToID("_LensBeat");

        /// <summary>The machine's beacon beat, 0 to 1 (Gate 4: LiftStructure's _LensBeat, so a fleet's beacons do not
        /// flash together and each lens flashes with its own light on the snow): one property block on every renderer
        /// but the tracks', whose block is their roll. Once a machine, not every frame.</summary>
        public void SetBeat(float beat)
        {
            var block = new MaterialPropertyBlock();
            block.SetFloat(LensBeatId, beat);
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (System.Array.IndexOf(_leftTrack, r) < 0 && System.Array.IndexOf(_rightTrack, r) < 0) r.SetPropertyBlock(block);
        }

        /// <summary>Lamps on or off (its lenses glow at night, LiftStructure's marks 5 and 6): swaps the machine's materials
        /// for their lit twins (<see cref="LiftMaterials.SetLamps"/>), so call it after the livery is applied, and only
        /// when it changes.</summary>
        public void Lights(LiftMaterials materials, bool on)
        {
            LampsOn = on;
            materials?.SetLamps(gameObject, on);
        }
    }
}
