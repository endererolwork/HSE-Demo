using System.Collections.Generic;
using System.Linq;
using HSE.Scenario;
using UnityEngine;

namespace HSE.Training
{
    /// <summary>
    /// Looks of the trainee's hands (tracked hands and the hands shown on the controllers):
    /// realistic skin by default, nitrile gloves once the "put on gloves" step is done, skin again when the
    /// scenario restarts. Hand visuals that appear later (switching between hands and controllers) are picked up
    /// on the fly.
    /// The template's stylised hand shader is driven every frame by XRI affordance components; with a Lit skin
    /// material those would log missing-property errors, so they are switched off on the hand visuals.
    /// </summary>
    public class GloveVisual : MonoBehaviour
    {
        [SerializeField] ScenarioRunner runner;
        [SerializeField] string gloveStepId = "gloves";
        [SerializeField] Material gloveMaterial;
        [Tooltip("Realistic skin for bare hands. Empty = keep the template's hand look.")]
        [SerializeField] Material skinMaterial;

        bool _gloved;
        readonly HashSet<Transform> _affordancesOff = new HashSet<Transform>();

        public void Bind(ScenarioRunner scenario, Material glove, Material skin)
        {
            runner = scenario;
            gloveMaterial = glove;
            skinMaterial = skin;
        }

        void OnEnable()
        {
            if (!runner) return;
            runner.ScenarioStarted += OnStarted;
            runner.StepCompleted += OnStep;
        }

        void OnDisable()
        {
            if (!runner) return;
            runner.ScenarioStarted -= OnStarted;
            runner.StepCompleted -= OnStep;
        }

        void Start() => Apply();

        void OnStarted(ScenarioRunner _) => SetGloves(false);

        void OnStep(ScenarioStep step)
        {
            // Sub-steps don't raise runner events, so also accept the composite that contains the glove step.
            bool isGlove = step.Id == gloveStepId || (step is CompositeStep c && c.Children.Any(x => x && x.Id == gloveStepId));
            if (isGlove) SetGloves(true);
        }

        void LateUpdate()
        {
            // Hand visuals can be created/enabled later (switching between controllers and hands).
            if (Time.frameCount % 30 == 0) Apply();
        }

        public void SetGloves(bool on)
        {
            _gloved = on;
            Apply();
        }

        void Apply()
        {
            var target = _gloved ? gloveMaterial : skinMaterial;
            if (!target) return;
            foreach (var r in HandRenderers())
            {
                DisableAffordances(r.transform);
                var mats = r.sharedMaterials;
                if (mats.Length > 0 && mats.All(m => m == target)) continue;
                r.sharedMaterials = Enumerable.Repeat(target, Mathf.Max(1, mats.Length)).ToArray();
            }
        }

        /// <summary>Turns off the XRI affordance providers/receivers that recolour the stylised hand shader.</summary>
        void DisableAffordances(Transform renderer)
        {
            var root = VisualRoot(renderer);
            if (!root || !_affordancesOff.Add(root)) return;
            foreach (var b in root.GetComponentsInChildren<MonoBehaviour>(true))
                if (b && b.GetType().Name.Contains("Affordance")) b.enabled = false;
        }

        static IEnumerable<Renderer> HandRenderers() =>
            FindObjectsByType<SkinnedMeshRenderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(r => VisualRoot(r.transform));

        static Transform VisualRoot(Transform t)
        {
            for (; t; t = t.parent)
                if (t.name.Contains("Hand") && t.name.Contains("Visual")) return t;
            return null;
        }
    }
}
