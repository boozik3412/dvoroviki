#nullable enable
using System;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    // Care/Walk view policy only. Existing session and channel code still authorizes effects.
    public sealed class CareWalkActionGate : MonoBehaviour
    {
        private Button? button;
        private Func<bool>? allowed;
        public bool CanInvoke => isActiveAndEnabled && button != null && button.gameObject.activeInHierarchy && allowed != null && allowed();
        public void Bind(Button target, Func<bool> currentAndAllowed)
        { button = target; allowed = currentAndAllowed; Refresh(); }
        public void InvokeIfAllowed(Action action) { if (CanInvoke) action(); }
        public void Refresh() { if (button != null) button.interactable = CanInvoke; }
        private void LateUpdate() => Refresh(); // Shared Run may re-enable its button list; retained policy remains authoritative.
        private void OnDisable() { if (button != null) button.interactable = false; }
        private void OnDestroy() { allowed = null; button = null; }
    }
}
