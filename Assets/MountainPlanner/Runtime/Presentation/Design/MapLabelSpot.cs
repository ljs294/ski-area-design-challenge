using UnityEngine;

namespace MountainPlanner.Presentation.Design
{
    /// <summary>
    /// A place a name on the map may sit (NT7): the world point it's centred on and, for a name set along a line (a run, a
    /// lift), two points of that line either side of it, which give the name its slant on screen. An upright name (a
    /// landmark, an Area) has From = To = At.
    /// </summary>
    public readonly struct MapLabelSpot
    {
        public readonly Vector3 At, From, To;
        /// <summary>BB137 (snowmaking drawing is slow): metres from the camera (along its view) beyond which the name doesn't
        /// show, so a set of hundreds (the hydrants) costs only its near names; 0: at any distance.</summary>
        public readonly float MaxDistance;

        public MapLabelSpot(Vector3 at, Vector3 from, Vector3 to, float maxDistance = 0)
        {
            At = at;
            From = from;
            To = to;
            MaxDistance = maxDistance;
        }

        /// <summary>An upright name standing on <paramref name="at"/> (shown within <paramref name="maxDistance"/> metres; 0: always).</summary>
        public static MapLabelSpot Upright(Vector3 at, float maxDistance = 0) => new MapLabelSpot(at, at, at, maxDistance);

        /// <summary>Whether the name is set along a line.</summary>
        public bool Along => From != To;
    }
}
