using UnityEngine;

namespace HSE.Training
{
    /// <summary>
    /// Keeps a point on the patient's upper arm (e.g. the BP cuff or tourniquet socket) on the rigged body that is
    /// shown: placed between the shoulder and elbow joints, pointing down the arm (+Z towards the elbow), +Y up.
    /// With the simple figure (no rigged body visible) it stays where the room builder put it.
    /// </summary>
    public class ArmAnchor : MonoBehaviour
    {
        [SerializeField] string upperArm = "RightArm";
        [SerializeField] string foreArm = "RightForeArm";
        [Tooltip("0 = shoulder joint, 1 = elbow joint.")]
        [SerializeField, Range(0, 1)] float along = 0.5f;

        PatientModelSwitcher _switcher;
        GameObject _body;
        Transform _shoulder, _elbow;
        Vector3 _restPos;
        Quaternion _restRot;
        bool _rest;

        public void Configure(string upper, string fore, float t)
        {
            upperArm = upper;
            foreArm = fore;
            along = t;
        }

        void Awake()
        {
            _restPos = transform.localPosition;
            _restRot = transform.localRotation;
            _rest = true;
        }

        void LateUpdate()
        {
            if (!_switcher) _switcher = FindFirstObjectByType<PatientModelSwitcher>();
            var body = Active();
            if (body != _body)
            {
                _body = body;
                _shoulder = body ? Bone(body.transform, upperArm) : null;
                _elbow = body ? Bone(body.transform, foreArm) : null;
                if (!body && _rest) transform.SetLocalPositionAndRotation(_restPos, _restRot);
            }
            if (!_shoulder || !_elbow) return;
            Vector3 a = _shoulder.position, b = _elbow.position;
            Vector3 dir = b - a;
            if (dir.sqrMagnitude < 1e-6f) return;
            transform.SetPositionAndRotation(Vector3.Lerp(a, b, along), Quaternion.LookRotation(dir, Vector3.up));
        }

        GameObject Active()
        {
            if (!_switcher) return null;
            foreach (var b in _switcher.Bodies)
                if (b.root && b.root.activeInHierarchy) return b.root;
            return null;
        }

        static Transform Bone(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                var n = t.name;
                int c = n.LastIndexOf(':');
                if ((c >= 0 ? n.Substring(c + 1) : n) == name) return t;
            }
            return null;
        }
    }
}
