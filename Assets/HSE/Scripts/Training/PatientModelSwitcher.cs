using System;
using System.Collections.Generic;
using HSE.Clinical;
using UnityEngine;

namespace HSE.Training
{
    /// <summary>
    /// Shows the rigged body that fits the current patient (PatientRecord.bodyModel, or by gender) and dresses it
    /// in that patient's gown colour. The other bodies stay hidden.
    /// </summary>
    public class PatientModelSwitcher : MonoBehaviour
    {
        [Serializable]
        public class Body
        {
            public string key;
            public bool female;
            public GameObject root;
            public Renderer[] gown = new Renderer[0];
        }

        [SerializeField] List<Body> bodies = new List<Body>();

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        MaterialPropertyBlock _block;

        public IReadOnlyList<Body> Bodies => bodies;

        public void Add(string key, bool female, GameObject root, Renderer[] gown) =>
            bodies.Add(new Body { key = key, female = female, root = root, gown = gown ?? new Renderer[0] });

        void OnEnable() => ActivePatient.Changed += Apply;
        void OnDisable() => ActivePatient.Changed -= Apply;
        void Start() => Apply(ActivePatient.Current);

        public void Apply(PatientRecord p)
        {
            if (bodies.Count == 0) return;
            var chosen = Pick(p);
            foreach (var b in bodies)
                if (b.root) b.root.SetActive(b == chosen);
            if (p == null || chosen == null) return;

            _block ??= new MaterialPropertyBlock();
            foreach (var r in chosen.gown)
            {
                if (!r) continue;
                r.GetPropertyBlock(_block);
                _block.SetColor(BaseColor, p.gownColor);
                r.SetPropertyBlock(_block);
            }
        }

        Body Pick(PatientRecord p)
        {
            if (p != null && !string.IsNullOrEmpty(p.bodyModel))
                foreach (var b in bodies)
                    if (string.Equals(b.key, p.bodyModel, StringComparison.OrdinalIgnoreCase)) return b;
            bool female = p != null && p.gender != null && p.gender.StartsWith("F", StringComparison.OrdinalIgnoreCase);
            foreach (var b in bodies)
                if (b.female == female) return b;
            return bodies[0];
        }
    }
}
