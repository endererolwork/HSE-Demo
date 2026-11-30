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

            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { texDir }))
            {
                var texPath = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(texPath) is TextureImporter ti)) continue;
                // Mixamo names its maps *_Diffuse, *_Normal, *_Specular, *_Gloss(iness), *_Opacity.
                bool isNormal = Path.GetFileNameWithoutExtension(texPath).IndexOf("Normal", System.StringComparison.OrdinalIgnoreCase) >= 0;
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
        /// Fresh URP Lit materials per renderer, built from the textures extracted from the FBX (the materials Unity
        /// imports from Mixamo FBX come out untextured, i.e. white): skin and hair keep their diffuse + normal maps,
        /// the top becomes a hospital gown (plain colour, tinted per patient at runtime, keeping the garment's folds),
        /// bottoms light trousers, shoes and eyelash cards hidden, hair alpha cut-out. Returns the gown renderers.
        /// </summary>
        static Renderer[] Dress(GameObject model, string key)
        {
            string matDir = Folder + "/Materials";
            if (!AssetDatabase.IsValidFolder(matDir)) AssetDatabase.CreateFolder(Folder, "Materials");
            string texDir = $"{Folder}/Textures/{key}";
            var textures = AssetDatabase.IsValidFolder(texDir)
                ? AssetDatabase.FindAssets("t:Texture2D", new[] { texDir }).Select(AssetDatabase.GUIDToAssetPath).ToList()
                : new List<string>();
            var gown = new List<Renderer>();
            var lit = Shader.Find("Universal Render Pipeline/Lit");

            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                string n = r.name.ToLowerInvariant();
                if (n.Contains("shoe") || n.Contains("sneaker") || n.Contains("boot") || n.Contains("eyelash"))
                {
                    r.enabled = false; // in bed / lash cards look worse than none at this distance
                    continue;
                }
                bool top = n.Contains("top") || n.Contains("shirt");
                bool bottom = n.Contains("bottom") || n.Contains("pants") || n.Contains("trouser");
                bool hair = n.Contains("hair");

                string part = top ? "Top" : bottom ? "Bottom" : hair ? "Hair" : "Body";
                string diffuse = PickTexture(textures, "Diffuse", part);
                string normal = PickTexture(textures, "Normal", part);
                if (hair) diffuse = WithOpacity(diffuse, PickTexture(textures, "Opacity", part)) ?? diffuse;

                var mats = r.sharedMaterials;
                if (mats.Length == 0) mats = new Material[1];
                for (int i = 0; i < mats.Length; i++)
                {
                    string path = $"{matDir}/{key}_{r.name}_{i}.mat";
                    var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (!m)
                    {
                        m = new Material(lit);
                        AssetDatabase.CreateAsset(m, path);
                    }
                    m.shader = lit;
                    m.SetFloat("_Metallic", 0f);
                    var nrm = normal != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(normal) : null;
                    m.SetTexture("_BumpMap", nrm);
                    if (nrm) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
                    m.SetFloat("_BumpScale", 1f);

                    if (top || bottom)
                    {
                        // Hospital gown / trousers: one plain colour over the garment's own folds.
                        m.SetTexture("_BaseMap", null);
                        m.SetColor("_BaseColor", top ? new Color(0.62f, 0.76f, 0.88f) : new Color(0.82f, 0.86f, 0.9f));
                        m.SetFloat("_Smoothness", 0.1f);
                        if (top && !gown.Contains(r)) gown.Add(r);
                    }
                    else
                    {
                        m.SetTexture("_BaseMap", diffuse != null ? AssetDatabase.LoadAssetAtPath<Texture2D>(diffuse) : null);
                        m.SetColor("_BaseColor", Color.white);
                        m.SetFloat("_Smoothness", hair ? 0.25f : 0.38f); // soft skin sheen
                        if (hair) CutOut(m);
                    }
                    EditorUtility.SetDirty(m);
                    mats[i] = m;
                }
                r.sharedMaterials = mats;
            }
            return gown.ToArray();
        }

        /// <summary>
        /// Texture of a kind (Diffuse/Normal/Opacity) for a body part. Mixamo sets are either one per part
        /// ("Remy_Top_Diffuse") or a shared atlas ("Ch01_1001_Diffuse", hair sometimes on "_1002_").
        /// </summary>
        static string PickTexture(List<string> textures, string kind, string part)
        {
            string Name(string p) => Path.GetFileNameWithoutExtension(p);
            var ofKind = textures.Where(p => Name(p).IndexOf(kind, System.StringComparison.OrdinalIgnoreCase) >= 0
                                             && !Name(p).EndsWith("_Alpha")).ToList();
            if (ofKind.Count == 0) return null;
            var byPart = ofKind.FirstOrDefault(p => Name(p).IndexOf("_" + part, System.StringComparison.OrdinalIgnoreCase) >= 0);
            if (byPart != null) return byPart;
            if (part == "Hair")
            {
                var second = ofKind.FirstOrDefault(p => Name(p).Contains("_1002"));
                if (second != null) return second;
            }
            return ofKind.FirstOrDefault(p => Name(p).Contains("_1001")) ??
                   ofKind.FirstOrDefault(p => Name(p).IndexOf("_Body", System.StringComparison.OrdinalIgnoreCase) >= 0) ??
                   ofKind[0];
        }

        /// <summary>Diffuse with the separate opacity map packed into alpha (URP cut-out reads base-map alpha).</summary>
        static string WithOpacity(string diffuse, string opacity)
        {
            if (diffuse == null || opacity == null) return null;
            string outPath = (Path.GetDirectoryName(diffuse) + "/" + Path.GetFileNameWithoutExtension(diffuse) + "_Alpha.png").Replace('\\', '/');
            if (!File.Exists(outPath))
            {
                var c = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                var a = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!c.LoadImage(File.ReadAllBytes(diffuse)) || !a.LoadImage(File.ReadAllBytes(opacity))) return null;
                var cp = c.GetPixels32();
                for (int y = 0; y < c.height; y++)
                for (int x = 0; x < c.width; x++)
                {
                    // Nearest sample so differently sized maps line up.
                    var o = a.GetPixel(x * a.width / c.width, y * a.height / c.height);
                    cp[y * c.width + x].a = (byte)(o.r * 255f);
                }
                c.SetPixels32(cp);
                File.WriteAllBytes(outPath, c.EncodeToPNG());
                Object.DestroyImmediate(c);
                Object.DestroyImmediate(a);
                AssetDatabase.ImportAsset(outPath);
                if (AssetImporter.GetAtPath(outPath) is TextureImporter ti)
                {
                    ti.alphaIsTransparency = true;
                    ti.maxTextureSize = 2048;
                    ti.SaveAndReimport();
                }
            }
            return outPath;
        }

        /// <summary>Hair cards: alpha cut-out, both sides, opaque queue.</summary>
        static void CutOut(Material m)
        {
            m.SetFloat("_Surface", 0);
            m.SetFloat("_AlphaClip", 1);
            m.SetFloat("_Cutoff", 0.4f);
            m.SetFloat("_Cull", 0);
            m.SetFloat("_ZWrite", 1);
            m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
            m.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        }
    }
}
