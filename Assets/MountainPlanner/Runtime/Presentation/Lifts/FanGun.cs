using MountainPlanner.World.Lifts;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MountainPlanner.Presentation.Lifts
{
    /// <summary>
    /// Task 4.33: a fan gun built from two lift assets, its head (barrel, fan, nozzle ring) on its mount: the wheeled
    /// carriage (<c>cse_super_lynx_carriage</c> with <c>cse_super_lynx_head</c>) or the platform tower
    /// (<c>cse_super_lynx_tower</c> with the head's tower version, <c>cse_super_lynx_head_tower</c>; <see cref="HeadFor"/>).
    /// The head sits on the mount's <c>head</c> socket and tilts there, nozzle up, within the mount's build numbers
    /// (<c>tiltMin</c>, <c>tiltMax</c>, resting at <c>restTilt</c>). On the carriage its heading is the placement's yaw; the
    /// tower's head rides its <c>swivel</c> pivot, which turns inside the stop (<c>yawMin</c>..<c>yawMax</c>,
    /// <see cref="Swivel"/>), and its free water hose bends to follow (<see cref="FlexHose"/>). The head's renderers join
    /// the mount's LODGroup level by level (as <see cref="LiftView"/>'s T-bar joins its spring box), so the whole gun
    /// switches detail together at the mount's distances. The mount's tilt spring (its <c>spring</c> part, on a pivot at its
    /// <c>tilt_base</c>) turns and stretches to stay on the head's lug, and the head's spinning parts (the propeller) turn
    /// on <see cref="Spin"/>. <see cref="Tilt"/>, <see cref="Swivel"/>, <see cref="Aim"/> and <see cref="Spin"/> allocate
    /// nothing.
    /// </summary>
    public sealed class FanGun : MonoBehaviour
    {
        /// <summary>The mount's socket the head's pivot sits on.</summary>
        public const string HeadSocket = "head";
        /// <summary>The mount's moving part that reaches from its frame to the head's lug.</summary>
        public const string SpringPivot = "spring";
        /// <summary>The mount's swivel (the tower's), and the part that rides the head's tilt (the tower's power lead).</summary>
        public const string SwivelPivot = "swivel", TiltPivot = "tilt";
        /// <summary>The fan gun's mounts.</summary>
        public const string Carriage = "cse_super_lynx_carriage", Tower = "cse_super_lynx_tower";

        /// <summary>The head the mount <paramref name="mountId"/> carries, or null when it isn't a fan gun's mount: the
        /// tower's has its own hose version (owner, Gate 2), so a carriage's head never goes on a tower.</summary>
        public static string HeadFor(string mountId) =>
            mountId == Carriage ? "cse_super_lynx_head" : mountId == Tower ? "cse_super_lynx_head_tower" : null;

        public LiftRig Mount { get; private set; }
        public LiftRig Head { get; private set; }
        /// <summary>The tilt range and rest, degrees nozzle up from level (the mount's build numbers).</summary>
        public float MinTilt { get; private set; }
        public float MaxTilt { get; private set; }
        public float RestTilt { get; private set; }
        /// <summary>The head's tilt now, degrees nozzle up from level.</summary>
        public float TiltDegrees { get; private set; }
        /// <summary>The swivel's stop and its turn now, degrees (0..0 on a mount with no swivel). A positive turn takes the
        /// head's rear round through its left, as the build counts it.</summary>
        public float MinSwivel { get; private set; }
        public float MaxSwivel { get; private set; }
        public float SwivelDegrees { get; private set; }
        /// <summary>The swivel's park (dims <c>parkYaw</c>, the tower's in the middle of its stop), degrees.</summary>
        public float ParkSwivel { get; private set; }
        /// <summary>True when the mount turns the head (the tower).</summary>
        public bool HasSwivel => _swivel != null;
        /// <summary>The mount's free hose, or null.</summary>
        public FlexHose Hose { get; private set; }
        /// <summary>The head's nozzle ring (the plume's start), or null.</summary>
        public Transform Nozzle { get; private set; }

        Transform _head;
        Transform _spring;        // the spring's aim frame (its local +Z along the spring), or null
        Transform _springFrame;   // the frame the aim frame hangs in (the spring pivot's parent: the tower's swivel)
        Vector3 _lug;             // where the spring meets the head, in the head's frame
        float _springLength;      // at rest, m
        Transform _swivel, _tilt; // the mount's swivel and the part riding the tilt, or null
        Vector3 _swivelAxis;
        Transform[] _spinners = System.Array.Empty<Transform>();
        Quaternion[] _spinRest = System.Array.Empty<Quaternion>();
        Vector3[] _spinAxes = System.Array.Empty<Vector3>();
        float _turn;              // degrees, the spinners' turn now

        /// <summary>
        /// Puts a copy of <paramref name="headPrefab"/> on the placed <paramref name="mount"/>'s head socket at the rest
        /// tilt (and the swivel at park) and returns the gun, or null (and changes nothing) when the mount has no head
        /// socket or either has no rig.
        /// </summary>
        public static FanGun Assemble(GameObject mount, GameObject headPrefab)
        {
            var mountRig = mount != null ? mount.GetComponent<LiftRig>() : null;
            var socket = mountRig != null ? mountRig.Socket(HeadSocket) : null;
            if (socket == null || headPrefab == null || headPrefab.GetComponent<LiftRig>() == null) return null;
            // under whatever the socket rides (the tower's swivel; the carriage itself), so the head turns with it
            var parent = socket.parent != null ? socket.parent : mount.transform;
            var head = Object.Instantiate(headPrefab, parent, false);
            head.name = headPrefab.name;
            head.transform.localPosition = parent.InverseTransformPoint(socket.position);
            head.transform.localRotation = Quaternion.identity;
            // one LODGroup for the whole gun: the mount's, so it switches at the distances its import set
            // (the head's own group goes first: a renderer handed to a second group while its first still holds it is
            // let go when the first is destroyed, and then draws at every distance: every level at once, owner 2026-11-30)
            var into = mount.GetComponent<LODGroup>();
            var from = head.GetComponent<LODGroup>();
            var extra = from != null ? from.GetLODs() : null;
            if (from != null) Object.DestroyImmediate(from);
            if (into != null && extra != null)
            {
                var lods = into.GetLODs();
                for (int i = 0; i < lods.Length && extra.Length > 0; i++)
                {
                    var more = extra[Mathf.Min(i, extra.Length - 1)].renderers;
                    var all = new Renderer[lods[i].renderers.Length + more.Length];
                    lods[i].renderers.CopyTo(all, 0);
                    more.CopyTo(all, lods[i].renderers.Length);
                    lods[i].renderers = all;
                }
                into.SetLODs(lods);
            }
            var gun = mount.AddComponent<FanGun>();
            gun.Init(mountRig, head.GetComponent<LiftRig>());
            return gun;
        }

        void Init(LiftRig mount, LiftRig head)
        {
            Mount = mount;
            Head = head;
            _head = head.transform;
            Nozzle = head.Socket("nozzle");
            MinTilt = mount.Dim("tiltMin", 0f);
            MaxTilt = Mathf.Max(MinTilt, mount.Dim("tiltMax", 0f));
            RestTilt = Mathf.Clamp(mount.Dim("restTilt", MinTilt), MinTilt, MaxTilt);
            _swivel = mount.Pivot(SwivelPivot);
            _tilt = mount.Pivot(TiltPivot);
            if (_swivel != null)
            {
                _swivelAxis = mount.PivotAxes[System.Array.IndexOf(mount.Pivots, _swivel)];
                MinSwivel = mount.Dim("yawMin", 0f);
                MaxSwivel = Mathf.Max(MinSwivel, mount.Dim("yawMax", 0f));
                ParkSwivel = SwivelDegrees = Mathf.Clamp(mount.Dim("parkYaw", MinSwivel), MinSwivel, MaxSwivel);
            }
            int n = 0;
            for (int i = 0; i < head.Pivots.Length; i++) if (head.Spins(i)) n++;
            _spinners = new Transform[n];
            _spinRest = new Quaternion[n];
            _spinAxes = new Vector3[n];
            for (int i = 0, k = 0; i < head.Pivots.Length; i++)
                if (head.Spins(i))
                {
                    _spinners[k] = head.Pivots[i];
                    _spinRest[k] = head.Pivots[i].localRotation;
                    _spinAxes[k++] = head.PivotAxes[i];
                }
            // The spring is built at the rest tilt (and the swivel at park), from its base to the head's lug (the mount's
            // tilt_top): read the lug's place in the head's frame with the head at rest, then hang the spring on a frame
            // along it, in the frame its pivot rides (the tower's swivel), to turn and stretch.
            _head.localRotation = Rotation(RestTilt);
            var spring = mount.Pivot(SpringPivot);
            var top = mount.Socket("tilt_top");
            if (spring != null && top != null)
            {
                _springFrame = spring.parent != null ? spring.parent : transform;
                _lug = _head.InverseTransformPoint(top.position);
                var from = _springFrame.InverseTransformPoint(spring.position);
                var along = _springFrame.InverseTransformPoint(top.position) - from;
                _springLength = along.magnitude;
                if (_springLength > 1e-4f)
                {
                    var aim = new GameObject(SpringPivot + "_aim").transform;
                    aim.SetParent(_springFrame, false);
                    aim.localPosition = from;
                    aim.localRotation = Quaternion.LookRotation(along / _springLength, Vector3.right);
                    spring.SetParent(aim, true);
                    _spring = aim;
                }
            }
            Hose = FlexHose.Build(mount);
            Aim(SwivelDegrees, RestTilt);
        }

        void OnDestroy() => Hose?.Release();

        /// <summary>The head's turn on its mount at <paramref name="degrees"/> nozzle up (+X is the gun's right: a turn
        /// about it by a negative angle lifts +Z, the way it fires).</summary>
        public static Quaternion Rotation(float degrees) => Quaternion.AngleAxis(-degrees, Vector3.right);

        /// <summary>Tilts the head to <paramref name="degrees"/> nozzle up, held within the mount's range, and keeps the
        /// spring on the lug and the hose on the barrel. No allocation.</summary>
        public void Tilt(float degrees) => Aim(SwivelDegrees, degrees);

        /// <summary>Turns the swivel to <paramref name="degrees"/>, held inside the stop, and re-shapes the hose (nothing on
        /// a mount with no swivel). No allocation.</summary>
        public void Swivel(float degrees) => Aim(degrees, TiltDegrees);

        /// <summary>The swivel and the tilt together, each held in its range, the hose re-shaped once. No allocation.</summary>
        public void Aim(float swivel, float tilt)
        {
            if (_swivel != null)
            {
                SwivelDegrees = Mathf.Clamp(swivel, MinSwivel, MaxSwivel);
                _swivel.localRotation = Quaternion.AngleAxis(SwivelDegrees, _swivelAxis);
            }
            TiltDegrees = Mathf.Clamp(tilt, MinTilt, MaxTilt);
            _head.localRotation = Rotation(TiltDegrees);
            if (_tilt != null) _tilt.localRotation = Rotation(TiltDegrees);   // the tower's power lead, drawn at tilt 0
            if (_spring != null)
            {
                var d = _springFrame.InverseTransformPoint(_head.TransformPoint(_lug)) - _spring.localPosition;
                float length = d.magnitude;
                if (length >= 1e-4f)
                {
                    _spring.localRotation = Quaternion.LookRotation(d / length, Vector3.right);
                    _spring.localScale = new Vector3(1f, 1f, length / _springLength);
                }
            }
            Hose?.Pose(SwivelDegrees, TiltDegrees);
        }

        /// <summary>Where the spring's free end is now, world (tests: it stays on <see cref="LugPosition"/>).</summary>
        public Vector3 SpringEnd => _spring != null ? _spring.TransformPoint(Vector3.forward * _springLength) : Vector3.zero;

        /// <summary>The head's lug the spring holds, world.</summary>
        public Vector3 LugPosition => _head.TransformPoint(_lug);

        /// <summary>Turns the head's spinning parts on by <paramref name="dt"/> seconds at <paramref name="turnsPerSecond"/>.
        /// No allocation.</summary>
        public void Spin(float dt, float turnsPerSecond)
        {
            if (_spinners.Length == 0) return;
            _turn = Mathf.Repeat(_turn + dt * turnsPerSecond * 360f, 360f);
            for (int i = 0; i < _spinners.Length; i++)
                if (_spinners[i] != null) _spinners[i].localRotation = _spinRest[i] * Quaternion.AngleAxis(_turn, _spinAxes[i]);
        }
    }
}
