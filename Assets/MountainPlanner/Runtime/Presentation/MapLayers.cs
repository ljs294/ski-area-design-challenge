using MountainPlanner.Domain.Measure;
using Unity.Profiling;
using UnityEngine;

namespace MountainPlanner.Presentation
{
    /// <summary>
    /// What the map shows (T17; tasks 12 and 12b, owner 2026-10-02), in two groups:
    /// - **Map layers** show or hide physical things: <see cref="Snow"/>, <see cref="Trees"/> and <see cref="Lifts"/>
    ///   (task 09; since Bug Bash 2 BB127 the lifts' map lines and names only, the lifts themselves always draw; trails and
    ///   the rest join as they're built). Any combination.
    /// - **Info layers** only display information: <see cref="SlopeAngle"/>, <see cref="Exposure"/> and
    ///   <see cref="SnowDepth"/> recolour the ground, one at a time (<see cref="Info"/>); <see cref="SnowConditions"/>
    ///   is reserved for the snow simulation; <see cref="Contours"/> draw over anything.
    /// The cover map (task 07) is a developer view in the F1 panel; it takes the same slot as the info layers.
    ///
    /// Keys, the HUD's rows and the F1 panel all switch through here. A switch only sets shader values or stops a
    /// draw, so it shows in the frame it's made: nothing re-reads the cache or re-uploads a splat. <see cref="Apply"/>
    /// runs inside the <see cref="ApplyMarker"/> profiler marker, which the acceptance tests record.
    ///
    /// Snow off is the "under the snow" view: the ground, cliff ledges, diorama walls and trees lose their snow and
    /// lakes show bare ice. It is a view, not weather: the snow-depth state (task 10) is left alone.
    /// </summary>
    public sealed class MapLayers
    {
        public const string Snow = "snow", Trees = "trees", Lifts = "lifts";
        /// <summary>Task 08: the trails drawn as a trail map (owner TL6); the graded ground stays when it's off.</summary>
        public const string Trails = "trails";
        public const string SlopeAngle = "slope", Exposure = "exposure", SnowDepth = "depth", SnowConditions = "conditions", Contours = "contours";
        public const string CoverMap = "cover";
        /// <summary>SN-31 (task 4.13 PR C): where the guests skied and waited, over the Network view's dark relief.</summary>
        public const string Traffic = "traffic";
        /// <summary>
        /// Task 4.16 commit 3 (owner 2026-12-06): the snow guns' status pins (on by default) and the buried network (pipes,
        /// hydrants, junctions, inline pumps, hoses and their names; off by default, and shown anyway with a snowmaking tool
        /// in hand or Analysis › Snowmaking open), each its own map layer. The gun models and pump houses always show.
        /// (Bug Bash 2 BB123 part 2: the Pipe pressure info layer left for the tab's three maps.)
        /// </summary>
        public const string SnowGuns = "snowguns", SnowPipes = "snowpipes";

        /// <summary>What recolours the ground: nothing, one info layer, or the developer's cover map. The shader reads the number.</summary>
        public enum InfoView { None = 0, CoverMap = 1, SlopeAngle = 2, Exposure = 3, SnowDepth = 4, Network = 5, Traffic = 6, SnowConditions = 9, Grooming = 11 }

        public const string ApplyMarkerName = "MountainPlanner.Layers.Apply";
        /// <summary>Wraps every layer change: one sample in the frame of a switch, none otherwise.</summary>
        public static readonly ProfilerMarker ApplyMarker = new ProfilerMarker(ApplyMarkerName);

