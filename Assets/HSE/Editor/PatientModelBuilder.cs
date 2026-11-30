using System.Linq;
using HSE.Training;
using UnityEditor;
using UnityEngine;

namespace HSE.EditorTools
{
    /// <summary>
    /// Puts a rigged human on the bed when one is in Assets/HSE/ThirdParty/Patient (e.g. a Mixamo character,
    /// "FBX for Unity", T-pose). The simple patient figure stays for its interaction points (wristband, puncture site,
    /// cuff and tourniquet sockets, head anchor) but its body is hidden. Without a model nothing changes.
    /// </summary>
    public static class PatientModelBuilder
    {
        public const string Folder = "Assets/HSE/ThirdParty/Patient";
        const float TargetHeight = 1.72f;

        // Parts of the simple figure that the real model replaces (renderers hidden, colliders kept).
        static readonly string[] FigureParts =
        {
            "Torso", "Shoulder_R", "Shoulder_L", "Neck", "Skull", "Hair", "Nose", "Eye_R", "Eye_L", "Mouth", "Ear_R", "Ear_L",
            "UpperArm_R", "UpperArm_L", "Forearm_R", "AntecubitalFossa_R", "Hand_R", "Forearm_L", "Hand_L",
        };

        /// <summary>Returns the model instance, or null when no model has been added to the folder.</summary>
        public static GameObject TryAdd(Transform patientRoot, Vector3 elbowR, Vector3 wristR, Vector3 elbowL, Vector3 wristL)
        {
            if (!AssetDatabase.IsValidFolder(Folder)) return null;
            var path = AssetDatabase.FindAssets("t:Model", new[] { Folder }).Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
            if (path == null) return null;

            if (AssetImporter.GetAtPath(path) is ModelImporter imp &&
                (imp.animationType != ModelImporterAnimationType.Generic || imp.importAnimation))
            {
                imp.animationType = ModelImporterAnimationType.Generic; // bones are posed by HumanPatientPose
                imp.importAnimation = false;
                imp.SaveAndReimport();
            }
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (!asset) return null;

            var model = (GameObject)PrefabUtility.InstantiatePrefab(asset);
            model.name = "PatientModel";
            model.transform.SetParent(patientRoot, false);

            // Real-world size whatever units the FBX came in.
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length > 0)
            {
                var b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                if (b.size.y > 0.01f) model.transform.localScale *= TargetHeight / b.size.y;
            }
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                smr.updateWhenOffscreen = true; // posed far from its T-pose bounds

            Transform Anchor(string n, Vector3 p)
            {
                var t = new GameObject(n).transform;
                t.SetParent(patientRoot, false);
                t.localPosition = p;
                return t;
            }
            var pose = model.AddComponent<HumanPatientPose>();
            pose.Bind(patientRoot, Anchor("ElbowR_Target", elbowR), Anchor("WristR_Target", wristR),
                Anchor("ElbowL_Target", elbowL), Anchor("WristL_Target", wristL));

            // Hide the simple figure's body; its anchors and colliders keep working.
            var figure = patientRoot.parent ? patientRoot.parent : patientRoot;
            foreach (var r in figure.GetComponentsInChildren<Renderer>(true))
                if (FigureParts.Contains(r.name) && !r.transform.IsChildOf(model.transform))
                    r.enabled = false;

            Debug.Log("[HSE] Patient model added from " + path);
            return model;
        }
    }
}
