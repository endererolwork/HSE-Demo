using HSE.Clinical;
using UnityEngine;

namespace HSE.Training.Audio
{
    /// <summary>
    /// Sound for what the nurse does, played where it happens: tourniquet snap, swab and gauze wipe, cuff Velcro and
    /// deflation hiss, needle and tube clicks, a plop when a tube is full, label printer, sticker, bag crinkle and zip,
    /// pneumatic tube whoosh. Listens to the clinical events, so nothing else needs to know about audio.
    /// </summary>
    public class ProcedureSounds : MonoBehaviour
    {
        [SerializeField, Range(0, 1)] float volume = 0.9f;

        Transform _arm, _bag, _printer, _station, _cuff, _holder;

        void OnEnable()
        {
            ClinicalEvents.ProcedureEvent += OnProcedure;
            ClinicalEvents.CuffApplied += OnCuff;
            ClinicalEvents.CuffRemoved += OnCuff;
            ClinicalEvents.BloodPressureMeasured += OnMeasured;
        }

        void OnDisable()
        {
            ClinicalEvents.ProcedureEvent -= OnProcedure;
            ClinicalEvents.CuffApplied -= OnCuff;
            ClinicalEvents.CuffRemoved -= OnCuff;
            ClinicalEvents.BloodPressureMeasured -= OnMeasured;
        }

        void Start()
        {
            _arm = Find("PunctureSite");
            _bag = Find("SpecimenBag");
            _printer = Find("LabelPrinter");
            _station = Find("TubeOpening");
            _cuff = Find("CuffSocket");
            _holder = Find("VacutainerHolder");
        }

        void OnCuff() => Play("velcro", _cuff, 1f);
        void OnMeasured(Clinical.Vitals.VitalSample _) => Play("hiss", _cuff, 0.8f);

        void OnProcedure(string id)
        {
            switch (id)
            {
                case "tourniquet_on":
                case "tourniquet_off": Play("snap", _arm, 1f); break;
                case "site_cleaned":
                case "site_covered": Play("wipe", _arm, 0.9f); break;
                case "needle_in":
                case "needle_out": Play("click", _arm, 0.8f); break;
                case "needle_disposed": Play("click", Find("SharpsContainer"), 1f); break;
                case "labels_printed": Play("printer", _printer, 0.7f); break;
                case "slip_pocketed": Play("crinkle", _bag, 0.8f); break;
                case "bag_sealed": Play("zip", _bag, 1f); break;
                case "specimen_dispatched": Play("whoosh", _station, 1f); break;
                default:
                    if (id.StartsWith("tube_engaged:")) Play("click", _holder, 1f);
                    else if (id.StartsWith("tube_filled:")) Play("plop", _holder, 1f);
                    else if (id.StartsWith("label_applied:")) Play("click", Find(id.Substring("label_applied:".Length)), 0.6f);
                    else if (id.StartsWith("tube_bagged:")) Play("crinkle", _bag, 1f);
                    break;
            }
        }

        void Play(string sfx, Transform where, float gain)
        {
            var clip = ProceduralSfx.Get(sfx);
            if (!clip) return;
            Vector3 p = where ? where.position : (Camera.main ? Camera.main.transform.position : transform.position);
            var go = new GameObject("SFX_" + sfx);
            go.transform.position = p;
            var src = go.AddComponent<AudioSource>();
            src.clip = clip;
            src.volume = volume * gain;
            src.spatialBlend = 0.85f; // mostly 3D, never inaudible
            src.minDistance = 1.2f;
            src.maxDistance = 10f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.Play();
            Destroy(go, clip.length + 0.1f);
        }

        static Transform Find(string name)
        {
            var go = GameObject.Find(name);
            if (go) return go.transform;
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                if (t.name == name) return t;
            return null;
        }
    }
}