        public bool SnowOn { get; private set; } = true;
        public bool TreesOn { get; private set; } = true;
        /// <summary>The Lifts layer (task 09, LT7): the viewer reads it each frame and shows or hides the lifts' map lines and
        /// names (Bug Bash 2 BB127, owner 2026-12-16: the lifts themselves always draw).</summary>
        public bool LiftsOn { get; private set; } = true;
        public bool TrailsOn { get; private set; } = true;
        public bool SnowGunsOn { get; private set; } = true;
        public bool SnowPipesOn { get; private set; }
        /// <summary>Whether the guns' pins and the network show: the player's rows, or Analysis › Snowmaking locking them on.</summary>
        public bool SnowGunsShown => SnowGunsOn || SnowViewOn;
        public bool SnowPipesShown => SnowPipesOn || SnowViewOn;
        public bool ContoursOn { get; private set; }
        /// <summary>
        /// The Network view (task P3-10): while Analysis › Network is open the ground is a dark grey relief and the trees are
        /// away, under the network's diagram. It overrides the info layer without changing it, so closing the tab puts back
        /// what the player had.
        /// </summary>
        public bool NetworkViewOn { get; private set; }
        /// <summary>
        /// Bug Bash 2 BB123 part 2 (owner 2026-12-16): while Analysis › Snowmaking is open the ground is locked at Snow depth
        /// and the snow guns and pipes show, whatever the rows say. Like the Network view it overrides without changing the
        /// player's layers, so closing the tab puts back what they had.
        /// </summary>
        public bool SnowViewOn { get; private set; }
        /// <summary>
        /// Task 4.38 (BB134): while Analysis › Grooming is open the ground shows each trail's area in its grooming colour over
        /// the ground's own look (the shaders' view 11). Like the Snowmaking view it overrides the player's info layer without
        /// changing it.
        /// </summary>
        public bool GroomViewOn { get; private set; }
        public InfoView Info { get; private set; }
        /// <summary>What the ground shows now: the Network view's relief, Snow depth under the Snowmaking tab, else the info layer.</summary>
        public InfoView Shown => NetworkViewOn ? InfoView.Network : SnowViewOn ? InfoView.SnowDepth : GroomViewOn ? InfoView.Grooming : Info;
        /// <summary>The ground is the dark relief: the Network view, or the Traffic layer (the shaders draw any view past 4.5 so).</summary>
        public bool ReliefOn => NetworkViewOn || Shown == InfoView.Traffic;
        public bool CoverMapOn => Info == InfoView.CoverMap;
        /// <summary>The info layer that's on, as its id, or null (none, or the developer's cover map).</summary>
        public string InfoLayerId => Info switch
        {
            InfoView.SlopeAngle => SlopeAngle,
            InfoView.Exposure => Exposure,
            InfoView.SnowDepth => SnowDepth,
            InfoView.SnowConditions => SnowConditions,
            InfoView.Traffic => Traffic,
            _ => null,
        };
        /// <summary>The F1 panel's tree-snow switch (bare evergreens under a snowy ground); the Snow layer still wins.</summary>
        public bool TreeSnowOn { get; private set; } = true;

        GroundLayers _ground;
        Material _edge, _cliff;
        ForestView _forest;

        /// <summary>The map layers, in the HUD's order.</summary>
        public static readonly string[] MapIds = { Snow, Trees, Lifts, Trails, SnowGuns, SnowPipes };
        /// <summary>The info layers, in the HUD's order.</summary>
        public static readonly string[] InfoIds = { SlopeAngle, Exposure, SnowDepth, SnowConditions, Traffic, Contours };

        /// <summary>Whether a layer can be switched in this version (Snow conditions since task 4.07 PR A2).</summary>
        public static bool IsSwitchable(string id) => id == Snow || id == Trees || id == Lifts || id == Trails || id == SnowGuns || id == SnowPipes || id == Contours || id == CoverMap || ViewOf(id) != InfoView.None;

        /// <summary>The info layers that take turns; Contours combine with any of them.</summary>
        public static bool IsExclusive(string id) => ViewOf(id) != InfoView.None;

        static InfoView ViewOf(string id) => id switch
        {
            SlopeAngle => InfoView.SlopeAngle,
            Exposure => InfoView.Exposure,
            SnowDepth => InfoView.SnowDepth,
            SnowConditions => InfoView.SnowConditions,
            CoverMap => InfoView.CoverMap,
            Traffic => InfoView.Traffic,
            _ => InfoView.None,
        };

