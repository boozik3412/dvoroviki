#nullable enable
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    // Bound to the evening result's only button. Begin deactivates old content synchronously,
    // restoring the ordinary header before rendering the next catalogue or another route.
    public sealed class R1ContentQuietExit : MonoBehaviour
    {
        private Button? header;
        private bool wasVisible;
        public void Bind(Button back)
        {
            header = back; wasVisible = back.gameObject.activeSelf;
            back.gameObject.SetActive(false);
        }
        private void OnDisable()
        {
            if (header != null) header.gameObject.SetActive(wasVisible);
            header = null;
        }
    }
}
