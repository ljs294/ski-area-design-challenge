using System;
using MountainPlanner.Presentation;
using MountainPlanner.Presentation.Snowmaking;
using MountainPlanner.UI.Tools;
using UnityEngine;
using UnityEngine.UIElements;

namespace MountainPlanner.UI
{
    /// <summary>
    /// Bug Bash 2 BB123 part 2 (owner 2026-12-16): Analysis › Snowmaking behaves like Analysis › Network. While it is open the
    /// ground is locked at Snow depth, the snow pipes and guns show (their rows and the info rows greyed), the weather is off,
    /// and a Maps menu at the top of the tab turns on one of Water flow, Water pressure and Friction loss (picking the one that
    /// is on turns it off). The map's legend takes the legend card (Snow depth's with no map), with the Guns dropdown: Current
    /// Plan or All Guns, one choice with the Check network tool. The app owns the map and the choice
    /// (<see cref="SetSnowMaps"/>); a pick asks for the change through <see cref="SnowMapChosen"/> or <see cref="SnowGunsChosen"/>.
    /// </summary>
    public sealed partial class MountainHud
    {
        bool _snowView, _snowAllGuns, _snowIdle;
        SnowMap _snowMap;
        VisualElement _snowMapsRow;
        ToolDropdown _snowMapsMenu, _snowGunsMenu;

        /// <summary>The Maps menu's choices, in <see cref="SnowMap"/>'s order after None.</summary>
        public static readonly string[] SnowMapNames = { "Water flow", "Water pressure", "Friction loss" };

        /// <summary>Analysis › Snowmaking opened or closed (the app locks the layers and the weather while it is).</summary>
        public event Action<bool> SnowViewChanged;
        /// <summary>A map picked in the tab's Maps menu (None: the one on was picked again).</summary>
        public event Action<SnowMap> SnowMapChosen;
        /// <summary>The legend's Guns dropdown: true for All Guns.</summary>
        public event Action<bool> SnowGunsChosen;
        /// <summary>The Water flow legend's Show dropdown: true for "only flows that could run a gun".</summary>
        public event Action<bool> SnowFlowFloorChosen;
        ToolDropdown _snowFlowMenu;
        bool _snowFlowFloor;
        int _snowFlowGunGpm;
        public ToolDropdown SnowFlowMenu => _snowFlowMenu;

        /// <summary>The app's Show choice and the least water one gun draws (gpm).</summary>
        public void SetSnowFlowFloor(bool on, int gunGpm)
        {
            if (on == _snowFlowFloor && gunGpm == _snowFlowGunGpm) return;
            _snowFlowFloor = on;
            _snowFlowGunGpm = gunGpm;
            _snowFlowMenu?.Set(InfoLegend.FlowShowChoices(gunGpm), on ? 1 : 0);
            if (_snowView) ShowSnowKey();
        }

        public bool SnowViewOn => _snowView;
        public SnowMap SnowMapShown => _snowMap;
        public bool SnowAllGunsShown => _snowAllGuns;
        /// <summary>The Maps menu (tests and captures).</summary>
        public ToolDropdown SnowMapsMenu => _snowMapsMenu;
        public ToolDropdown SnowGunsMenu => _snowGunsMenu;
        /// <summary>The legend card's title now (captures).</summary>
        public string LegendTitleForCapture => _legendTitle?.text;
        /// <summary>True while the legend says no gun is running (captures).</summary>
        public bool SnowIdleShown => _snowView && _snowIdle && !_snowAllGuns;

        void WireSnowMaps()
        {
            _snowMapsRow = new VisualElement { name = "snowmaking-maps" };
            _snowMapsRow.AddToClassList("sn-maps");
            _snowMapsRow.Add(Cell("Maps", "sn-maps__t"));
            _snowMapsMenu = HudMenu("snowmaking-maps", false, i =>
            {
                var picked = (SnowMap)(i + 1);
                SnowMapChosen?.Invoke(picked == _snowMap ? SnowMap.None : picked);
            });
            _snowMapsMenu.Button.AddToClassList("sn-maps__dd");
            _snowMapsRow.Add(_snowMapsMenu.Button);
            _snowGunsMenu = HudMenu("snowmaking-guns", false, i => SnowGunsChosen?.Invoke(i == 1));
            _snowFlowMenu = HudMenu("snowmaking-flow-show", false, i => SnowFlowFloorChosen?.Invoke(i == 1));
            _snowFlowMenu.Set(InfoLegend.FlowShowChoices(_snowFlowGunGpm), _snowFlowFloor ? 1 : 0);
            FillSnowMapsMenu();
        }

