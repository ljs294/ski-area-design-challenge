using System.Collections.Generic;
using System.IO;
using System.Linq;
using MountainPlanner.World.Lifts;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace MountainPlanner.Editor
{
    /// <summary>
    /// Brings the Blender lift assets (tools/assets/lifts/out, built by build-lifts.bat) into Unity: copies
    /// the FBX files and textures, makes the LiftStructure / LiftGlass / LiftChair materials, and saves one
    /// LODGroup prefab per asset with a <see cref="LiftRig"/> (pivots, sockets), plus the
    /// <see cref="LiftModelSet"/>. LOD switch distances and budgets come from tools/assets/lifts/budgets.json.
    ///
    /// Every pivot and socket is checked against out/lifts.json (to 1 mm) so an axis or pivot mistake in the
    /// FBX round trip fails the import instead of shipping.
    /// </summary>
    public static class LiftImport
    {
        public const string Source = "tools/assets/lifts/out";
        public const string BudgetsPath = "tools/assets/lifts/budgets.json";
        public const string SpecPath = "tools/assets/lifts/sessellift_fgq4.json";
        public const string Root = "Assets/MountainPlanner/Art/Lifts";
        public const string SetPath = Root + "/LiftModels.asset";
        public const string ShaderName = "MountainPlanner/LiftStructure";
        /// <summary>Vertical field of view the LOD distances are converted with (Unity's default camera).</summary>
        public const float ReferenceFov = 60f;
        const float Tolerance = 0.001f;

        [MenuItem("Mountain Planner/Import Lifts")]
        public static void Import()
        {
            string report = Path.Combine(Source, "lifts.json");
            if (!File.Exists(report)) throw new FileNotFoundException($"{report} is missing: run tools/assets/lifts/build-lifts.bat first.");
            var lifts = JObject.Parse(File.ReadAllText(report));
            if (lifts["failures"] is JArray failures && failures.Count > 0)
                throw new System.InvalidOperationException("The lift build reported failures: " + string.Join("; ", failures));
            var budgets = JObject.Parse(File.ReadAllText(BudgetsPath));
            var spec = JObject.Parse(File.ReadAllText(SpecPath));

            foreach (string sub in new[] { "Models", "Textures", "Materials", "Prefabs" }) Directory.CreateDirectory(Path.Combine(Root, sub));
            foreach (string f in Directory.GetFiles(Source, "*.fbx")) File.Copy(f, Path.Combine(Root, "Models", Path.GetFileName(f)), true);
            foreach (string f in Directory.GetFiles(Path.Combine(Source, "textures"), "*.png")) File.Copy(f, Path.Combine(Root, "Textures", Path.GetFileName(f)), true);
            AssetDatabase.Refresh();
            ConfigureTextures();

            var materials = Materials();
            var prefabs = new List<GameObject>();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            foreach (var asset in ((JObject)lifts["assets"]).Properties())
            {
                var info = (JObject)asset.Value;
                string fbx = $"{Root}/Models/{(string)info["fbx"]}";
                var importer = (ModelImporter)AssetImporter.GetAtPath(fbx) ?? throw new FileNotFoundException(fbx);
                ConfigureModel(importer, materials, Flexes(info));
                importer.SaveAndReimport();
                prefabs.Add(BuildPrefab(asset.Name, info, fbx, (JObject)budgets[(string)info["kind"]], spec));
            }

            var set = AssetDatabase.LoadAssetAtPath<LiftModelSet>(SetPath);
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<LiftModelSet>();
                AssetDatabase.CreateAsset(set, SetPath);
            }
            set.Maker = (string)spec["catalog"]["maker"];
            set.ModelName = (string)spec["catalog"]["name"];
            set.Prefabs = prefabs.ToArray();
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
            Debug.Log($"[LiftImport] {prefabs.Count} lift prefabs → {SetPath}");
        }

        static void ConfigureTextures()
        {
            foreach (string path in Directory.GetFiles(Path.Combine(Root, "Textures"), "*.png").Select(p => p.Replace('\\', '/')))
            {
                var ti = (TextureImporter)AssetImporter.GetAtPath(path);
                bool palette = Path.GetFileName(path) == "lift_palette.png";
                ti.textureType = TextureImporterType.Default;
                ti.sRGBTexture = palette;
                ti.alphaSource = TextureImporterAlphaSource.FromInput;
                ti.alphaIsTransparency = false;
                ti.mipmapEnabled = !palette;
                ti.filterMode = palette ? FilterMode.Point : FilterMode.Trilinear;
                ti.wrapMode = palette ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                ti.anisoLevel = palette ? 0 : 4;
                ti.textureCompression = palette ? TextureImporterCompression.Uncompressed : TextureImporterCompression.CompressedHQ;
                ti.SaveAndReimport();
            }
        }

        /// <summary>Material name in the FBX → Unity material.</summary>
        static Dictionary<string, Material> Materials()
        {
            var shader = Shader.Find(ShaderName) ?? Shader.Find("Universal Render Pipeline/Lit");
            var palette = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/lift_palette.png");
            var trim = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/lift_trim.png");
            var chairDetail = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/sessellift_fgq4_chair_detail.png");
            return new Dictionary<string, Material>
            {
                ["LiftStructure"] = MakeMaterial("LiftStructure", shader, palette, trim, false),
                ["LiftGlass"] = MakeMaterial("LiftGlass", shader, palette, trim, true),
                // the clearer glass (the carpet's gallery, owner C17): the same glass, less opaque face-on
                ["LiftGlassClear"] = MakeMaterial("LiftGlassClear", shader, palette, trim, true, GlassClearAlpha),
                ["LiftChair"] = MakeMaterial("LiftChair", shader, palette, chairDetail != null ? chairDetail : trim, false),
                // a tracked machine's grouser bars (task 4.33 build 4): the structure material with the track's roll on
                ["LiftTrack"] = Rolling(MakeMaterial("LiftTrack", shader, palette, trim, false)),
            };
        }

        /// <summary>LiftStructure.shader's _TRACK_ROLL: each bar's vertices slide and turn toward the next bar's place.</summary>
        public const string TrackRollKeyword = "_TRACK_ROLL";

        static Material Rolling(Material m)
        {
            m.EnableKeyword(TrackRollKeyword);
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>LiftGlass's face-on opacity (LiftStructure.shader's default) and LiftGlassClear's.</summary>
        public const float GlassAlpha = 0.75f, GlassClearAlpha = 0.45f;

        static Material MakeMaterial(string name, Shader shader, Texture2D palette, Texture2D detail, bool glass, float glassAlpha = GlassAlpha)
        {
            string path = $"{Root}/Materials/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            if (m.HasProperty("_PaletteMap")) m.SetTexture("_PaletteMap", palette);
            if (m.HasProperty("_DetailMap")) m.SetTexture("_DetailMap", detail);
            // no trim/detail texture yet (Gate 2): switch the detail off rather than rely on the default texture
            if (m.HasProperty("_DetailStrength")) m.SetFloat("_DetailStrength", detail != null ? 1f : 0f);
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
            if (m.HasProperty("_LiveryColor")) m.SetColor("_LiveryColor", new Color(0.72f, 0.12f, 0.09f));
            if (m.HasProperty("_Glass")) m.SetFloat("_Glass", glass ? 1 : 0);
            if (glass) m.EnableKeyword("_LIFT_GLASS"); else m.DisableKeyword("_LIFT_GLASS");
            if (glass)
            {
                if (m.HasProperty("_GlassAlpha")) m.SetFloat("_GlassAlpha", glassAlpha);
                m.SetOverrideTag("RenderType", "Transparent");
                if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.One);   // premultiplied (shader)
                if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 0);
                m.renderQueue = (int)RenderQueue.Transparent;
                m.SetShaderPassEnabled("ShadowCaster", false);
                m.SetShaderPassEnabled("DepthOnly", false);
                m.SetShaderPassEnabled("DepthNormals", false);
            }
            else
            {
                m.SetOverrideTag("RenderType", "Opaque");
                if (m.HasProperty("_SrcBlend")) m.SetFloat("_SrcBlend", (float)BlendMode.One);
                if (m.HasProperty("_DstBlend")) m.SetFloat("_DstBlend", (float)BlendMode.Zero);
                if (m.HasProperty("_ZWrite")) m.SetFloat("_ZWrite", 1);
                m.renderQueue = -1;
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        /// <summary>True when the asset has a part the game re-shapes (a pivot flagged <c>flex</c>: the fan gun tower's free
        /// hose, task 4.33 Gate 3): its model imports readable, so the game can read and bend its meshes in a player.</summary>
        static bool Flexes(JObject info) =>
            ((JObject)info["pivots"]).Properties().Any(p => (bool?)p.Value["flex"] ?? false);

        static void ConfigureModel(ModelImporter importer, Dictionary<string, Material> materials, bool readable)
        {
            importer.globalScale = 1;
            importer.useFileScale = true;
            importer.bakeAxisConversion = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.weldVertices = true;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.isReadable = readable;   // only a model the game re-shapes (Flexes); the rest keep no CPU copy
            importer.generateSecondaryUV = false;
            importer.preserveHierarchy = true;
            importer.importAnimation = false;
            importer.animationType = ModelImporterAnimationType.None;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importVisibility = false;
            importer.importBlendShapes = false;
            importer.addCollider = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            foreach (var kv in materials) importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), kv.Key), kv.Value);
        }

        static GameObject BuildPrefab(string id, JObject info, string fbx, JObject budget, JObject spec)
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(fbx);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(model);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            go.name = id;
            var existing = go.GetComponent<LODGroup>();
            if (existing != null) Object.DestroyImmediate(existing);

            var lodSpecs = (JArray)budget["lods"];
            int lodCount = lodSpecs.Count;
            int shadowLods = (int)budget["shadowLods"];
            var byLod = new List<Renderer>[lodCount];
            for (int i = 0; i < lodCount; i++) byLod[i] = new List<Renderer>();
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                int at = r.name.LastIndexOf("_LOD");
                if (at < 0 || !int.TryParse(r.name.Substring(at + 4), out int lod) || lod >= lodCount)
                    throw new System.InvalidOperationException($"{id}: renderer {r.name} has no valid _LODn suffix");
                byLod[lod].Add(r);
                r.shadowCastingMode = lod < shadowLods ? ShadowCastingMode.On : ShadowCastingMode.Off;
                r.receiveShadows = true;
                r.lightProbeUsage = LightProbeUsage.BlendProbes;
                r.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
            }

            var group = go.AddComponent<LODGroup>();
            // The group's size comes from its renderers, so assign them first (placeholder heights), measure,
            // then set the heights that put each switch at its budgets.json distance (at lodBias 1).
            var lods = new LOD[lodCount];
            for (int i = 0; i < lodCount; i++) lods[i] = new LOD(0.5f / (i + 1), byLod[i].ToArray());
            group.SetLODs(lods);
            group.RecalculateBounds();
            float size = group.size;
            float tanHalf = Mathf.Tan(ReferenceFov * 0.5f * Mathf.Deg2Rad);
            for (int i = 0; i < lodCount; i++)
                lods[i].screenRelativeTransitionHeight = Mathf.Min(0.999f, size / (2f * (float)lodSpecs[i]["untilM"] * tanHalf));
            for (int i = 1; i < lodCount; i++) lods[i].screenRelativeTransitionHeight = Mathf.Min(lods[i].screenRelativeTransitionHeight, lods[i - 1].screenRelativeTransitionHeight * 0.99f);
            bool crossFade = (bool)budget["crossFade"];
            group.fadeMode = crossFade ? LODFadeMode.CrossFade : LODFadeMode.None;
            group.animateCrossFading = crossFade;
            group.SetLODs(lods);

            var rig = go.AddComponent<LiftRig>();
            rig.AssetId = id;
            rig.Kind = (string)info["kind"];
            // the asset's own catalog entry (lifts.json, from its spec), else the Sessellift spec's name for its part
            string part = id.Substring(id.LastIndexOf('_') + 1);
            rig.Maker = (string)info["catalog"]?["maker"] ?? (string)spec["catalog"]["maker"];
            rig.CatalogName = (string)info["catalog"]?["name"] ?? (string)spec["catalog"]["parts"]?[part] ?? id;
            var all = go.GetComponentsInChildren<Transform>(true);
            var pivots = ((JObject)info["pivots"]).Properties().ToList();
            rig.Pivots = pivots.Select(p => all.First(t => t.name == $"{id}_pivot_{p.Name}")).ToArray();
            rig.PivotAxes = pivots.Select(p => ToVector((JArray)p.Value["axis"])).ToArray();
            // nested pivots (task P3-07): the parent's index, the hinge flag and the clash sweep's safe range
            var names = pivots.Select(p => p.Name).ToList();
            rig.PivotParents = pivots.Select(p => p.Value["parent"]?.Type == JTokenType.String ? names.IndexOf((string)p.Value["parent"]) : -1).ToArray();
            rig.PivotHinged = pivots.Select(p => (bool?)p.Value["hinge"] ?? false).ToArray();
            rig.PivotRange = pivots.Select(p => p.Value["range"] is JArray r ? new Vector2((float)r[0], (float)r[1]) : new Vector2(-180f, 180f)).ToArray();
            // task 4.33: the parts that spin freely (a fan gun's propeller), and the build's numbers (the carriage's tilt range)
            rig.PivotSpins = pivots.Select(p => (bool?)p.Value["spin"] ?? false).ToArray();
            var dims = (info["dims"] as JObject)?.Properties()
                .Where(p => p.Value.Type == JTokenType.Integer || p.Value.Type == JTokenType.Float).ToList() ?? new List<JProperty>();
            rig.DimNames = dims.Select(p => p.Name).ToArray();
            rig.DimValues = dims.Select(p => (float)p.Value).ToArray();
            // task 4.33 build 4: the socket each aimed part points at (a groomer's rams), and the build's number tables
            var socketNames = ((JObject)info["sockets"]).Properties().Select(s => s.Name).ToList();
            rig.PivotAimsAt = pivots.Select(p =>
            {
                if (p.Value["aimAt"]?.Type != JTokenType.String) return -1;
                int at = socketNames.IndexOf((string)p.Value["aimAt"]);
                return at >= 0 ? at : throw new System.InvalidOperationException($"{id}: pivot {p.Name} aims at unknown socket {p.Value["aimAt"]}");
            }).ToArray();
            rig.Tables = (info["tables"] as JObject)?.Properties()
                .Select(p => new LiftTable { Name = p.Name, Values = ((JArray)p.Value).Select(v => (float)v).ToArray() }).ToArray() ?? new LiftTable[0];
            // The FBX carries the pivots flat (Blender's FBX export misplaces a third level of nesting); nest them here,
            // keeping their places, so turning a pivot carries everything under it.
            for (int i = 0; i < pivots.Count; i++)
            {
                if (pivots[i].Value["parent"]?.Type == JTokenType.String && rig.PivotParents[i] < 0)
                    throw new System.InvalidOperationException($"{id}: pivot {pivots[i].Name}'s parent {pivots[i].Value["parent"]} is not a pivot");
                if (rig.PivotParents[i] >= 0) rig.Pivots[i].SetParent(rig.Pivots[rig.PivotParents[i]], true);
            }
            var sockets = ((JObject)info["sockets"]).Properties().ToList();
            rig.Sockets = sockets.Select(s => all.FirstOrDefault(t => t.name == $"{id}_socket_{s.Name}")
                ?? throw new System.InvalidOperationException($"{id}: socket {s.Name} is missing from the FBX")).ToArray();
            if (info["socketParents"] is JObject socketParents)   // sockets that ride with a pivot (the chair's seats)
                foreach (var sp in socketParents.Properties())
                    rig.Socket(sp.Name).SetParent(rig.Pivot((string)sp.Value) ?? throw new System.InvalidOperationException($"{id}: socket {sp.Name} rides with unknown pivot {sp.Value}"), true);
            rig.LiveryRenderers = go.GetComponentsInChildren<Renderer>(true).Where(r => r.name.StartsWith(id + "_LOD") && (rig.Kind == "terminal" || rig.Kind == "terminal_detach")).ToArray();
            ReadPathsAndFollows(rig, info);

            // The FBX round trip must keep every pivot and socket where the build put it.
            for (int i = 0; i < pivots.Count; i++) Expect(id, rig.Pivots[i], ToVector((JArray)pivots[i].Value["pos"]), go.transform);
            for (int i = 0; i < sockets.Count; i++) Expect(id, rig.Sockets[i], ToVector((JArray)sockets[i].Value), go.transform);
            ReadHeads(rig, info, names);

            string path = $"{Root}/Prefabs/{id}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return prefab;
        }

        /// <summary>
        /// Drive at either end (owner, 2026-11-02): a fixed-grip terminal's heads, the default first, and only the default
        /// shown; every other head's pivots (its steel and trains) left inactive in the prefab.
        /// </summary>
        static void ReadHeads(LiftRig rig, JObject info, List<string> pivotNames)
        {
            var heads = info["heads"] is JObject h ? h.Properties().OrderBy(p => (bool)p.Value["default"] ? 0 : 1).ToList() : new List<JProperty>();
            rig.Heads = heads.Select(p =>
            {
                var dims = p.Value["dims"] as JObject ?? new JObject();
                return new LiftHead
                {
                    Key = p.Name,
                    End = (string)p.Value["end"],
                    Default = (bool)p.Value["default"],
                    Prefix = (string)p.Value["prefix"],
                    Pivots = ((JArray)p.Value["pivots"]).Select(n =>
                    {
                        int i = pivotNames.IndexOf((string)n);
                        return i >= 0 ? i : throw new System.InvalidOperationException($"{rig.AssetId}: head {p.Name}'s pivot {n} is not a pivot");
                    }).ToArray(),
                    Sockets = ((JArray)p.Value["sockets"]).Select(s => (string)s).ToArray(),
                    Sheaves = (int?)dims["sheaves"] ?? 0,
                    Arc = (string)dims["arc"] ?? "",
                    RopeExitDeg = (float?)dims["ropeExitDeg"] ?? float.NaN,
                };
            }).ToArray();
            rig.ShownHead = -1;
            if (rig.Heads.Length > 0 && (!rig.Heads[0].Default || !rig.ShowHead(rig.Heads[0].Key)))
                throw new System.InvalidOperationException($"{rig.AssetId}: no default head to show");
        }

        /// <summary>LT41, G8: the asset's paths (a detachable station's rail) and the pivots that follow another.</summary>
        static void ReadPathsAndFollows(LiftRig rig, JObject info)
        {
            rig.Paths = info["paths"] is JObject paths
                ? paths.Properties().Select(p => new LiftPath { Name = p.Name, Points = ((JArray)p.Value).Select(v => ToVector((JArray)v)).ToArray() }).ToArray()
                : new LiftPath[0];
            var names = ((JObject)info["pivots"]).Properties().Select(p => p.Name).ToList();
            rig.PivotFollows = ((JObject)info["pivots"]).Properties()
                .Select(p => p.Value["follow"]?.Type == JTokenType.String ? names.IndexOf((string)p.Value["follow"]) : -1).ToArray();
        }

        /// <summary>
        /// Writes the paths and follow pivots (LT41, G8) onto the lift prefabs already imported, from a lift build's
        /// lifts.json (<c>-liftReport &lt;file&gt;</c>, else out/lifts.json), without copying the models again (no FBX churn).
        /// </summary>
        [MenuItem("Mountain Planner/Import Lift Paths")]
        public static void ImportPaths()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-liftReport");
            string report = i >= 0 && i + 1 < args.Length ? args[i + 1] : Path.Combine(Source, "lifts.json");
            var lifts = JObject.Parse(File.ReadAllText(report));
            int written = 0;
            foreach (var asset in ((JObject)lifts["assets"]).Properties())
            {
                string path = $"{Root}/Prefabs/{asset.Name}.prefab";
                var prefab = PrefabUtility.LoadPrefabContents(path);
                if (prefab == null) continue;
                try
                {
                    var rig = prefab.GetComponent<LiftRig>();
                    if (rig == null) continue;
                    ReadPathsAndFollows(rig, (JObject)asset.Value);
                    PrefabUtility.SaveAsPrefabAsset(prefab, path);
                    written++;
                }
                finally { PrefabUtility.UnloadPrefabContents(prefab); }
            }
            AssetDatabase.SaveAssets();
            Debug.Log($"[LiftImport] paths and follows written on {written} prefabs from {report}");
        }

        static void Expect(string id, Transform t, Vector3 expected, Transform root)
        {
            var local = root.InverseTransformPoint(t.position);
            if ((local - expected).magnitude > Tolerance)
                throw new System.InvalidOperationException($"{id}: {t.name} imported at {local:F4}, expected {expected:F4} (lifts.json)");
            if (Quaternion.Angle(t.rotation, root.rotation) > 0.01f || (t.lossyScale - Vector3.one).magnitude > 1e-4f)
                throw new System.InvalidOperationException($"{id}: {t.name} imported with rotation {t.localEulerAngles} / scale {t.lossyScale}; expected identity");
        }

        static Vector3 ToVector(JArray a) => new Vector3((float)a[0], (float)a[1], (float)a[2]);
    }
}