        public bool IsOn(string id) => id switch
        {
            Snow => SnowOn,
            Trees => TreesOn,
            Lifts => LiftsOn,
            Trails => TrailsOn,
            SnowGuns => SnowGunsOn,
            SnowPipes => SnowPipesOn,
            Contours => ContoursOn,
            _ => ViewOf(id) != InfoView.None && Info == ViewOf(id),
        };

        /// <summary>
        /// The resort's terrain layers and the materials whose snow follows the Snow layer (either may be null), and
        /// the grid convergence (degrees from grid north clockwise to true north) for the Exposure layer.
        /// </summary>
        SurfaceStates _states;

        public void Bind(GroundLayers ground, Material edge, Material cliff, float gridConvergenceDegrees = 0)
        {
            _ground = ground;
            _edge = edge;
            _cliff = cliff;
            Shader.SetGlobalFloat(ConvergenceId, gridConvergenceDegrees * Mathf.Deg2Rad);
            Apply();
        }

        /// <summary>Task 4.07 PR A3: the screen's snow, whose ground rises onto the snow while the Snow layer is on and sinks to the
        /// earth while it is off (owner, 2026-11-17).</summary>
        public void BindSnow(SurfaceStates states)
        {
            _states = states;
            Apply();
        }

        /// <summary>The forest arrives after the terrain (ResortOpener); it takes the current layers on arrival.</summary>
        public void BindForest(ForestView forest)
        {
            _forest = forest;
            Apply();
        }

        /// <summary>
        /// Switches a layer; false (and no change) for one that can't be switched in this version. Turning on an
        /// info layer (or the cover map) turns off the one that was on.
        /// </summary>
        public bool Set(string id, bool on)
        {
            switch (id)
            {
                case Snow: SnowOn = on; break;
                case Trees: TreesOn = on; break;
                case Lifts: LiftsOn = on; break;
                case Trails: TrailsOn = on; break;
                case SnowGuns: SnowGunsOn = on; break;
                case SnowPipes: SnowPipesOn = on; break;
                case Contours: ContoursOn = on; break;
                default:
                    var view = ViewOf(id);
                    if (view == InfoView.None) return false;
                    if (on) Info = view;
                    else if (Info == view) Info = InfoView.None;
                    break;
            }
            Apply();
            return true;
        }

        public bool Toggle(string id) => Set(id, !IsOn(id));

        /// <summary>Whether a layer shows now: <see cref="IsOn"/>, except what Analysis › Snowmaking locks (BB123 part 2).</summary>
        public bool IsShown(string id)
        {
            if (GroomViewOn && !SnowViewOn && !NetworkViewOn && IsExclusive(id)) return false;   // task 4.38: the grooming areas show instead
            if (!SnowViewOn) return IsOn(id);
            if (id == SnowGuns || id == SnowPipes) return true;
            return IsExclusive(id) ? ViewOf(id) == Shown : IsOn(id);
        }

        /// <summary>The info layer the ground shows now, as its id (Snow depth under Analysis › Snowmaking), or null.</summary>
        public string ShownLayerId => SnowViewOn ? SnowDepth : GroomViewOn ? null : InfoLayerId;

        public void SetTreeSnow(bool on)
        {
            TreeSnowOn = on;
            Apply();
        }

        /// <summary>The Network view on or off (task P3-10): a shader value and the trees' switch.</summary>
        public void SetNetworkView(bool on)
        {
            if (NetworkViewOn == on) return;
            NetworkViewOn = on;
            Apply();
        }

        /// <summary>Analysis › Snowmaking open or closed (BB123 part 2): a shader value; the player's layers are left alone.</summary>
        public void SetSnowView(bool on)
        {
            if (SnowViewOn == on) return;
            SnowViewOn = on;
            Apply();
        }

        /// <summary>Task 4.38: Analysis › Grooming open or closed: a shader value; the player's layers are left alone.</summary>
        public void SetGroomView(bool on)
        {
            if (GroomViewOn == on) return;
            GroomViewOn = on;
            Apply();
        }

