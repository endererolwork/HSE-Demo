using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace HSE.Training
{
    /// <summary>
    /// Shows a hand instead of the controller model while the trainee plays with controllers, so it feels the same as
    /// hand tracking. The hand wraps around the grip and its fingers follow the controller: trigger curls the index
    /// finger, grip curls the other three, touching a face button / thumbstick lowers the thumb.
    /// Sits on the rig's "Left Controller" / "Right Controller" object, which the template switches off while hands
    /// are tracked, so tracked hands and controller hands never show at the same time.
    /// Offsets are in the controller frame (Unity: +Z where the controller points, +X to the right, +Y up)
    /// and can be tuned in the inspector during Play.
    /// </summary>
    public class ControllerHandPresence : MonoBehaviour
    {
        [SerializeField] bool leftHand;
        [Tooltip("The XR Hands sample LeftHand / RightHand model (bones named L_Wrist, L_IndexProximal, ...).")]
        [SerializeField] GameObject handModel;
        [SerializeField] Material fallbackMaterial;

        [Header("Placement in the grip frame (metres / degrees)")]
        [SerializeField] Vector3 wristOffset = new Vector3(0.015f, -0.02f, -0.07f);
        [SerializeField] Vector3 extraRotation = Vector3.zero;

        [Header("Finger curl (degrees per joint at full press)")]
        [SerializeField] float indexCurl = 70f;
        [SerializeField] float gripCurl = 80f;
        [SerializeField] float thumbCurl = 35f;
        [SerializeField, Range(0, 1)] float restCurl = 0.25f;
        [SerializeField] float smoothing = 18f;

        static readonly string[] Fingers = { "Index", "Middle", "Ring", "Little" };
        static readonly string[] Segments = { "Proximal", "Intermediate", "Distal" };

        Transform _root, _wrist;
        readonly List<(Transform t, Quaternion rest)> _bones = new List<(Transform, Quaternion)>();
        readonly Dictionary<string, Transform[]> _fingers = new Dictionary<string, Transform[]>();
        Transform[] _thumb;
        readonly List<Renderer> _hiddenControllerParts = new List<Renderer>();
        float _index, _grip, _thumbDown;

        [Header("Animated hand (Oculus custom hands: Flex / Pinch, Point and Thumb layers)")]
        [Tooltip("When set, the hand model is driven by this animator (hand poses made for holding things) instead of the procedural curl.")]
        [SerializeField] RuntimeAnimatorController animatorController;
        [SerializeField] Vector3 animatedOffset = Vector3.zero;
        [SerializeField] Vector3 animatedRotation = new Vector3(0, 0, 90);

        Animator _animator;
        int _pointLayer = -1, _thumbLayer = -1;
        float _indexTouch, _thumbTouch;
        static readonly int FlexId = Animator.StringToHash("Flex");
        static readonly int PinchId = Animator.StringToHash("Pinch");

        /// <summary>Animated hand model (e.g. Oculus custom hands) with its animator controller.</summary>
        public void ConfigureAnimated(bool isLeft, GameObject model, RuntimeAnimatorController controller, Material fallback)
        {
            leftHand = isLeft;
            handModel = model;
            animatorController = controller;
            fallbackMaterial = fallback;
            animatedOffset = Vector3.zero;
            animatedRotation = new Vector3(0, 0, isLeft ? 90 : -90); // as the hands sit on the controllers in TedasVR
        }

        public void Configure(bool isLeft, GameObject model, Material fallback)
        {
            leftHand = isLeft;
            handModel = model;
            fallbackMaterial = fallback;
            wristOffset = new Vector3(isLeft ? -0.015f : 0.015f, -0.02f, -0.07f);
        }

        void OnEnable()
        {
            if (!_root) Build();
            HideControllerModel(true);
        }

        void OnDisable() => HideControllerModel(false);

        void Build()
        {
            if (!handModel) return;
            _root = Instantiate(handModel, transform, false).transform;
            // Named so GloveVisual (and anything else looking for hand visuals) treats it like the tracked hands.
            _root.name = leftHand ? "Controller Hand Visual L" : "Controller Hand Visual R";
            foreach (var c in _root.GetComponentsInChildren<Collider>(true)) Destroy(c);
            if (animatorController)
            {
                _animator = _root.GetComponent<Animator>();
                if (!_animator) _animator = _root.gameObject.AddComponent<Animator>();
                _animator.runtimeAnimatorController = animatorController;
                _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                _animator.applyRootMotion = false;
                _pointLayer = _animator.GetLayerIndex("Point Layer");
                _thumbLayer = _animator.GetLayerIndex("Thumb Layer");
            }

            string p = leftHand ? "L_" : "R_";
            _wrist = Find(_root, p + "Wrist");
            foreach (var t in _root.GetComponentsInChildren<Transform>(true)) _bones.Add((t, t.localRotation));
            foreach (var f in Fingers)
                _fingers[f] = new[] { Find(_root, p + f + Segments[0]), Find(_root, p + f + Segments[1]), Find(_root, p + f + Segments[2]) };
            _thumb = new[] { Find(_root, p + "ThumbProximal"), Find(_root, p + "ThumbDistal") };

            var material = TrackedHandMaterial() ?? fallbackMaterial;
            foreach (var r in _root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (material) r.sharedMaterial = material;
                r.updateWhenOffscreen = true; // bones move away from the mesh's import bounds
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        /// <summary>Uses the tracked hands' own material so both look alike (and gloves tint both).</summary>
        Material TrackedHandMaterial()
        {
            foreach (var r in FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (_root && r.transform.IsChildOf(_root)) continue;
                for (var t = r.transform; t; t = t.parent)
                    if (t.name.Contains("Hand") && t.name.Contains("Visual") && !t.name.StartsWith("Controller Hand"))
                        return r.sharedMaterial;
            }
            return null;
        }

        void HideControllerModel(bool hide)
        {
            if (hide)
            {
                _hiddenControllerParts.Clear();
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                {
                    if (_root && r.transform.IsChildOf(_root)) continue;
                    if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue; // keep ray lines and reticles
                    if (!r.enabled) continue;
                    r.enabled = false;
                    _hiddenControllerParts.Add(r);
                }
            }
            else
            {
                foreach (var r in _hiddenControllerParts) if (r) r.enabled = true;
                _hiddenControllerParts.Clear();
            }
        }

        void LateUpdate()
        {
            if (_animator)
            {
                ReadInput();
                _root.localPosition = animatedOffset;
                _root.localRotation = Quaternion.Euler(animatedRotation);
                _animator.SetFloat(FlexId, _grip);
                _animator.SetFloat(PinchId, _index);
                // Index resting on the trigger = finger down; lifted = pointing. Thumb on a button = thumb down.
                if (_pointLayer >= 0) _animator.SetLayerWeight(_pointLayer, 1f - _indexTouch);
                if (_thumbLayer >= 0) _animator.SetLayerWeight(_thumbLayer, 1f - _thumbTouch);
                return;
            }
            if (!_root || !_wrist) return;
            ReadInput();

            // Rest pose, then the wrist around the grip, then the curls.
            foreach (var (t, rest) in _bones) t.localRotation = rest;

            var gripRot = transform.rotation;
            // Arm along the controller: knuckles point where the controller points, thumb on top,
            // back of the hand facing outwards (left hand to the left, right hand to the right).
            Vector3 forward = gripRot * Vector3.forward;                              // wrist -> knuckles
            Vector3 up = gripRot * (leftHand ? Vector3.left : Vector3.right);         // back of the hand
            var wristRot = Quaternion.LookRotation(forward, up) * Quaternion.Euler(extraRotation);
            _wrist.SetPositionAndRotation(transform.TransformPoint(wristOffset), wristRot);

            Vector3 right = wristRot * Vector3.right;   // curl axis (rotating +angle bends fingers to the palm)
            Vector3 along = wristRot * Vector3.forward; // thumb sweep axis
            Curl(_fingers["Index"], right, Mathf.Lerp(restCurl, 1f, _index) * indexCurl);
            float g = Mathf.Lerp(restCurl, 1f, _grip) * gripCurl;
            Curl(_fingers["Middle"], right, g);
            Curl(_fingers["Ring"], right, g);
            Curl(_fingers["Little"], right, g);
            float th = Mathf.Lerp(restCurl, 1f, _thumbDown) * thumbCurl;
            Curl(_thumb, along, leftHand ? -th : th);
        }

        static void Curl(Transform[] joints, Vector3 axis, float degrees)
        {
            if (joints == null) return;
            // Each joint adds its share; children inherit the parent's bend, so the finger rolls into a fist.
            foreach (var j in joints)
                if (j) j.rotation = Quaternion.AngleAxis(degrees, axis) * j.rotation;
        }

        void ReadInput()
        {
            var device = InputDevices.GetDeviceAtXRNode(leftHand ? XRNode.LeftHand : XRNode.RightHand);
            float trigger = 0, grip = 0;
            bool touch = false;
            if (device.isValid)
            {
                device.TryGetFeatureValue(CommonUsages.trigger, out trigger);
                device.TryGetFeatureValue(CommonUsages.grip, out grip);
                device.TryGetFeatureValue(CommonUsages.primaryTouch, out bool a);
                device.TryGetFeatureValue(CommonUsages.secondaryTouch, out bool b);
                device.TryGetFeatureValue(CommonUsages.primary2DAxisTouch, out bool stick);
                touch = a || b || stick;
            }
            float k = 1f - Mathf.Exp(-smoothing * Time.deltaTime);
            _index = Mathf.Lerp(_index, trigger, k);
            _grip = Mathf.Lerp(_grip, grip, k);
            _thumbDown = Mathf.Lerp(_thumbDown, touch ? 1f : 0f, k);
            float indexTouch = 0, thumbTouch = 0;
            if (device.isValid)
            {
                device.TryGetFeatureValue(CommonUsages.indexTouch, out indexTouch);
                device.TryGetFeatureValue(CommonUsages.thumbTouch, out thumbTouch);
            }
            _indexTouch = Mathf.Lerp(_indexTouch, Mathf.Max(indexTouch, trigger > 0.05f ? 1f : 0f), k);
            _thumbTouch = Mathf.Lerp(_thumbTouch, Mathf.Max(thumbTouch, touch ? 1f : 0f), k);
        }

        static Transform Find(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t.name == name) return t;
            return null;
        }
    }
}
