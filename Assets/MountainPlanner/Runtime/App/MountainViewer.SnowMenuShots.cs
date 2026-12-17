using System;
using System.Collections;
using System.IO;
using System.Linq;
using MountainPlanner.Domain.Design;
using MountainPlanner.Domain.Snowmaking;
using MountainPlanner.Presentation.Snowmaking;
using MountainPlanner.Simulation;
using MountainPlanner.UI.Tools;
using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// A review flag (owner 2026-12-17, "fix all snowmaking menus"): <c>-snowmenus &lt;folder&gt;</c> takes one picture of every
    /// snowmaking menu of whatever game opens with a network: the Snow tray, each snow tool's window in each of its modes,
    /// the three pages of Analysis › Snowmaking, the three maps' legends, and the cards (gun, hydrant, booster, pump house,
    /// line, a trail's). It changes nothing in the design and saves nothing.
    /// </summary>
    public sealed partial class MountainViewer
    {
        void StartSnowMenuShots(string[] args)
        {
            int i = Array.IndexOf(args, "-snowmenus");
            if (i >= 0 && i + 1 < args.Length) StartCoroutine(SnowMenuShots(args[i + 1]));
        }

        IEnumerator SnowMenuShots(string dir)
        {
            Directory.CreateDirectory(dir);
            StartCoroutine(QuitAfter(900));
            while (_resort == null || !_resort.CoverReady.IsCompleted || WorkBusy || _tools == null || Design == null || Hud == null) yield return null;
            Ground.Start();
            float give = Time.unscaledTime + 300;
            while (!Ground.Ready && Time.unscaledTime < give) yield return null;
            while (_simToRunning) yield return null;
            if (Camera != null) Camera.InputEnabled = false;
            for (int i = 0; i < 120; i++) yield return null;
            var net = Design.Document.Snow;
            if (net.IsEmpty) { Debug.LogError("[SnowMenus] this game has no snowmaking network"); Application.Quit(1); yield break; }
            Debug.Log($"[SnowMenus] game open: {net.Pipes.Count} lines, {net.Guns.Count} guns, {net.Houses.Count} pump houses");
            SendSim(SimCommandKind.Pause);
            yield return PumpCheckSettle("as the game opened (paused)");
            var house = net.Houses.FirstOrDefault();
            var gun = net.Guns.OrderBy(g => g.Id.Value).FirstOrDefault();
            var centre = house != null ? Xz(house.Centre) : Xz(net.Pipes[0].Route[0]);
            LookAt(centre, 1400, 20, 55);
            int n = 0;
            IEnumerator Take(string name)
            {
                for (int i = 0; i < 45; i++) yield return null;
                yield return Shot(dir, $"{++n:00}-{name}");
                Debug.Log($"[SnowMenus] took {n:00}-{name}");
            }

            // The tray, then each tool's window.
            Hud.SetToolboxTab("snow");
            Hud.SetToolbox(true);
            yield return Take("tray");
            foreach (string id in new[] { WaterLineTool.ToolId, PumpHouseTool.ToolId, InlinePumpTool.ToolId, CheckNetworkTool.ToolId })
            {
                if (!_tools.Choose(id)) { Debug.Log($"[SnowMenus] tool {id} would not arm"); continue; }
                yield return Take("tool-" + id);
            }
            if (_tools.Choose(SnowGunTool.ToolId) && _tools.Active is SnowGunTool guns)
            {
                for (int mode = 0; mode < 4; mode++)
                {
                    guns.Choose(GunModel.Stick20, mode);
                    yield return Take("tool-gun-mode" + mode);
                }
                if (gun != null)
                {
                    guns.Choose(GunModel.Stick20, 2);
                    guns.Pick(net.Guns.OrderBy(g => g.Id.Value).Take(6).Select(g => g.Id));
                    LookAt(Xz(gun.At), 500, 20, 55);
                    yield return Take("tool-gun-selected");
                }
            }
            _tools.Close();
            Hud.SetToolbox(false);

            // The cards.
            LookAt(centre, 900, 20, 55);
            SetSnowMapForCapture(SnowMap.Pressure);
            var pump = net.Nodes.FirstOrDefault(x => x.Kind == SnowNodeKind.Pump);
            var hydrant = net.Nodes.FirstOrDefault(x => x.Kind == SnowNodeKind.Hydrant);
            var keys = new (string name, SnowId id, PointMm at)[]
            {
                ("card-gun", gun?.Id ?? default, gun?.At ?? default), ("card-hydrant", hydrant?.Id ?? default, hydrant?.At ?? default),
                ("card-booster", pump?.Id ?? default, pump?.At ?? default), ("card-house", house?.Id ?? default, house?.Centre ?? default),
                ("card-line", net.Pipes[0].Id, net.Pipes[0].Route[0]),
            };
            foreach (var k in keys)
            {
                if (k.id.IsNone) continue;
                LookAt(Xz(k.at), 700, 20, 55);
                ShowWaterCardFor(SnowCards.Key(k.id));
                yield return Take(k.name);
                Hud.CloseWaterCardIfOpen();
            }

            // Analysis › Snowmaking: its three pages with no map, then each map's legend.
            LookAt(centre, 1400, 20, 55);
            SetSnowMapForCapture(SnowMap.None);
            for (int page = 0; page < 3; page++)
            {
                Hud.SnowmakingPage = page;
                yield return Take("tab-page" + page);
            }
            Hud.SnowmakingPage = 0;
            foreach (var map in new[] { SnowMap.Pressure, SnowMap.Flow, SnowMap.Friction })
            {
                SetSnowMapForCapture(map);
                yield return Take("map-" + map);
            }

            // A trail's card with its snowmaking block.
            var trail = Design.Document.Trails.FirstOrDefault();
            if (trail != null)
            {
                Hud.OpenTrailCardFor(TrailRowOf(trail.Id.Value, 0));
                yield return Take("card-trail");
            }
            Debug.Log($"[SnowMenus] done: {n} pictures");
            Application.Quit(0);
        }
    }
}