        /// <summary>Task 4.07 PR A2: how white the trees and lifts are while the snow is on (0 to 1): the share of the site under
        /// snow, eased by the viewer, so October's trees stand green on brown ground. 1 until the viewer says otherwise.</summary>
        public float SiteSnow { get; private set; } = 1;

        /// <summary>Sets <see cref="SiteSnow"/>; the trees follow at once (cheap: one value on their materials).</summary>
        public void SetSiteSnow(float load)
        {
            load = Mathf.Clamp01(load);
            if (load == SiteSnow) return;
            SiteSnow = load;
            ApplyTreeSnow();
        }

        void ApplyTreeSnow()
        {
            var trees = _forest != null ? _forest.Renderer : null;
            float load = SnowOn && TreeSnowOn ? SiteSnow : 0;
            if (trees != null && trees.SnowLoad != load) trees.SetSnowLoad(load);
        }

        /// <summary>Pushes the layers to the GPU-side state: a few shader values and a component switch.</summary>
        public void Apply()
        {
            using (ApplyMarker.Auto())
            {
                float snow = SnowOn ? 1 : 0;
                _ground?.SetSnow(SnowOn);
                if (_states != null) _states.SnowShown = SnowOn;
                _ground?.SetOverlay(Shown == InfoView.CoverMap && !ReliefOn);
                Shader.SetGlobalFloat(InfoViewId, Shown == InfoView.CoverMap ? 0 : (float)Shown);
                Shader.SetGlobalFloat(ContoursId, ContoursOn ? 1 : 0);
                ApplyUnits(DisplayUnits.Current);
                if (_edge != null) _edge.SetFloat(SnowOnId, snow);
                if (_cliff != null) _cliff.SetFloat(SnowLoadId, snow);
                if (_forest != null)
                {
                    _forest.enabled = TreesOn && !ReliefOn;
                    ApplyTreeSnow();
                }
            }
        }

        /// <summary>The contour interval and the snow-depth colour stops follow the player's units (task 12b.2).</summary>
        static void ApplyUnits(UnitSystem units)
        {
            Shader.SetGlobalFloat(ContourIntervalId, (float)UnitFormat.ContourIntervalMetres(units));
            Shader.SetGlobalFloat(ContourFineId, (float)UnitFormat.ContourFineMetres(units));       // BR13: close up
            Shader.SetGlobalFloat(ContourFinestId, (float)UnitFormat.ContourFinestMetres(units));
            double[] stops = units == UnitSystem.Imperial ? ImperialStops : MetricStops;
            for (int k = 0; k < Stops.Length; k++) Stops[k] = (float)stops[k];
            Shader.SetGlobalFloatArray(SnowDepthStopsId, Stops);
        }

        static readonly double[] ImperialStops = UnitFormat.SnowDepthStops(UnitSystem.Imperial), MetricStops = UnitFormat.SnowDepthStops(UnitSystem.Metric);
        static readonly float[] Stops = new float[6];
        static readonly int ContourIntervalId = Shader.PropertyToID("_MP_ContourInterval");
        static readonly int ContourFineId = Shader.PropertyToID("_MP_ContourFine");
        static readonly int ContourFinestId = Shader.PropertyToID("_MP_ContourFinest");
        static readonly int SnowDepthStopsId = Shader.PropertyToID("_MP_SnowDepthStops");
        static readonly int SnowOnId = Shader.PropertyToID("_SnowOn");
        static readonly int SnowLoadId = Shader.PropertyToID("_SnowLoad");
        /// <summary>InfoLayers.hlsl: 0 none, 2 slope angle, 3 exposure, 4 snow depth, 9 snow conditions (the cover map has its own switch).</summary>
        static readonly int InfoViewId = Shader.PropertyToID("_MP_InfoView");
        static readonly int ContoursId = Shader.PropertyToID("_MP_Contours");
        static readonly int ConvergenceId = Shader.PropertyToID("_MP_GridConvergence");
    }
}
