#nullable enable
using System;
using UnityEngine;
using UnityEngine.UI;
namespace Dvoroviki.R1.Presentation
{
    /// <summary>Automatics-only live affordance fence. Authority remains in the existing draft/submit checks.</summary>
    public sealed class AutomaticsDraftEditGuard : MonoBehaviour
    {
        private Func<bool>? allowed;
        private Button[] admitted = Array.Empty<Button>();
        private Text? state;
        public void Bind(Func<bool> canEdit, Button[] buttons, Text? status = null)
        { allowed = canEdit; admitted = buttons; state = status; Refresh(); }
        private void LateUpdate() { Refresh(); }
        private void Refresh()
        {
            bool open = allowed != null && allowed();
            foreach (Button button in admitted) if (button != null) button.interactable = open;
            if (state != null) state.text = open ? "Выбирай условие, порог и действие." :
                "Изменения сейчас закрыты. Вернись к роботу, чтобы увидеть актуальное состояние.";
        }
        private void OnDisable()
        {
            foreach (Button button in admitted) if (button != null) button.interactable = false;
            allowed = null; admitted = Array.Empty<Button>(); state = null;
        }
    }
}
