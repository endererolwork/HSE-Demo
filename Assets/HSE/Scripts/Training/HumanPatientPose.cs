using System.Collections.Generic;
using UnityEngine;

namespace HSE.Training
{
    /// <summary>
    /// Lays a rigged human (e.g. a Mixamo character downloaded in T-pose) on the bed: on the back, upper body raised
    /// with the bed's head section, arms resting along the body with the right forearm out on the bed for the
    /// wristband, cuff and venipuncture, legs under the blanket. Adds slow breathing and turns the head towards the
    /// nurse. Everything is in the bed's frame (+Z towards the headboard, +Y up) and can be tuned in the inspector
    /// during Play. Bones are found by name suffix (mixamorig:Hips, mixamorig1:Hips, Hips ...).
    /// </summary>
    public class HumanPatientPose : MonoBehaviour
    {
        [Tooltip("The bed frame (the Patient root). +Z headboard, +Y up.")]
        [SerializeField] Transform bed;
        [SerializeField] Transform rightElbowTarget, rightWristTarget, leftElbowTarget, leftWristTarget;

        [Header("Placement (bed space, metres / degrees)")]
        [SerializeField] Vector3 hipsPosition = new Vector3(0, 0.69f, 0.12f);
        [SerializeField, Range(0, 60)] float torsoLift = 26f;
        [SerializeField, Range(-15, 15)] float legTilt = -3.5f;
        [SerializeField, Range(0, 20)] float legSpread = 4f;
        [SerializeField, Range(-30, 30)] float headPitch = 14f;

        [Header("Life")]
        [SerializeField] float breathsPerMinute = 15f;
        [SerializeField] float breathDegrees = 1.6f;
        [SerializeField] float lookDistance = 1.8f;
        [SerializeField] float maxHeadYaw = 30f;
        [Tooltip("Tick if the head turns away from the nurse instead of towards them.")]
        [SerializeField] bool invertHeadTurn;

        Transform _hips, _spine, _spine1, _spine2, _neck, _head;
        Transform _rArm, _rFore, _rHand, _lArm, _lFore, _lHand, _rLeg, _lLeg;
        readonly List<(Transform t, Quaternion rot)> _rest = new List<(Transform, Quaternion)>();
        Vector3 _restRootPos;
        Quaternion _restRootRot;
        float _yaw;
        Transform _cam;

        public void Bind(Transform bedFrame, Transform rElbow, Transform rWrist, Transform lElbow, Transform lWrist)
        {
            bed = bedFrame;
            rightElbowTarget = rElbow; rightWristTarget = rWrist; leftElbowTarget = lElbow; leftWristTarget = lWrist;
        }

        void Awake()
        {
            var all = GetComponentsInChildren<Transform>(true);
            Transform B(string n)
            {
                foreach (var t in all)
                {
                    var name = t.name;
                    int c = name.LastIndexOf(':');
                    if ((c >= 0 ? name.Substring(c + 1) : name) == n) return t;
                }
                return null;
            }
            _hips = B("Hips"); _spine = B("Spine"); _spine1 = B("Spine1"); _spine2 = B("Spine2"); _neck = B("Neck"); _head = B("Head");
            _rArm = B("RightArm"); _rFore = B("RightForeArm"); _rHand = B("RightHand");
            _lArm = B("LeftArm"); _lFore = B("LeftForeArm"); _lHand = B("LeftHand");
            _rLeg = B("RightUpLeg"); _lLeg = B("LeftUpLeg");
            foreach (var t in all) _rest.Add((t, t.localRotation));
            _restRootPos = transform.localPosition;
            _restRootRot = transform.localRotation;
            if (!_hips) Debug.LogWarning("[HSE] Patient model has no Hips bone; it stays in its own pose.", this);
        }

        void LateUpdate()
        {
            if (!_hips || !bed) return;
            foreach (var (t, rot) in _rest) t.localRotation = rot;

            // On the back: the model's up goes towards the headboard, its face to the ceiling.
            transform.localRotation = Quaternion.LookRotation(Vector3.up, Vector3.forward) * _restRootRot;
            transform.localPosition = _restRootPos;
            transform.position += bed.TransformPoint(hipsPosition) - _hips.position;

            Vector3 right = bed.right;
            // Raise the upper body with the head section, spread over the spine.
            Bend(_spine, right, -torsoLift * 0.25f);
            Bend(_spine1, right, -torsoLift * 0.4f);
            Bend(_spine2, right, -torsoLift * 0.35f);

            // Breathing: a slow chest rise.
            float breath = Mathf.Sin(Time.time * Mathf.PI * 2f * breathsPerMinute / 60f) * 0.5f + 0.5f;
            Bend(_spine2, right, -breath * breathDegrees);

            // Head: a little chin-down on the pillow, turning towards the nurse when close.
            Bend(_neck, right, headPitch);
            if (_head)
            {
                if (!_cam && Camera.main) _cam = Camera.main.transform;
                float wanted = 0;
                if (_cam && (_cam.position - _head.position).sqrMagnitude < lookDistance * lookDistance)
                {
                    Vector3 local = bed.InverseTransformPoint(_cam.position) - bed.InverseTransformPoint(_head.position);
                    wanted = Mathf.Clamp(Mathf.Atan2(local.x, local.y) * Mathf.Rad2Deg, -maxHeadYaw, maxHeadYaw);
                }
                _yaw = Mathf.Lerp(_yaw, wanted, Time.deltaTime * 2.5f);
                Vector3 axis = _neck ? (_head.position - _neck.position).normalized : bed.forward;
                _head.rotation = Quaternion.AngleAxis(invertHeadTurn ? _yaw : -_yaw, axis) * _head.rotation;
            }

            // Legs: slightly apart and sunk into the mattress so the blanket covers them.
            Bend(_rLeg, right, -legTilt);
            Bend(_lLeg, right, -legTilt);
            Bend(_rLeg, bed.up, legSpread);
            Bend(_lLeg, bed.up, -legSpread);

            // Arms: shoulder -> elbow -> wrist onto the targets the room builder laid out on the bed.
            Aim(_rArm, _rFore, rightElbowTarget);
            Aim(_rFore, _rHand, rightWristTarget);
            Aim(_lArm, _lFore, leftElbowTarget);
            Aim(_lFore, _lHand, leftWristTarget);
        }

        static void Bend(Transform bone, Vector3 axis, float degrees)
        {
            if (bone) bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
        }

        static void Aim(Transform bone, Transform child, Transform target)
        {
            if (!bone || !child || !target) return;
            Vector3 from = child.position - bone.position, to = target.position - bone.position;
            if (from.sqrMagnitude < 1e-8f || to.sqrMagnitude < 1e-8f) return;
            bone.rotation = Quaternion.FromToRotation(from, to) * bone.rotation;
        }
    }
}
