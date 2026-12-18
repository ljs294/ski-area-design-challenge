using System.Runtime.CompilerServices;
using MountainPlanner.Domain.Design;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Snowmaking;
using MountainPlanner.UI.Tools;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// Bug Bash 2 BB123 (owner 2026-12-16: "User should be able to hover on the pipe map and it tells the user in the display
    /// readout the water flow and pressure in any pipe at any location"). While the snow pipes show (the Snow pipes layer, a
    /// snowmaking tool in hand, or Analysis › Snowmaking) and no other info layer owns the readout (under the tab the part
    /// under the pointer wins over the snow depth), the HUD's readout line
    /// gives the part under the pointer: for a water line the flow past that spot and the pressure at that spot, for a
    /// hydrant, gun, pump or pump house the figures its card leads with (<see cref="SnowCards.Readout"/>). A ring marks the
    /// spot on a pipe. From the HUD's 10 Hz update; the text is made only when the spot (to 2 m of line), the solve or the
    /// units change.
    /// </summary>
    public sealed partial class MountainViewer
    {
        long _snowReadoutKey;
        bool _snowReadoutOn;
        /// <summary>How finely the readout follows the pointer along a line, mm.</summary>
        const double SnowReadoutStepMm = 2000;

        /// <summary>True while the line is the snowmaking part's (the info layer's reading waits).</summary>
        bool SnowReadout(UnityEngine.Camera cam, Vector2? pointer, string info)
        {
            if (Hud == null) return false;
            var net = Design?.Document?.Snow;
            var map = _snowTabOn ? _snowMap : SnowMap.None;
            bool on = net != null && _snowView != null && _snowView.Visible && (_snowTabOn || string.IsNullOrEmpty(info));
            if (!on)
            {
                if (!_snowReadoutOn) return false;
                // Another layer owns the line now (or the pipes are hidden): it writes its own again.
                _snowReadoutOn = false;
                _snowReadoutKey = 0;
                _snowView?.Spot(null);
                Hud.ClearTrafficReadout();
                return false;
            }
            _snowReadoutOn = true;
            var id = SnowId.None;
            double atMm = 0;
            if (cam != null && pointer.HasValue && (_pointer.HasValue || !Hud.IsPointerOverPanel(pointer.Value)))
                id = SnowUnder(cam, pointer.Value, net, out atMm);
            if (id.IsNone) { NoSnowReadout(); return false; }
            var s = _simNow;
            var sol = s?.SnowCheck ?? s?.Snowmaking;
            bool pending = _snowCompile != null || !_simSnowNetSent || (s?.SnowSolvePending ?? false);
            // A solve of another network (an edit on its way) gives no figures until the new one lands.
            if (sol != null && (_snowNetBuilt == null || !ReferenceEquals(sol.Graph, _snowNetBuilt.Graph))) { sol = null; pending = true; }
            var pipe = net.FindPipe(id);
            long step = pipe != null ? (long)(atMm / SnowReadoutStepMm) : 0;
            _snowView.Spot(pipe != null ? SnowOnGround(SnowGeometry.At(pipe.Route, atMm)) : (Vector3?)null);
            long key = unchecked((long)(id.Value * 0x9E3779B97F4A7C15UL) ^ step * 1000003L ^ (long)(sol != null ? RuntimeHelpers.GetHashCode(sol) : 0) << 21
                                 ^ (pending ? 1L << 61 : 0) ^ (long)map << 55 ^ (long)DisplayUnits.Current << 58);
            if (key == 0) key = 1;
            if (key == _snowReadoutKey) { Hud.SetSnowReadout(key, _snowReadoutSwatch, _snowReadoutName, _snowReadoutFigures); return true; }   // shown: written again only if it was hidden
            if (!SnowCards.Readout(net, sol, id, atMm, _snowService?.Ground, pending, out string name, out string figures, out float psi, out float gpm, out float loss))
            {
                NoSnowReadout();
                return false;
            }
            _snowReadoutKey = key;
            _snowReadoutName = name;
            _snowReadoutFigures = figures;
            // BB123 part 2: the chip is the map's colour there; with no map, the pipes' own blue.
            _snowReadoutSwatch = map switch
            {
                SnowMap.Pressure => SnowMapColours.Pressure(psi),
                SnowMap.Flow => SnowMapColours.Flow(gpm),
                SnowMap.Friction => float.IsNaN(gpm) ? SnowMapColours.NoWater : SnowMapColours.Friction(loss),
                _ => SnowMapColours.Blue,
            };
            Hud.SetSnowReadout(key, _snowReadoutSwatch, name, figures);
            return true;
        }

        string _snowReadoutName, _snowReadoutFigures;
        Color _snowReadoutSwatch;

        void NoSnowReadout()
        {
            _snowView?.Spot(null);
            if (_snowReadoutKey == 0) return;
            _snowReadoutKey = 0;
            Hud?.SetSnowReadout(0, default, null, null);
            Hud?.ClearTrafficReadout();   // the info layer's reading writes its line again
        }
    }
}
