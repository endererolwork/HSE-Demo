using System.Collections.Generic;
using System.IO;
using System.Linq;
using HSE.Training;
using UnityEditor;
using UnityEngine;

namespace HSE.EditorTools
{
    /// <summary>
    /// Puts rigged humans on the bed when they are in Assets/HSE/ThirdParty/Patient (e.g. Mixamo characters,
    /// "FBX for Unity", T-pose): Men.fbx, Men2.fbx, Women.fbx ... Each patient record picks one (bodyModel, or by
    /// gender; a file name containing "Wom"/"Female" counts as female). Clothes become a hospital gown in the
    /// patient's colour and light trousers, shoes are hidden (in bed), hair uses alpha cut-out, textures are capped
    /// at 2K for Quest. The simple patient figure keeps its interaction points (wristband, puncture site, sockets,
    /// head anchor) but its body is hidden. Without models nothing changes.
    /// </summary>
    public static class PatientModelBuilder
    {
        public const string Folder = "Assets/HSE/ThirdParty/Patient";
        public const string ContainerName = "PatientModels";
        const float TargetHeight = 1.72f;

        static readonly string[] FigureParts =
        {
            "Torso", "Shoulder_R", "Shoulder_L", "Neck", "Skull", "Hair", "Nose", "Eye_R", "Eye_L", "Mouth", "Ear_R", "Ear_L",
            "UpperArm_R", "UpperArm_L", "Forearm_R", "AntecubitalFossa_R", "Hand_R", "Forearm_L", "Hand_L",
        };

        public static bool HasModels() =>
            AssetDatabase.IsValidFolder(Folder) && ModelPaths().Any();

        static IEnumerable<string> ModelPaths() =>
            AssetDatabase.FindAssets("t:Model", new[] { Folder }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".fbx", System.StringComparison.OrdinalIgnoreCase)).Distinct().OrderBy(p => p);

        /// <summary>Returns the container of the bodies, or null when no model has been added to the folder.</summary>
        public static GameObject TryAdd(Transform patientRoot, Vector3 elbowR, Vector3 wristR, Vector3 elbowL, Vector3 wristL)
        {
            if (!HasModels()) return null;

            var container = new GameObject(ContainerName);
            container.transform.SetParent(patientRoot, false);
            var switcher = container.AddComponent<PatientModelSwitcher>();

            Transform Anchor(string n, Vector3 p)
            {
                var t = new GameObject(n).transform;
                t.SetParent(patientRoot, false);
                t.localPosition = p;
                return t;
            }
            var anchors = new[] { Anchor("ElbowR_Target", elbowR), Anchor("WristR_Target", wristR), Anchor("ElbowL_Target", elbowL), Anchor("WristL_Target", wristL) };

            foreach (var path in ModelPaths())
            {
                string key = Path.GetFileNameWithoutExtension(path);
                PrepareImport(path, key);
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (!asset) continue;

                var model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
                model.name = "PatientModel_" + key;
                model.transform.SetParent(container.transform, false);
                FitHeight(model);
                var gown = Dress(model, key);
                foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    smr.updateWhenOffscreen = true; // posed far from its T-pose bounds

                model.AddComponent<HumanPatientPose>().Bind(patientRoot, anchors[0], anchors[1], anchors[2], anchors[3]);
                string lower = key.ToLowerInvariant();
                switcher.Add(key, lower.Contains("wom") || lower.Contains("female") || lower.Contains("girl"), model, gown);
                model.SetActive(false);
                Debug.Log("[HSE] Patient body added: " + path);
            }

            // Hide the simple figure's body; its anchors and colliders keep working.
            var figure = patientRoot.parent ? patientRoot.parent : patientRoot;
            foreach (var r in figure.GetComponentsInChildren<Renderer>(true))
                if (FigureParts.Contains(r.name) && !r.transform.IsChildOf(container.transform))
                    r.enabled = false;
            return container;
        }

        // ------------------------------------------------------------------ import