        void FillSnowMapsMenu()
        {
            _snowMapsMenu?.Set(SnowMapNames, (int)_snowMap - 1, caption: _snowMap == SnowMap.None ? "None" : SnowMapNames[(int)_snowMap - 1]);
            _snowGunsMenu?.Set(InfoLegend.GunsChoices, _snowAllGuns ? 1 : 0);
        }

        /// <summary>The app's map and Guns choice, and whether no gun runs in the answer shown (the legend's hint).</summary>
        public void SetSnowMaps(SnowMap map, bool allGuns, bool noGunRunning)
        {
            if (map == _snowMap && allGuns == _snowAllGuns && noGunRunning == _snowIdle) return;
            bool redraw = map != _snowMap || allGuns != _snowAllGuns;
            _snowMap = map;
            _snowAllGuns = allGuns;
            _snowIdle = noGunRunning;
            if (redraw) FillSnowMapsMenu();
            if (_snowView) ShowSnowKey();
        }

        /// <summary>The Network-like view follows the tab: open and shown.</summary>
        void ShowSnowView(bool on)
        {
            bool view = on && _analysisOpen;
            if (view == _snowView) return;
            _snowView = view;
            if (!view) { _snowMapsMenu?.Close(); _snowGunsMenu?.Close(); }
            LockSnowLayers(view);
            if (view) { _networkKeyClosed = false; ShowSnowKey(); }
            else ShowNetworkKey();
            SnowViewChanged?.Invoke(view);
        }

        /// <summary>While the tab is open the info rows and the snow rows can't be clicked (the app shows them as the tab has them).</summary>
        void LockSnowLayers(bool locked)
        {
            foreach (var (id, row) in _layerRows)
            {
                bool snowRow = id == MapLayers.SnowGuns || id == MapLayers.SnowPipes;
                bool info = Array.IndexOf(MapLayers.InfoIds, id) >= 0 && id != MapLayers.Contours;
                if (snowRow || info) row.SetEnabled(!locked && MapLayers.IsSwitchable(id));
            }
        }

        /// <summary>The legend card for the map that is on (Snow depth's with none), with the Guns dropdown under a map's.</summary>
        void ShowSnowKey()
        {
            var units = Presentation.DisplayUnits.Current;
            _snowGunsMenu?.Close();
            _snowFlowMenu?.Close();
            switch (_snowMap)
            {
                case SnowMap.Flow:
                    _legendBody.Clear();
                    _legendTitle.text = InfoLegend.FlowTitle;
                    _legendBody.Add(FlowBar());
                    _legendBody.Add(LegendRow(InfoLegend.FlowNone));
                    _legendBody.Add(Note(InfoLegend.FlowNote));
                    if (_snowFlowMenu != null)
                    {
                        var show = new VisualElement { name = "legend-snow-flow-show" };
                        show.AddToClassList("lsg");
                        show.Add(Text(InfoLegend.FlowShowHead, "lsg__t"));
                        _snowFlowMenu.Button.AddToClassList("lsg__dd");
                        show.Add(_snowFlowMenu.Button);
                        _legendBody.Add(show);
                        if (_snowFlowFloor) _legendBody.Add(Note(InfoLegend.FlowFloorNote));
                    }
                    break;
                case SnowMap.Pressure:
                    _legendBody.Clear();
                    _legendTitle.text = InfoLegend.PressureTitle;
                    foreach (var e in InfoLegend.Pressure) _legendBody.Add(LegendRow(e));
                    _legendBody.Add(Note(InfoLegend.PressureNote));
                    break;
                case SnowMap.Friction:
                    _legendBody.Clear();
                    _legendTitle.text = InfoLegend.FrictionTitle;
                    var head = Note(InfoLegend.FrictionHead(units));
                    head.AddToClassList("ln--head");
                    _legendBody.Add(head);
                    foreach (var e in InfoLegend.Friction(units)) _legendBody.Add(LegendRow(e));
                    _legendBody.Add(Note(InfoLegend.FrictionNote));
                    break;
                default:
                    BuildLegend(MapLayers.SnowDepth, false, units);
                    _legendBody.Add(Note(InfoLegend.SnowPipesNote));
                    break;
            }
            if (_snowMap != SnowMap.None && _snowGunsMenu != null)
            {
                var guns = new VisualElement { name = "legend-snow-guns" };
                guns.AddToClassList("lsg");
                guns.Add(Text(InfoLegend.GunsHead, "lsg__t"));
                _snowGunsMenu.Button.AddToClassList("lsg__dd");
                guns.Add(_snowGunsMenu.Button);
                _legendBody.Add(guns);
                if (_snowIdle && !_snowAllGuns) _legendBody.Add(Note(InfoLegend.NoGunsRunning));
            }
            ShowLegend();
        }

