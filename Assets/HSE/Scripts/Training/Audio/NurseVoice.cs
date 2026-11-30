using HSE.Clinical;
using UnityEngine;

namespace HSE.Training.Audio
{
    /// <summary>
    /// The nurse's spoken lines (pre-generated speech in Resources/Voice, see Tools/Voice/make_voice.ps1):
    /// the greeting with the patient's name, the consent question, warnings before the tourniquet and needle,
    /// and the closing line. Played in the trainee's head (2D), one at a time.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class NurseVoice : MonoBehaviour
    {
        [SerializeField, Range(0, 1)] float volume = 1f;
        AudioSource _src;

        void Awake()
        {
            _src = GetComponent<AudioSource>();
            _src.playOnAwake = false;
            _src.spatialBlend = 0f;
        }

        void OnEnable() => ClinicalEvents.ProcedureEvent += OnProcedure;
        void OnDisable() => ClinicalEvents.ProcedureEvent -= OnProcedure;

        void OnProcedure(string id)
        {
            switch (id)
            {
                case "nurse_greeted":
                    var p = ActivePatient.Current;
                    if (p) Say("Greeting_" + p.medicalRecordNumber);
                    break;
                case "consent_asked": Say("Consent"); break;
                case "tourniquet_on": Say("Tourniquet"); break;
                case "site_cleaned": Say("Needle"); break;
                case "needle_out": Say("Done"); break;
            }
        }

        public void Say(string key)
        {
            var clip = Resources.Load<AudioClip>("Voice/" + key);
            if (!clip) return;
            _src.Stop();
            _src.clip = clip;
            _src.volume = volume;
            _src.Play();
        }

        /// <summary>Seconds left of the current line (the patient's reply waits for it).</summary>
        public float Remaining => _src && _src.isPlaying && _src.clip ? _src.clip.length - _src.time : 0f;
    }
}