        /// <summary>Generic rig (posed by script), no animation, embedded textures extracted and capped at 2K.</summary>
        static void PrepareImport(string path, string key)
        {
            if (!(AssetImporter.GetAtPath(path) is ModelImporter imp)) return;
            bool changed = false;
            if (imp.animationType != ModelImporterAnimationType.Generic) { imp.animationType = ModelImporterAnimationType.Generic; changed = true; }
            if (imp.importAnimation) { imp.importAnimation = false; changed = true; }
            if (imp.materialImportMode != ModelImporterMaterialImportMode.ImportViaMaterialDescription)
            {
                imp.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                changed = true;
            }
            if (changed) imp.SaveAndReimport();

            string texDir = $"{Folder}/Textures/{key}";
            if (!AssetDatabase.IsValidFolder(texDir))
            {
                if (!AssetDatabase.IsValidFolder(Folder + "/Textures")) AssetDatabase.CreateFolder(Folder, "Textures");
                AssetDatabase.CreateFolder(Folder + "/Textures", key);
                if (imp.ExtractTextures(texDir))
                {
                    AssetDatabase.Refresh();
                    imp.SaveAndReimport();
                }
            }

            // Normal maps (whatever the files are called) are the textures the imported materials use as bump maps.
            var normals = new HashSet<string>();
            foreach (var m in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>())
                if (m.HasProperty("_BumpMap") && m.GetTexture("_BumpMap") is Texture t)
                    normals.Add(AssetDatabase.GetAssetPath(t));

            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { texDir }))
            {
                var texPath = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(texPath) is TextureImporter ti)) continue;
                bool isNormal = normals.Contains(texPath);
                var type = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                if (ti.maxTextureSize == 2048 && ti.textureType == type) continue;
                ti.maxTextureSize = 2048; // 4K sources; 2K is plenty in VR and keeps Quest memory down
                ti.textureType = type;
                ti.anisoLevel = 4;
                ti.SaveAndReimport();
            }
        }

        static void FitHeight(GameObject model)
        {
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) return;
            var b = renderers[0].bounds;
            foreach (var r in renderers) b.Encapsulate(r.bounds);
            if (b.size.y > 0.01f) model.transform.localScale *= TargetHeight / b.size.y;
        }

        // ------------------------------------------------------------------ clothes and materials

        /// <summary>
        /// Editable copies of the imported materials, per renderer: top -> gown (tinted per patient at runtime),
        /// bottoms -> light trousers, shoes hidden, hair cut-out. Returns the gown renderers.
        /// </summary>
        static Renderer[] Dress(GameObject model, string key)
        {
            string matDir = Folder + "/Materials";
            if (!AssetDatabase.IsValidFolder(matDir)) AssetDatabase.CreateFolder(Folder, "Materials");
            var gown = new List<Renderer>();

            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name.ToLowerInvariant();
                if (n.Contains("shoe") || n.Contains("sneaker") || n.Contains("boot"))
                {
                    r.enabled = false; // in bed
                    continue;
                }
                if (n.Contains("eyelash"))
                {
                    r.enabled = false; // opaque lash cards look worse than none at this distance
                    continue;
                }

                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i]) continue;
                    string path = $"{matDir}/{key}_{r.name}_{i}.mat";
                    var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (!m)
                    {
                        m = new Material(mats[i]);
                        AssetDatabase.CreateAsset(m, path);
                    }
                    else m.CopyPropertiesFromMaterial(mats[i]);

                    if (n.Contains("top") || n.Contains("shirt"))
                    {
                        Fabric(m, new Color(0.62f, 0.76f, 0.88f)); // hospital gown; patient colour comes at runtime
                        if (!gown.Contains(r)) gown.Add(r);
                    }
                    else if (n.Contains("bottom") || n.Contains("pants") || n.Contains("trouser"))
                        Fabric(m, new Color(0.8f, 0.85f, 0.9f));
                    else if (n.Contains("hair"))
                        CutOut(m);
                    else
                    {
                        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
                        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", Mathf.Min(m.GetFloat("_Smoothness"), 0.4f));
                    }
                    EditorUtility.SetDirty(m);
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
            return gown.ToArray();
        }

        /// <summary>Plain cotton in one colour, keeping the garment's own folds (normal map).</summary>
        static void Fabric(Material m, Color c)
        {
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
            if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", null);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.12f);
            if (m.HasProperty("_SpecGlossMap")) m.SetTexture("_SpecGlossMap", null);
            if (m.HasProperty("_MetallicGlossMap")) m.SetTexture("_MetallicGlossMap", null);
            m.DisableKeyword("_METALLICSPECGLOSSMAP");
            m.DisableKeyword("_SPECGLOSSMAP");
        }

        /// <summary>Hair cards: alpha cut-out, both sides, opaque queue.</summary>
        static void CutOut(Material m)
        {
            m.SetFloat("_Surface", 0);
            m.SetFloat("_AlphaClip", 1);
            m.SetFloat("_Cutoff", 0.45f);
            m.SetFloat("_Cull", 0);
            m.SetFloat("_ZWrite", 1);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
            m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.3f);
        }
    }
}
