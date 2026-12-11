using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MountainPlanner.World.Lifts;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace MountainPlanner.Tests
{
    // Guards the imported lift assets (decisions LP1-LP8, tools/assets/lifts/README.md): triangle budgets
    // per LOD from budgets.json, shadows only on the near LODs, moving parts centred on their axles, sockets
    // on the rope (each terminal against its own maker's spec), the mesh channels the lift shader reads, the lift
    // frame's handedness, snow guns standing at grade on a hinge, and our naming; and the posable parts (task P3-07):
    // nested pivots that round-trip through the FBX, parents that carry their children rigidly, and safe ranges; and a
    // fixed-grip terminal's heads (drive at either end): one shown at a time, each within budget and on the rope; and the
    // surface lifts (the Monta T-bar): their own kinds and budgets, each terminal's ropes at its own height; and the
    // Glidepath magic carpet: modules that join end to end at belt height, stations that meet them there, gallery
    // panes on the clearer glass (owner C17), and every LOD group fading as its kind's budget says; and the CSE Super Lynx
    // fan gun (task 4.33): its head's pivot, nozzle and spinning propeller, its carriage's head socket, tilt numbers and
    // spring, and no livery.
    public sealed class LiftAssetTests
    {
        const string SetPath = "Assets/MountainPlanner/Art/Lifts/LiftModels.asset";
        const string ArtRoot = "Assets/MountainPlanner/Art/Lifts";
        const float Mm = 0.001f;
        /// <summary>Our makers' code names, as asset id prefixes (decision LP3).</summary>
        static readonly string[] Makers = { "sessellift_fgq4_", "sessellift_fgd2_", "sessellift_fgt3_", "sessellift_d6_", "sessellift_d4_", "sessellift_g8_", "sessellift_stern", "sle_",
            "monta_fg4_", "monta_fg3_", "monta_fg2_", "monta_tbar_", "chairworks_chair_", "glidepath_carpet", "cse_super_lynx_", "skogkatt_" };
        /// <summary>A carpet module's belt top above its origin at grade (glidepath_carpet.json section.beltTop).</summary>
        const float CarpetBelt = 0.35f;

        [Serializable] sealed class LodBudget { public int lod; public int maxTris; public float untilM; }
        [Serializable] sealed class KindBudget { public LodBudget[] lods; public int shadowLods; public bool crossFade; }
        [Serializable] sealed class Budgets { public KindBudget terminal; public KindBudget terminal_footing; public KindBudget chair; public KindBudget tower_head; public KindBudget tower_mast; public KindBudget tower_base; public KindBudget snowgun;
            public KindBudget terminal_detach; public KindBudget chair_detach; public KindBudget tower_head_wide;
            public KindBudget surface_terminal; public KindBudget surface_tower_head; public KindBudget surface_mast; public KindBudget surface_base;
            public KindBudget surface_hut; public KindBudget surface_carrier;
            public KindBudget carpet_segment; public KindBudget carpet_station; public KindBudget carpet_gallery; public KindBudget carrier_cabin;
            public KindBudget fangun; public KindBudget groomer; }
        [Serializable] sealed class Common { public float ropeElevation; public float lineGauge; }
        [Serializable] sealed class Spec { public Common common; }

        static string RepoPath(string relative) => Path.Combine(Path.GetDirectoryName(Application.dataPath), relative);

        static Budgets LoadBudgets() => JsonUtility.FromJson<Budgets>(File.ReadAllText(RepoPath("tools/assets/lifts/budgets.json")));
        /// <summary>The spec an asset was built from: its model's, named by the id's first two words (monta_fg3_drive:
        /// monta_fg3.json) when that spec has a common block, else the Sessellift quad's; an overlay's common values over
        /// its base's.</summary>
        static Spec LoadSpec(string assetId)
        {
            var words = assetId.Split('_');
            string own = words.Length > 2 ? RepoPath($"tools/assets/lifts/{words[0]}_{words[1]}.json") : null;
            var spec = own != null && File.Exists(own) ? JObject.Parse(File.ReadAllText(own)) : null;
            if (spec?["common"] == null) spec = JObject.Parse(File.ReadAllText(RepoPath("tools/assets/lifts/sessellift_fgq4.json")));
            var common = (JObject)spec["common"];
            if (spec["base"] != null)
            {
                var merged = (JObject)JObject.Parse(File.ReadAllText(RepoPath($"tools/assets/lifts/{spec["base"]}")))["common"];
                merged.Merge(common);
                common = merged;
            }
            // a surface lift's spec has no line-wide rope elevation: each terminal carries its own
            return new Spec { common = new Common { ropeElevation = (float?)common["ropeElevation"] ?? 0f, lineGauge = (float)common["lineGauge"] } };
        }

        static KindBudget BudgetFor(Budgets b, string kind) => kind switch
        {
            "terminal" => b.terminal,
            "terminal_footing" => b.terminal_footing,
            "chair" => b.chair,
            "tower_head" => b.tower_head,
            "tower_mast" => b.tower_mast,
            "tower_base" => b.tower_base,
            "snowgun" => b.snowgun,
            "terminal_detach" => b.terminal_detach,
            "chair_detach" => b.chair_detach,
            "tower_head_wide" => b.tower_head_wide,
            "surface_terminal" => b.surface_terminal,
            "surface_tower_head" => b.surface_tower_head,
            "surface_mast" => b.surface_mast,
            "surface_base" => b.surface_base,
            "surface_hut" => b.surface_hut,
            "surface_carrier" => b.surface_carrier,
            "carpet_segment" => b.carpet_segment,
            "carpet_station" => b.carpet_station,
            "carpet_gallery" => b.carpet_gallery,
            "carrier_cabin" => b.carrier_cabin,
            "fangun" => b.fangun,
            "groomer" => b.groomer,
            _ => throw new ArgumentException(kind),
        };

        static IEnumerable<GameObject> Prefabs()
        {
            var set = AssetDatabase.LoadAssetAtPath<LiftModelSet>(SetPath);
            if (set == null) yield break;
            foreach (var p in set.Prefabs) yield return p;
        }

        static IEnumerable<TestCaseData> Cases() => Prefabs().Select(p => new TestCaseData(p).SetName("{m}(" + p.name + ")"));

        /// <summary>Each way an asset can show: a fixed-grip terminal's head indices (<see cref="LiftRig.Heads"/>), else
        /// -1 (the whole asset).</summary>
        static int[] Views(LiftRig rig) => rig.Heads == null || rig.Heads.Length == 0 ? new[] { -1 } : Enumerable.Range(0, rig.Heads.Length).ToArray();

        /// <summary>The pivots of every head but the one shown in <paramref name="view"/>: what the view leaves out.</summary>
        static Transform[] Hidden(LiftRig rig, int view) => rig.Heads == null ? new Transform[0]
            : rig.Heads.Where((h, i) => i != view).SelectMany(h => h.Pivots.Select(p => rig.Pivots[p])).ToArray();

        static bool Shows(Component c, Transform[] hidden) => !hidden.Any(c.transform.IsChildOf);

        static string Prefix(LiftRig rig, int view) => view < 0 ? "" : rig.Heads[view].Prefix;

        static string ViewName(LiftRig rig, int view) => view < 0 ? "" : $" ({rig.Heads[view].Key} head)";

        static int Triangles(Renderer r)
        {
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            int tris = 0;
            for (int s = 0; s < mesh.subMeshCount; s++) tris += (int)mesh.GetIndexCount(s) / 3;
            return tris;
        }

        [Test]
        public void TheLiftLibraryIsImported()
        {
            var set = AssetDatabase.LoadAssetAtPath<LiftModelSet>(SetPath);
            Assert.That(set, Is.Not.Null, "Run Mountain Planner ▸ Import Lifts (demo.bat 22).");
            Assert.That(set.Prefabs, Is.Not.Empty);
            Assert.That(set.Prefabs, Has.None.Null);
        }

        [TestCaseSource(nameof(Cases))]
        public void EveryLodIsWithinItsTriangleBudget(GameObject prefab)
        {
            var rig = prefab.GetComponent<LiftRig>();
            var budget = BudgetFor(LoadBudgets(), rig.Kind);
            var lods = prefab.GetComponent<LODGroup>().GetLODs();
            Assert.That(lods.Length, Is.EqualTo(budget.lods.Length));
            // a terminal with heads draws one at a time: the budget holds for the body with each head
            foreach (int view in Views(rig))
            {
                var hidden = Hidden(rig, view);
                int previous = int.MaxValue;
                for (int i = 0; i < lods.Length; i++)
                {
                    int tris = lods[i].renderers.Where(r => Shows(r, hidden)).Sum(Triangles);
                    Assert.That(tris, Is.LessThanOrEqualTo(budget.lods[i].maxTris), $"LOD{i}{ViewName(rig, view)}");
                    Assert.That(tris, Is.LessThan(previous), $"LOD{i} must have fewer triangles than LOD{i - 1}{ViewName(rig, view)}");
                    previous = tris;
                }
            }
            for (int i = 1; i < lods.Length; i++)
                Assert.That(lods[i].screenRelativeTransitionHeight, Is.LessThan(lods[i - 1].screenRelativeTransitionHeight));
        }

        [TestCaseSource(nameof(Cases))]
        public void LodsSwitchAtTheBudgetedDistances(GameObject prefab)
        {
            // At lodBias 1 and the reference 60-degree field of view, LODn must hand over at budgets.json untilM.
            var budget = BudgetFor(LoadBudgets(), prefab.GetComponent<LiftRig>().Kind);
            var group = prefab.GetComponent<LODGroup>();
            var lods = group.GetLODs();
            float tanHalf = Mathf.Tan(30f * Mathf.Deg2Rad);
            for (int i = 0; i < lods.Length; i++)
            {
                float metres = group.size / (2f * tanHalf * lods[i].screenRelativeTransitionHeight);
                Assert.That(metres, Is.EqualTo(budget.lods[i].untilM).Within(budget.lods[i].untilM * 0.05f), $"LOD{i} switches at {metres:F0} m");
            }
        }

        [TestCaseSource(nameof(Cases))]
        public void OnlyTheNearLodsCastShadows(GameObject prefab)
        {
            var budget = BudgetFor(LoadBudgets(), prefab.GetComponent<LiftRig>().Kind);
            var lods = prefab.GetComponent<LODGroup>().GetLODs();
            for (int i = 0; i < lods.Length; i++)
                foreach (var r in lods[i].renderers)
                    Assert.That(r.shadowCastingMode, Is.EqualTo(i < budget.shadowLods ? ShadowCastingMode.On : ShadowCastingMode.Off), r.name);
        }

        [TestCaseSource(nameof(Cases))]
        public void MovingPartsAreCentredOnTheirAxles(GameObject prefab)
        {
            var rig = prefab.GetComponent<LiftRig>();
            Assert.That(rig.Pivots.Length, Is.EqualTo(rig.PivotAxes.Length));
            Assert.That(rig.PivotHinged, Has.Length.EqualTo(rig.Pivots.Length), "PivotHinged");
            for (int i = 0; i < rig.Pivots.Length; i++)
            {
                var pivot = rig.Pivots[i];
                Assert.That(pivot.localRotation, Is.EqualTo(Quaternion.identity), pivot.name);
                Assert.That(pivot.localScale, Is.EqualTo(Vector3.one), pivot.name);
                var axis = rig.PivotAxes[i].normalized;
                // only the pivot's own meshes: a nested pivot's are checked under that pivot. A hinged part (a snow
                // gun's lance, a train's yoke, the chair's hanger) swings about a pin off its middle.
                foreach (Transform child in pivot)
                {
                    var filter = child.GetComponent<MeshFilter>();
                    if (filter == null) continue;
                    Assert.That(filter.transform.localPosition.magnitude, Is.LessThan(Mm), filter.name);
                    if (rig.PivotHinged[i]) continue;
                    var centre = filter.sharedMesh.bounds.center;
                    if (Mathf.Max(Mathf.Abs(axis.x), Mathf.Abs(axis.y), Mathf.Abs(axis.z)) < 0.999f)
                        centre = CentreAcross(filter.sharedMesh, axis);   // a tilted axle (the D6's bullwheel)
                    var across = centre - axis * Vector3.Dot(centre, axis);
                    Assert.That(across.magnitude, Is.LessThan(Mm), $"{filter.name} is off its axle by {across.magnitude * 1000:F1} mm");
                }
            }
        }

        /// <summary>The middle of a mesh's extent across a tilted axle, measured in the axle's own frame (a world-aligned
        /// box's centre wanders off a tilted axle when the part isn't symmetric along it).</summary>
        static Vector3 CentreAcross(Mesh mesh, Vector3 axis)
        {
            var toAxle = Quaternion.FromToRotation(axis, Vector3.up);
            Vector3 lo = Vector3.positiveInfinity, hi = Vector3.negativeInfinity;
            foreach (var v in mesh.vertices)
            {
                var p = toAxle * v;
                lo = Vector3.Min(lo, p);
                hi = Vector3.Max(hi, p);
            }
            return Quaternion.Inverse(toAxle) * ((lo + hi) / 2f);
        }

        [TestCaseSource(nameof(Cases))]
        public void RopeSocketsAreOnTheRope(GameObject prefab)
        {
            var rig = prefab.GetComponent<LiftRig>();
            if (rig.Kind == "chair" || rig.Kind == "chair_detach" || rig.Kind == "surface_carrier" || rig.Kind == "carrier_cabin") Assert.Ignore("Chairs and carriers hang from the rope; no rope sockets.");
            if (rig.Kind == "tower_mast" || rig.Kind == "tower_base" || rig.Kind == "surface_mast" || rig.Kind == "surface_base")
                Assert.Ignore("Mast sections and bases carry no rope.");
            if (rig.Kind == "surface_hut") Assert.Ignore("The operator hut carries no rope.");
            if (rig.Kind == "snowgun" || rig.Kind == "fangun") Assert.Ignore("Snow guns carry no rope.");
            if (rig.Kind == "terminal_footing") Assert.Ignore("A terminal's footing carries no rope.");
            if (rig.Kind == "groomer") Assert.Ignore("A groomer carries no rope.");
            if (rig.Kind.StartsWith("carpet_", StringComparison.Ordinal)) Assert.Ignore("A magic carpet carries no rope.");
            var common = LoadSpec(prefab.name).common;
            if (rig.Kind == "tower_head" || rig.Kind == "tower_head_wide" || rig.Kind == "surface_tower_head")
            {
                // a tower head carries both ropes at the line gauge, level with each other, at the height its type
                // puts them (support over the crossbeam, hold-down below it)
                var left = rig.Socket("rope_left");
                var right = rig.Socket("rope_right");
                Assert.That(left, Is.Not.Null, "socket_rope_left");
                Assert.That(right, Is.Not.Null, "socket_rope_right");
                Assert.That(Mathf.Abs(right.localPosition.x - common.lineGauge * Mm / 2), Is.LessThan(2 * Mm), "rope_right on the line gauge");
                Assert.That(Mathf.Abs(left.localPosition.x + common.lineGauge * Mm / 2), Is.LessThan(2 * Mm), "rope_left on the line gauge");
                Assert.That(Mathf.Abs(left.localPosition.y - right.localPosition.y), Is.LessThan(Mm), "both ropes at one height");
                return;
            }
            var line = rig.Socket("line");
            Assert.That(line, Is.Not.Null, "socket_line");
            // the rope sockets, every head's (top6_rope_right_out)
            var rope = rig.Sockets.Where(s => Views(rig).Any(v => s.name.Contains("_socket_" + Prefix(rig, v) + "rope_"))).ToArray();
            Assert.That(rope, Is.Not.Empty);
            // a surface lift's terminals carry their own rope heights (the T-bar's 3.4 m bottom, 4.5 m top: D8, Q4), at
            // the bullwheel; its top station's breakover rows lead the rope down to the line
            bool surface = rig.Kind == "surface_terminal";
            float ropeY = surface ? rig.Socket("rope_right_bw").localPosition.y : common.ropeElevation * Mm;
            foreach (var s in rope)
            {
                var p = prefab.transform.InverseTransformPoint(s.position);
                var l = prefab.transform.InverseTransformPoint(line.position);
                Assert.That(Mathf.Abs(Mathf.Abs(p.x - l.x) - common.lineGauge * Mm / 2), Is.LessThan(2 * Mm), s.name);
                // level at the rope elevation, except where the rope leaves a row levelled at its first sheave: up out
                // of a bottom head's hold-down row (the return's out sockets, owner), down over a top head's support
                // row (drive at either end), by less than a metre and a half, further up the line than the row
                string name = s.name.Substring(s.name.IndexOf("_socket_", StringComparison.Ordinal) + "_socket_".Length);
                var hold = name.EndsWith("_out", StringComparison.Ordinal) ? rig.Socket(name.Substring(0, name.Length - 4) + "_hold") : null;
                bool top = rig.Heads != null && rig.Heads.Any(h => h.End == "top" && h.Sockets.Contains(name))
                    || surface && rig.Socket("carrier_unload") != null;
                if (rig.Kind == "terminal_detach" && name.EndsWith("_bw", StringComparison.Ordinal))
                    // a detachable's bullwheel is lowered (and tilted) under the station rope: the rope comes off it
                    // up to a metre below the rope elevation, never above it
                    Assert.That(p.y, Is.GreaterThan(ropeY - 1f).And.LessThanOrEqualTo(ropeY + Mm), s.name);
                else if (hold != null)
                {
                    if (top)
                        Assert.That(p.y, Is.LessThan(ropeY - Mm).And.GreaterThan(ropeY - 1.5f), s.name);
                    else
                        Assert.That(p.y, Is.GreaterThan(ropeY + Mm).And.LessThan(ropeY + 1.5f), s.name);
                    Assert.That(p.z, Is.GreaterThan(prefab.transform.InverseTransformPoint(hold.position).z), s.name);
                }
                else
                    Assert.That(Mathf.Abs(p.y - ropeY), Is.LessThan(2 * Mm), s.name);
                Assert.That(s.localRotation, Is.EqualTo(Quaternion.identity), s.name);
            }
        }

        [TestCaseSource(nameof(Cases))]
        public void MeshesCarryTheLiftShaderChannels(GameObject prefab)
        {
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = filter.sharedMesh;
                var uv0 = new List<Vector2>();
                var data = new List<Vector2>();
                var swatch = new List<Vector2>();
                mesh.GetUVs(0, uv0);
                mesh.GetUVs(1, data);
                mesh.GetUVs(2, swatch);
                Assert.That(uv0.Count, Is.EqualTo(mesh.vertexCount), $"{filter.name} UV0 (detail)");
                Assert.That(data.Count, Is.EqualTo(mesh.vertexCount), $"{filter.name} UV1 (snow, livery)");
                Assert.That(swatch.Count, Is.EqualTo(mesh.vertexCount), $"{filter.name} UV2 (palette)");
                Assert.That(mesh.colors.Length, Is.EqualTo(mesh.vertexCount), $"{filter.name} vertex colour (AO)");
                // snow capacity 0-1; livery mask 0-1 (the primary colour), up to 2 for the accent (LT41: the carpet's glass)
                // a groomer's lenses carry the shader's lens marks instead: 5 (glows in its own colour) and 6 (flashes)
                bool lenses = prefab.GetComponent<LiftRig>().Kind == "groomer";
                Assert.That(data.All(d => d.x >= 0 && d.x <= 1 && d.y >= 0 && (d.y <= 2 || lenses && (d.y == 5 || d.y == 6))), $"{filter.name} data out of range");
            }
        }

        [TestCaseSource(nameof(Cases))]
        public void EveryAssetUsesOurNaming(GameObject prefab)
        {
            Assert.That(Makers.Any(m => prefab.name.StartsWith(m, StringComparison.Ordinal)), prefab.name);
            foreach (var t in prefab.GetComponentsInChildren<Transform>(true))
                Assert.That(t.name, Does.StartWith(prefab.name), t.name);
        }

        [Test]
        public void ArtFilesUseOurNaming()
        {
            foreach (string path in Directory.GetFiles(ArtRoot, "*", SearchOption.AllDirectories).Where(p => !p.EndsWith(".meta")))
            {
                string name = Path.GetFileName(path);
                Assert.That(Makers.Any(m => name.StartsWith(m, StringComparison.Ordinal)) || name.StartsWith("lift_") || name.StartsWith("Lift"), name);
            }
        }

        [TestCaseSource(nameof(Cases))]
        public void SnowGunsStandAtGradeAndAimOnAHinge(GameObject prefab)
        {
            // A snow gun's origin is on its mast (or under its tripod's pivot) at grade. Its one moving part, the lance
            // or the ground gun's gun, hinges about X up on the mast or the tripod, and the nozzle is above and ahead
            // of the hinge: the gun fires along +Z.
            var rig = prefab.GetComponent<LiftRig>();
            if (rig.Kind != "snowgun") Assert.Ignore("Snow guns only.");
            Assert.That(rig.Socket("base").localPosition.magnitude, Is.LessThan(Mm), "the base socket is the origin, at grade");
            Assert.That(rig.Pivots.Length, Is.EqualTo(1), "one hinged part");
            Assert.That(Mathf.Abs(Vector3.Dot(rig.PivotAxes[0].normalized, Vector3.right)), Is.GreaterThan(0.999f), "hinged about X");
            var hinge = rig.Pivots[0].localPosition;
            Assert.That(hinge.y, Is.GreaterThan(0.9f), "the hinge stands on the mast or the tripod, not at the snow");
            var nozzle = rig.Socket("nozzle").localPosition;
            Assert.That(nozzle.y, Is.GreaterThan(hinge.y), "the nozzle is above the hinge");
            Assert.That(nozzle.z, Is.GreaterThan(hinge.z), "the gun fires along +Z");
        }

        [TestCaseSource(nameof(Cases))]
        public void TerminalsFaceTheLine(GameObject prefab)
        {
            // Lift frame: +Z toward the other terminal, +X right looking along +Z, +Y up. The bullwheel sits on or
            // behind the origin (-Z: the Sessellift's origin is its pier, the Monta's the wheel's axle), the rope
            // leaves toward the line (+Z), and the foundation reaches below the 0.00 level.
            var rig = prefab.GetComponent<LiftRig>();
            if (rig.Kind != "terminal") Assert.Ignore("Terminals only.");
            var bullwheel = rig.Pivot("bullwheel");
            Assert.That(bullwheel, Is.Not.Null);
            Assert.That(bullwheel.localPosition.z, Is.LessThanOrEqualTo(Mm), "the bullwheel must be on or behind the origin (-Z)");
            Assert.That(Mathf.Abs(bullwheel.localPosition.x), Is.LessThan(Mm), "the bullwheel is on the line centre");
            foreach (int view in Views(rig))
                foreach (string side in new[] { "left", "right" })
                {
                    var outgoing = rig.Socket($"{Prefix(rig, view)}rope_{side}_out");
                    var atWheel = rig.Socket($"rope_{side}_bw");
                    Assert.That(outgoing, Is.Not.Null, $"{side} rope's way out{ViewName(rig, view)}");
                    Assert.That(outgoing.localPosition.z, Is.GreaterThan(atWheel.localPosition.z), $"{side} rope must run toward the line (+Z){ViewName(rig, view)}");
                    Assert.That(Mathf.Sign(outgoing.localPosition.x), Is.EqualTo(side == "left" ? -1f : 1f), $"{side} rope must be on the {side} (X){ViewName(rig, view)}");
                }
            if (rig.Socket("pier_top") != null)
            {
                // the Sessellift's really tall piers (task P3-07): the footing is its own prefab; the pier runs on far
                // below grade under its top, so a raised terminal still stands on it
                Assert.That(rig.Socket("foundation_base"), Is.Null, "the footing (and its foundation_base) is its own prefab");
                Assert.That(rig.Socket("pier_top").localPosition.y, Is.GreaterThan(0f), "the pier's top is above the 0.00 level");
                float lowest = prefab.GetComponentsInChildren<MeshFilter>(true).Where(f => f.name == prefab.name + "_LOD0")
                    .Min(f => f.transform.localPosition.y + f.sharedMesh.bounds.min.y);
                Assert.That(lowest, Is.LessThan(-10f), "the pier reaches more than 10 m below the 0.00 level");
            }
            else
                Assert.That(rig.Socket("foundation_base").localPosition.y, Is.LessThan(-2f), "foundations reach at least 2 m below grade (LP7)");
            // Loaded chairs ride up on the right rope (counter-clockwise from above): +X at the bottom, -X at the top.
            if (rig.Heads == null || rig.Heads.Length == 0)
            {
                var loadOrUnload = rig.Socket("chair_load") ?? rig.Socket("chair_unload");
                Assert.That(loadOrUnload, Is.Not.Null, "a terminal marks where riders load or unload");
                Assert.That(Mathf.Sign(loadOrUnload.localPosition.x), Is.EqualTo(rig.Socket("chair_load") != null ? 1f : -1f));
            }
            else
                foreach (var head in rig.Heads)
                {
                    bool bottom = head.End == "bottom";
                    var chair = rig.Socket(head.Prefix + (bottom ? "chair_load" : "chair_unload"));
                    Assert.That(chair, Is.Not.Null, $"the {head.Key} head marks where riders {(bottom ? "load" : "unload")}");
                    Assert.That(Mathf.Sign(chair.localPosition.x), Is.EqualTo(bottom ? 1f : -1f), $"{head.Key} head's riders");
                }
        }

        [TestCaseSource(nameof(Cases))]
        public void TerminalFootingsSitBelowGrade(GameObject prefab)
        {
            // A terminal's footing (task P3-07) is placed by the game at the ground or pad under the pier: origin at
            // grade, the block wholly below it, its underside at least 2 m down (LP7).
            var rig = prefab.GetComponent<LiftRig>();
            if (rig.Kind != "terminal_footing") Assert.Ignore("Terminal footings only.");
            Assert.That(rig.Socket("foundation_base").localPosition.y, Is.LessThan(-2f), "foundation_base");
            Assert.That(rig.Socket("pier_seat").localPosition.y, Is.LessThan(0f), "pier_seat below grade");
            foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
                Assert.That(filter.transform.localPosition.y + filter.sharedMesh.bounds.max.y, Is.LessThanOrEqualTo(Mm), filter.name);
        }

        [TestCaseSource(nameof(Cases))]
        public void NestedPivotsRoundTripThroughTheFbx(GameObject prefab)
        {
            // Every pivot sits under its parent pivot's transform with no rotation at rest, at the position the Blender
            // build put it (to 1 mm, against tools/assets/lifts/out/lifts.json when a build is on disk).
            var rig = prefab.GetComponent<LiftRig>();
            Assert.That(rig.PivotParents, Has.Length.EqualTo(rig.Pivots.Length), "PivotParents");
            for (int i = 0; i < rig.Pivots.Length; i++)
            {
                int parent = rig.PivotParents[i];
                if (parent >= 0)
                    Assert.That(rig.Pivots[i].parent, Is.SameAs(rig.Pivots[parent]), rig.Pivots[i].name);
                else
                    Assert.That(rig.Pivots, Has.No.SameAs(rig.Pivots[i].parent), rig.Pivots[i].name + " is a top pivot");
                Assert.That(Quaternion.Angle(rig.Pivots[i].rotation, prefab.transform.rotation), Is.LessThan(0.01f), rig.Pivots[i].name);
            }
            string report = RepoPath("tools/assets/lifts/out/lifts.json");
            if (!File.Exists(report)) Assert.Ignore("No lift build on disk (tools/assets/lifts/out/lifts.json) to compare with.");
            var built = JObject.Parse(File.ReadAllText(report))["assets"]?[prefab.name]?["pivots"] as JObject;
            if (built == null) Assert.Ignore($"{prefab.name} is not in the build on disk.");
            Assert.That(built.Count, Is.EqualTo(rig.Pivots.Length), "pivot count");
            foreach (var p in built.Properties())
            {
                var pivot = rig.Pivot(p.Name);
                Assert.That(pivot, Is.Not.Null, p.Name);
                var pos = (JArray)p.Value["pos"];
                var want = new Vector3((float)pos[0], (float)pos[1], (float)pos[2]);
                var got = prefab.transform.InverseTransformPoint(pivot.position);
                Assert.That((got - want).magnitude, Is.LessThan(Mm), $"{p.Name} at {got:F4}, built at {want:F4}");
                if (p.Value["parent"]?.Type == JTokenType.String)
                    Assert.That(pivot.parent, Is.SameAs(rig.Pivot((string)p.Value["parent"])), $"{p.Name}'s parent");
            }
        }

        [TestCaseSource(nameof(Cases))]
        public void TurningAParentPivotMovesItsChildrenRigidly(GameObject prefab)
        {
            // Turn each pivot that carries others by up to 10 degrees about its axis (within its range): every pivot
            // and mesh under it must keep its place relative to it, a rigid turn about the parent's axle.
            var rig = prefab.GetComponent<LiftRig>();
            if (rig.PivotParents == null || !rig.PivotParents.Any(p => p >= 0)) Assert.Ignore("No nested pivots.");
            var go = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var r = go.GetComponent<LiftRig>();
                for (int i = 0; i < r.Pivots.Length; i++)
                {
                    if (!r.PivotParents.Contains(i)) continue;
                    var pivot = r.Pivots[i];
                    float angle = Mathf.Clamp(10f, r.PivotRange[i].x, r.PivotRange[i].y);
                    if (Mathf.Abs(angle) < 0.5f) angle = 10f;   // a rigid part (range 0) still turns rigidly in the test
                    var below = pivot.GetComponentsInChildren<Transform>(true).Where(t => t != pivot).ToArray();
                    var before = below.Select(t => go.transform.InverseTransformPoint(t.position)).ToArray();
                    var centre = go.transform.InverseTransformPoint(pivot.position);
                    var turn = Quaternion.AngleAxis(angle, r.PivotAxes[i]);
                    pivot.localRotation = turn;
                    for (int k = 0; k < below.Length; k++)
                    {
                        var want = centre + turn * (before[k] - centre);
                        var got = go.transform.InverseTransformPoint(below[k].position);
                        Assert.That((got - want).magnitude, Is.LessThan(Mm), $"{below[k].name} under {pivot.name}");
                    }
                    pivot.localRotation = Quaternion.identity;
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [TestCaseSource(nameof(Cases))]
        public void PivotRangesContainTheRestPose(GameObject prefab)
        {
            var rig = prefab.GetComponent<LiftRig>();
            Assert.That(rig.PivotRange, Has.Length.EqualTo(rig.Pivots.Length), "PivotRange");
            for (int i = 0; i < rig.Pivots.Length; i++)
            {
                Assert.That(rig.PivotRange[i].x, Is.LessThanOrEqualTo(0f).And.GreaterThanOrEqualTo(-180f), rig.Pivots[i].name);
                Assert.That(rig.PivotRange[i].y, Is.GreaterThanOrEqualTo(0f).And.LessThanOrEqualTo(180f), rig.Pivots[i].name);
            }
        }

        [TestCaseSource(nameof(Cases))]
        public void PosableHeadsCarryTheirTrainsAtEveryLod(GameObject prefab)
        {
            // Contract P3-07 M2: up close every train level is its own part on its pin; far out each side's whole train
            // is one part under that side's top pivot, never folded into the body, so it turns with the train.
            // A terminal with heads: per head, its own trains (prefixed, top6_eq_l) or the body's.
            var rig = prefab.GetComponent<LiftRig>();
            string[] topKinds = { "eq_", "yoke_", "block_", "beam_" };
            int lods = prefab.GetComponent<LODGroup>().lodCount;
            bool any = false;
            foreach (int view in Views(rig))
            {
                var hidden = Hidden(rig, view);
                string pivot = prefab.name + "_pivot_", prefix = Prefix(rig, view);
                string Bare(Transform p)
                {
                    string n = p.name.Substring(pivot.Length);
                    return prefix.Length > 0 && n.StartsWith(prefix, StringComparison.Ordinal) ? n.Substring(prefix.Length) : n;
                }
                var tops = Enumerable.Range(0, rig.Pivots.Length).Where(i => rig.PivotParents != null && rig.PivotParents[i] < 0)
                    .Select(i => rig.Pivots[i]).Where(p => !hidden.Contains(p) && topKinds.Any(Bare(p).StartsWith)).ToArray();
                if (tops.Length == 0) continue;
                any = true;
                Assert.That(tops.Length, Is.EqualTo(2), $"one train top pivot per rope{ViewName(rig, view)}");
                foreach (var top in tops)
                    for (int lod = 0; lod < lods; lod++)
                        Assert.That(top.GetComponentsInChildren<MeshFilter>(true).Any(f => f.name.EndsWith("_LOD" + lod)), $"{top.name} carries a LOD{lod} part");
            }
            if (!any) Assert.Ignore("No posable sheave trains.");
        }

        [TestCaseSource(nameof(Cases))]
        public void ATerminalShowsOneHeadAtATime(GameObject prefab)
        {
            // Drive at either end (owner, 2026-11-02): a fixed-grip terminal carries a head for each end (a top head in
            // 4, 6 and 8 sheave rows); the prefab shows its default head, plain-named, and ShowHead swaps them.
            var rig = prefab.GetComponent<LiftRig>();
            if (rig.Heads == null || rig.Heads.Length == 0) Assert.Ignore("One head.");
            Assert.That(rig.Heads[0].Default, "the default head first");
            Assert.That(rig.Heads.Count(h => h.Default), Is.EqualTo(1), "one default head");
            Assert.That(rig.ShownHead, Is.EqualTo(0), "the prefab shows its default head");
            // most carry a head for each end; a style that only drives at one end carries just its own end's (owner)
            Assert.That(rig.Heads.All(h => h.End == "bottom" || h.End == "top"), "each head serves an end");
            foreach (var head in rig.Heads)
            {
                Assert.That(head.Prefix, Is.EqualTo(head.Default ? "" : head.Key + "_"), head.Key);
                Assert.That(head.Pivots.Select(p => rig.Pivots[p].name), Has.Member($"{prefab.name}_pivot_{head.Key}_head"), head.Key + "'s steel");
                foreach (int p in head.Pivots)
                {
                    Assert.That(rig.Pivots[p].gameObject.activeSelf, Is.EqualTo(head.Default), rig.Pivots[p].name);
                    if (!head.Default) Assert.That(rig.Pivots[p].name, Does.StartWith($"{prefab.name}_pivot_{head.Prefix}"));
                }
                foreach (string s in head.Sockets) Assert.That(rig.Socket(s), Is.Not.Null, $"{head.Key}: socket {s}");
                if (head.End == "top" && head.Sheaves > 0) Assert.That(new[] { head.Sheaves }, Is.SubsetOf(new[] { 4, 6, 8 }), head.Key);
            }
            var go = UnityEngine.Object.Instantiate(prefab);
            try
            {
                var r = go.GetComponent<LiftRig>();
                Assert.That(r.ShowHead("no such head"), Is.False);
                for (int h = 0; h < r.Heads.Length; h++)
                {
                    Assert.That(r.ShowHead(r.Heads[h].Key), r.Heads[h].Key);
                    Assert.That(r.ShownHead, Is.EqualTo(h));
                    for (int o = 0; o < r.Heads.Length; o++)
                        foreach (int p in r.Heads[o].Pivots)
                            Assert.That(r.Pivots[p].gameObject.activeInHierarchy, Is.EqualTo(o == h), $"{r.Pivots[p].name} with the {r.Heads[h].Key} head shown");
                    Assert.That(r.HeadSocket("rope_right_out"), Is.SameAs(r.Socket(r.Heads[h].Prefix + "rope_right_out")), r.Heads[h].Key);
                }
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [TestCaseSource(nameof(Cases))]
        public void LodGroupsFadeAsTheirBudgetSays(GameObject prefab)
        {
            // budgets.json crossFade: a carpet's modules and bays switch hard (their neighbours switch with them), its
            // stations and the lift terminals crossfade
            var budget = BudgetFor(LoadBudgets(), prefab.GetComponent<LiftRig>().Kind);
            var group = prefab.GetComponent<LODGroup>();
            Assert.That(group.fadeMode, Is.EqualTo(budget.crossFade ? LODFadeMode.CrossFade : LODFadeMode.None));
        }

        static Vector3 Local(GameObject prefab, Transform socket) => prefab.transform.InverseTransformPoint(socket.position);

        [TestCaseSource(nameof(Cases))]
        public void CarpetModulesJoinEndToEndAtBeltHeight(GameObject prefab)
        {
            // a module (2 m, the 1 m filler), its side rails or its gallery bay: back socket at the belt top over the
            // origin, front socket one module length up the line at the same height, so the next one's back meets it
            var rig = prefab.GetComponent<LiftRig>();
            if (rig.Kind != "carpet_segment" && rig.Kind != "carpet_gallery" || rig.Socket("front") == null)
                Assert.Ignore("Carpet modules, rails and bays only.");
            var back = Local(prefab, rig.Socket("back"));
            var front = Local(prefab, rig.Socket("front"));
            float length = prefab.name.EndsWith("_1m", StringComparison.Ordinal) ? 1f : 2f;
            Assert.That(Vector3.Distance(back, new Vector3(0f, CarpetBelt, 0f)), Is.LessThan(Mm), "back socket");
            Assert.That(Vector3.Distance(front, new Vector3(0f, CarpetBelt, length)), Is.LessThan(Mm), "front socket");
            Assert.That(rig.Socket("back").localRotation, Is.EqualTo(Quaternion.identity));
            Assert.That(rig.Socket("front").localRotation, Is.EqualTo(Quaternion.identity));
        }

        [TestCaseSource(nameof(Cases))]
        public void CarpetStationsAndPortalsMeetTheModulesAtBeltHeight(GameObject prefab)
        {
            // the bottom station's belt_out takes the first module's back socket, the top's belt_in the last module's
            // front (the top station turned to face back down the line); a portal's gallery socket the first bay's back
            var rig = prefab.GetComponent<LiftRig>();
            var joint = rig.Kind == "carpet_station" ? rig.Socket("belt_out") ?? rig.Socket("belt_in")
                : rig.Kind == "carpet_gallery" && rig.Socket("front") == null ? rig.Socket("gallery") : null;
            if (joint == null) Assert.Ignore("Carpet stations and portals only.");
            var p = Local(prefab, joint);
            Assert.That(Mathf.Abs(p.x), Is.LessThan(Mm), joint.name + " on the centre line");
            Assert.That(Mathf.Abs(p.y - CarpetBelt), Is.LessThan(Mm), joint.name + " at the belt top");
            if (rig.Kind == "carpet_station") Assert.That(rig.Socket("post"), Is.Not.Null, "the control post's socket");
        }

        [TestCaseSource(nameof(Cases))]
        public void OnlyTheCarpetGalleryIsOnTheClearGlass(GameObject prefab)
        {
            // owner C17: the gallery's panes are on LiftGlassClear (45 % face-on) at every LOD; besides them only the G8
            // cabin's LOD0 uses it, for its panes seen from inside (the rider's view, task 4.24)
            var clear = AssetDatabase.LoadAssetAtPath<Material>($"{ArtRoot}/Materials/LiftGlassClear.mat");
            Assert.That(clear, Is.Not.Null, "LiftImport makes LiftGlassClear.mat");
            var lods = prefab.GetComponent<LODGroup>().GetLODs();
            bool bay = prefab.GetComponent<LiftRig>().Kind == "carpet_gallery" && prefab.GetComponent<LiftRig>().Socket("front") != null;
            for (int i = 0; i < lods.Length; i++)
            {
                bool uses = lods[i].renderers.Any(r => r.sharedMaterials.Contains(clear));
                bool inside = prefab.GetComponent<LiftRig>().Kind == "carrier_cabin" && i == 0;
                Assert.That(uses, Is.EqualTo(bay || inside),
                    $"LOD{i}: {(bay ? "a gallery bay's panes are" : inside ? "the cabin's inside panes are" : "only a gallery bay is")} on the clear glass");
                if (bay)
                    Assert.That(lods[i].renderers.Any(r => r.sharedMaterials.Any(m => m != null && m.name == "LiftGlass")), Is.False,
                        $"LOD{i}: no pane on the hood glass");
            }
        }

        [TestCaseSource(nameof(Cases))]
        public void ChairGripsFollowTheRopeWithThePlumbHangerBelow(GameObject prefab)
        {
            // Contract P3-07 M3: up close the Sessellift chair is a grip on the rope (its origin) carrying a hanger hinged
            // across the rope; the seats and the safety bar's hinge ride with the hanger.
            if (prefab.name != "sessellift_fgq4_chair") Assert.Ignore("The Sessellift chair only.");
            var rig = prefab.GetComponent<LiftRig>();
            var grip = rig.Pivot("grip");
            var hanger = rig.Pivot("hanger");
            Assert.That(grip, Is.Not.Null, "grip");
            Assert.That(hanger, Is.Not.Null, "hanger");
            Assert.That(grip.localPosition.magnitude, Is.LessThan(Mm), "the grip pivot is on the rope at the origin");
            Assert.That(hanger.parent, Is.SameAs(grip), "the hanger hangs from the grip");
            Assert.That(hanger.localPosition.y, Is.LessThan(0f), "the hinge is below the rope");
            int i = Array.IndexOf(rig.Pivots, hanger);
            Assert.That(Mathf.Abs(Vector3.Dot(rig.PivotAxes[i].normalized, Vector3.right)), Is.GreaterThan(0.999f), "hinged across the rope (X)");
            foreach (string s in new[] { "seat_1", "seat_2", "seat_3", "seat_4", "bar_hinge" })
                Assert.That(rig.Socket(s).IsChildOf(hanger), s + " rides with the hanger");
        }

        [Test]
        public void TheFanGunsHeadAndCarriageFit()
        {
            // Task 4.33: the head's origin is its pivot, the nozzle ring ahead of it (+Z, the way it fires) on the barrel's
            // axis, the propeller spinning about that axis; the carriage's head socket on its centre line at the pivot's
            // height, its tilt numbers (0 to 30 degrees, resting at 15) and its tilt spring on a pivot at the spring's base.
            // The gun has no livery (owner, 2026-11-30: the band came off).
            var head = Prefabs().FirstOrDefault(p => p.name == "cse_super_lynx_head");
            var carriage = Prefabs().FirstOrDefault(p => p.name == "cse_super_lynx_carriage");
            Assert.That(head, Is.Not.Null, "the head is imported");
            Assert.That(carriage, Is.Not.Null, "the carriage is imported");
            var h = head.GetComponent<LiftRig>();
            var c = carriage.GetComponent<LiftRig>();
            Assert.That(h.Kind, Is.EqualTo("fangun"));
            Assert.That(c.Kind, Is.EqualTo("fangun"));
            Assert.That(c.Maker + " " + c.CatalogName, Is.EqualTo("CSE Super Lynx"));
            Assert.That(h.Socket("pivot").localPosition.magnitude, Is.LessThan(Mm), "the head's origin is its pivot");
            var nozzle = h.Socket("nozzle").localPosition;
            Assert.That(nozzle.z, Is.GreaterThan(0.3f), "the nozzle ring is ahead of the pivot");
            Assert.That(new Vector2(nozzle.x, nozzle.y).magnitude, Is.LessThan(Mm), "the nozzle ring is on the barrel's axis");
            int prop = Array.FindIndex(h.Pivots, p => p.name.EndsWith("_pivot_prop", StringComparison.Ordinal));
            Assert.That(prop, Is.GreaterThanOrEqualTo(0), "the propeller is a moving part");
            Assert.That(h.Spins(prop), Is.True, "the propeller spins freely");
            Assert.That(Mathf.Abs(Vector3.Dot(h.PivotAxes[prop].normalized, Vector3.forward)), Is.GreaterThan(0.999f), "about the barrel's axis");
            var at = h.Pivots[prop].localPosition;
            Assert.That(new Vector2(at.x, at.y).magnitude, Is.LessThan(Mm), "the propeller is centred on the barrel's axis");
            Assert.That(Enumerable.Range(0, h.Pivots.Length).Count(h.Spins), Is.EqualTo(1), "nothing else spins");

            var socket = c.Socket("head").localPosition;
            Assert.That(Mathf.Abs(socket.x), Is.LessThan(Mm), "the head socket is on the centre line");
            Assert.That(socket.y, Is.EqualTo(c.Dim("pivotZ", float.NaN) / 1000f).Within(Mm), "at the pivot's height");
            Assert.That(socket.y, Is.EqualTo(1.595f).Within(0.01f));
            Assert.That(c.Dim("tiltMin", float.NaN), Is.EqualTo(0f));
            Assert.That(c.Dim("tiltMax", float.NaN), Is.EqualTo(30f));
            Assert.That(c.Dim("restTilt", float.NaN), Is.EqualTo(15f));
            Assert.That(c.Dim("noSuchNumber", -1f), Is.EqualTo(-1f), "a missing number falls back");
            var spring = c.Pivot("spring");
            Assert.That(spring, Is.Not.Null, "the tilt spring is a moving part");
            Assert.That((spring.position - c.Socket("tilt_base").position).magnitude, Is.LessThan(Mm), "on a pivot at its base");
            Assert.That(Enumerable.Range(0, c.Pivots.Length).Count(c.Spins), Is.Zero, "nothing on the carriage spins");

            foreach (var prefab in new[] { head, carriage })
            {
                Assert.That(prefab.GetComponent<LiftRig>().LiveryRenderers, Is.Empty, prefab.name);
                foreach (var f in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    var uv1 = new List<Vector2>();
                    f.sharedMesh.GetUVs(1, uv1);
                    Assert.That(uv1.All(v => v.y < 0.5f), f.name + " carries no livery (UV1 y)");
                }
            }
        }

        [Test]
        public void TheFanGunsTowerFits()
        {
            // Task 4.33 Gate 3: the platform tower's head socket on the mast's axis at the pivot's height, riding the swivel
            // (about +Y on the axis, its stop 150 degrees wide, parked in the middle: Rev I); the spring, the power lead's tilt part and the junction box on
            // the swivel too, the hose's end riding the tilt; the free hose a flexing part at its clip, its baked shapes all
            // there and all starting on the clip; at rest the tower's hose end where the head's tower version's own hose ends.
            // The tower model imports readable (the game bends the hose's meshes); no other lift model does.
            var tower = Prefabs().FirstOrDefault(p => p.name == "cse_super_lynx_tower");
            var head = Prefabs().FirstOrDefault(p => p.name == "cse_super_lynx_head_tower");
            Assert.That(tower, Is.Not.Null, "the tower is imported");
            Assert.That(head, Is.Not.Null, "the head's tower version is imported");
            var t = tower.GetComponent<LiftRig>();
            var h = head.GetComponent<LiftRig>();
            Assert.That(t.Kind, Is.EqualTo("fangun"));
            Assert.That(h.Kind, Is.EqualTo("fangun"));
            Assert.That(t.Maker + " " + t.CatalogName, Is.EqualTo("CSE Super Lynx tower"));
            Assert.That(h.Maker + " " + h.CatalogName, Is.EqualTo("CSE Super Lynx head"));
            Vector3 At(Transform x) => tower.transform.InverseTransformPoint(x.position);

            var socket = At(t.Socket("head"));
            Assert.That(new Vector2(socket.x, socket.z).magnitude, Is.LessThan(Mm), "the head socket on the mast's axis");
            Assert.That(socket.y, Is.EqualTo(t.Dim("pivotZ", float.NaN) / 1000f).Within(Mm), "at the pivot's height");
            Assert.That(socket.y, Is.EqualTo(5.5f).Within(0.01f));
            var swivel = t.Pivot("swivel");
            Assert.That(swivel, Is.Not.Null, "the swivel is a moving part");
            int si = Array.IndexOf(t.Pivots, swivel);
            Assert.That(Vector3.Dot(t.PivotAxes[si].normalized, Vector3.up), Is.GreaterThan(0.999f), "it turns about +Y");
            var sw = At(swivel);
            Assert.That(new Vector2(sw.x, sw.z).magnitude, Is.LessThan(Mm), "on the mast's axis");
            float yawMin = t.Dim("yawMin", float.NaN), yawMax = t.Dim("yawMax", float.NaN);
            Assert.That(yawMin, Is.EqualTo(-125f), "Rev I: toward the basket the hose stops it at +25");
            Assert.That(yawMax, Is.EqualTo(25f));
            Assert.That(t.Dim("parkYaw", float.NaN), Is.EqualTo((yawMin + yawMax) / 2f), "parked in the middle (owner, Rev I)");
            Assert.That(t.Dim("tiltMin", float.NaN), Is.EqualTo(0f));
            Assert.That(t.Dim("tiltMax", float.NaN), Is.EqualTo(30f));
            Assert.That(t.Dim("restTilt", float.NaN), Is.EqualTo(15f));
            foreach (string s in new[] { "head", "power", "air_out", "tilt_base", "tilt_top" })
                Assert.That(t.Socket(s).IsChildOf(swivel), s + " rides the swivel");
            Assert.That(t.Pivot("spring").IsChildOf(swivel), "the spring rides the swivel");
            var tilt = t.Pivot("tilt");
            Assert.That(tilt.IsChildOf(swivel), "the power lead's tilt part rides the swivel");
            Assert.That(t.Socket("hose_end").IsChildOf(tilt), "the hose's end rides the tilt");
            Assert.That((At(tilt) - socket).magnitude, Is.LessThan(Mm), "the tilt part turns about the head's pivot");

            var hose = t.Pivot("hose");
            Assert.That(hose, Is.Not.Null, "the free hose is a flexing part");
            Assert.That(hose.IsChildOf(swivel), Is.False, "it hangs from the mast, not the swivel");
            var clip = At(t.Socket("hose_clip"));
            Assert.That((At(hose) - clip).magnitude, Is.LessThan(Mm), "its pivot at the clip");
            Assert.That(t.Dim("hoseGridSwivel", float.NaN), Is.EqualTo(5f));
            Assert.That(t.Dim("hoseGridTilt", float.NaN), Is.EqualTo(5f));
            var park = t.Path("hose_park");
            Assert.That(park, Is.Not.Null.And.Length.GreaterThan(10), "its park shape");
            int shapes = 0;
            int parkStep = Mathf.RoundToInt((t.Dim("parkYaw", float.NaN) - yawMin) / 5f);
            for (int i = 0, s = (int)yawMin; s <= yawMax; i++, s += 5)
                for (int j = 0, a = 0; a <= 30; j++, a += 5)
                {
                    var shape = t.Path(MountainPlanner.Presentation.Lifts.FlexHose.ShapeName(i, j));
                    Assert.That(shape, Is.Not.Null, $"the hose's shape at swivel {s}, tilt {a}");
                    Assert.That(shape.Length, Is.EqualTo(park.Length), "every shape has the park shape's points");
                    Assert.That((shape[0] - clip).magnitude, Is.LessThan(Mm), $"starts on the clip (swivel {s}, tilt {a})");
                    shapes++;
                }
            Assert.That(shapes, Is.EqualTo(217));
            Assert.That((t.Path(MountainPlanner.Presentation.Lifts.FlexHose.ShapeName(parkStep, 3))[park.Length - 1] - park[park.Length - 1]).magnitude, Is.LessThan(Mm), "parked at the rest tilt");
            var end = At(t.Socket("hose_end"));
            var own = socket + h.Socket("hose").localPosition;   // at rest (swivel and tilt 0) the head sits unturned on its socket
            Assert.That((end - own).magnitude, Is.LessThan(Mm), "the free hose ends where the barrel's own hose ends");
            Assert.That(Enumerable.Range(0, t.Pivots.Length).Count(t.Spins), Is.Zero, "nothing on the tower spins");

            foreach (var prefab in new[] { tower, head })
            {
                Assert.That(prefab.GetComponent<LiftRig>().LiveryRenderers, Is.Empty, prefab.name);
                foreach (var f in prefab.GetComponentsInChildren<MeshFilter>(true))
                {
                    var uv1 = new List<Vector2>();
                    f.sharedMesh.GetUVs(1, uv1);
                    Assert.That(uv1.All(v => v.y < 0.5f), f.name + " carries no livery (UV1 y)");
                }
            }
            foreach (var prefab in Prefabs())
            {
                var filter = prefab.GetComponentInChildren<MeshFilter>(true);
                if (filter == null || filter.sharedMesh == null) continue;
                var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(filter.sharedMesh)) as ModelImporter;
                if (importer == null) continue;
                Assert.That(importer.isReadable, Is.EqualTo(prefab.name == "cse_super_lynx_tower"), prefab.name + " imports readable only if the game bends it");
            }
        }

        [Test]
        public void TheG8CabinHangsCentredUnderTheRopeWithEightSeats()
        {
            // Task 4.24: the cabin on the D6's grip, its hanger hinged across the rope, eight seats riding with it on two
            // benches facing each other, the cabin centred under the rope (owner, 2026-11-17).
            var prefab = Prefabs().FirstOrDefault(p => p.name == "sessellift_g8_cabin");
            Assert.That(prefab, Is.Not.Null, "imported");
            var rig = prefab.GetComponent<LiftRig>();
            Assert.That(rig.Kind, Is.EqualTo("carrier_cabin"));
            var grip = rig.Pivot("grip");
            var hanger = rig.Pivot("hanger");
            Assert.That(hanger.parent, Is.SameAs(grip), "the hanger hangs from the grip");
            var seats = Enumerable.Range(1, 8).Select(n => rig.Socket("seat_" + n)).ToArray();
            Assert.That(rig.Socket("seat_9"), Is.Null);
            foreach (var s in seats) Assert.That(s.IsChildOf(hanger), s.name + " rides with the hanger");
            int behind = seats.Count(s => prefab.transform.InverseTransformPoint(s.position).z < 0);
            Assert.That(behind, Is.EqualTo(4), "four a bench, either side of the hanger along the line");
            var go = UnityEngine.Object.Instantiate(prefab);
            try
            {
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var lod0 = go.GetComponent<LODGroup>().GetLODs()[0].renderers.Where(r => r != null).ToArray();
                var bounds = lod0[0].bounds;
                foreach (var r in lod0) bounds.Encapsulate(r.bounds);
                Assert.That(bounds.min.y, Is.EqualTo(-3.575f).Within(0.01f), "rope to the guide tube (LiftType.ChairDropMetres)");
                Assert.That(Mathf.Max(-bounds.min.x, bounds.max.x), Is.LessThan(1.35f), "within the type's 1.34 m half-width");
                Assert.That(Mathf.Abs(bounds.min.z + bounds.max.z) / 2, Is.LessThan(0.02f), "centred along the line");
            }
            finally { UnityEngine.Object.DestroyImmediate(go); }
        }
    }
}