        /// <summary>A legend row from an entry: hatched, shaded (two colours) or dashed as the entry says.</summary>
        static VisualElement LegendRow(in InfoLegend.Entry e)
        {
            var row = LegendRow(e.Dashed ? Color.clear : e.Colour, e.Hatched, e.Label, e.Figure);
            var sw = row.Q(className: "lr__sw");
            if (e.Gradient)
            {
                var from = e.Colour;
                var to = e.To;
                sw.generateVisualContent += ctx => PaintStops(ctx, new[] { from, to });
            }
            else if (e.Dashed)
            {
                var c = e.Colour;
                sw.generateVisualContent += ctx => PaintDashes(ctx, c);
            }
            return row;
        }

        /// <summary>Water flow's bar: the gradient on its log scale, and its marks under it.</summary>
        static VisualElement FlowBar()
        {
            var box = new VisualElement { name = "legend-flow", pickingMode = PickingMode.Ignore };
            box.AddToClassList("lfb");
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("lfb__bar");
            bar.generateVisualContent += ctx => PaintStops(ctx, SnowMapColours.FlowStops);
            box.Add(bar);
            var marks = new VisualElement { pickingMode = PickingMode.Ignore };
            marks.AddToClassList("lfb__marks");
            foreach (var (word, at) in InfoLegend.FlowMarks)
            {
                var l = Text(word, "lfb__mark");
                if (at >= 1) l.style.right = 0;
                else
                {
                    l.style.left = UnityEngine.UIElements.Length.Percent(at * 100);
                    if (at > 0) l.style.translate = new Translate(UnityEngine.UIElements.Length.Percent(-50), 0);
                }
                marks.Add(l);
            }
            box.Add(marks);
            return box;
        }

        /// <summary>Shades an element left to right through evenly spaced <paramref name="stops"/>.</summary>
        static void PaintStops(MeshGenerationContext ctx, Color[] stops)
        {
            var r = ctx.visualElement.contentRect;
            int n = stops.Length;
            if (n < 2 || r.width <= 0 || r.height <= 0) return;
            var mesh = ctx.Allocate(n * 2, (n - 1) * 6);
            for (int i = 0; i < n; i++)
            {
                float x = r.xMin + r.width * i / (n - 1);
                Color32 tint = stops[i];
                mesh.SetNextVertex(new Vertex { position = new Vector3(x, r.yMin, Vertex.nearZ), tint = tint });
                mesh.SetNextVertex(new Vertex { position = new Vector3(x, r.yMax, Vertex.nearZ), tint = tint });
            }
            for (int i = 0; i + 1 < n; i++)
            {
                ushort a = (ushort)(2 * i);
                mesh.SetNextIndex(a); mesh.SetNextIndex((ushort)(a + 2)); mesh.SetNextIndex((ushort)(a + 1));
                mesh.SetNextIndex((ushort)(a + 1)); mesh.SetNextIndex((ushort)(a + 2)); mesh.SetNextIndex((ushort)(a + 3));
            }
        }

        /// <summary>A dashed line across the middle of a swatch (no water reaches: the map's grey dashes).</summary>
        static void PaintDashes(MeshGenerationContext ctx, Color colour)
        {
            var r = ctx.visualElement.contentRect;
            var p = ctx.painter2D;
            p.fillColor = colour;
            float h = Mathf.Min(r.height, 5), y = r.center.y - h / 2;
            for (float x = r.xMin; x < r.xMax; x += 9)
            {
                float w = Mathf.Min(5.5f, r.xMax - x);
                p.BeginPath();
                p.MoveTo(new Vector2(x, y));
                p.LineTo(new Vector2(x + w, y));
                p.LineTo(new Vector2(x + w, y + h));
                p.LineTo(new Vector2(x, y + h));
                p.ClosePath();
                p.Fill();
            }
        }
    }
}
