using HSE.Clinical;
using HSE.Clinical.Vitals;
using UnityEngine;

namespace HSE.Training.Audio
{
    /// <summary>
    /// The bedside monitor's beep on every heartbeat, like on a ward: follows the patient's live heart rate
    /// (irregular spacing for atrial fibrillation) and drops slightly in pitch when SpO2 falls.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class MonitorBeeper : MonoBehaviour
    {
        [SerializeField, Range(0, 1)] float volume = 0.35f;

        AudioSource _src;
        float _next;

        void Awake()
        {
            _src = GetComponent<AudioSource>();
            _src.playOnAwake = false;
            _src.spatialBlend = 0.9f;
            _src.minDistance = 1.5f;
            _src.maxDistance = 9f;
            _src.rolloffMode = AudioRolloffMode.Linear;
            _src.clip = ProceduralSfx.Get("beep");
        }

        void Update()
        {
            if (Time.time < _next) return;
            float hr = Mathf.Clamp(VitalsFeed.Current.HeartRate, 30f, 180f);
            if (hr <= 1f) hr = 75f; // before the first sample
            float interval = 60f / hr;
            var p = ActivePatient.Current;
            if (p && p.irregularRhythm) interval *= Random.Range(0.75f, 1.3f);
            _next = Time.time + interval;

            float spo2 = VitalsFeed.Current.SpO2 > 1f ? VitalsFeed.Current.SpO2 : 98f;
            _src.pitch = Mathf.Lerp(0.8f, 1f, Mathf.InverseLerp(85f, 99f, spo2));
            _src.PlayOneShot(_src.clip, volume);
        }
    }
}
