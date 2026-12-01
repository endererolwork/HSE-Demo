using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace HSE.Environment
{
    /// <summary>
    /// Turns on fixed foveated rendering on Quest (OpenXR "Foveated Rendering" feature, SRP foveation API):
    /// the lens edges render at lower resolution, which buys GPU time for MSAA, shadows and the 2K textures.
    /// Does nothing in the editor or when the headset doesn't support it.
    /// </summary>
    public class QuestFoveation : MonoBehaviour
    {
        [Tooltip("0 = off, 1 = strongest. 0.5-0.7 is hard to notice on Quest 3.")]
        [SerializeField, Range(0, 1)] float level = 0.6f;

        readonly List<XRDisplaySubsystem> _displays = new List<XRDisplaySubsystem>();
        int _tries;

        void Update()
        {
            // The display subsystem starts a few frames after the scene; try for a short while, then stop.
            if (_tries++ > 300) { enabled = false; return; }
            SubsystemManager.GetSubsystems(_displays);
            foreach (var d in _displays)
            {
                if (!d.running) continue;
                d.foveatedRenderingFlags = XRDisplaySubsystem.FoveatedRenderingFlags.None;
                d.foveatedRenderingLevel = level;
                enabled = false;
            }
        }
    }
}
