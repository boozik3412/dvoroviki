#nullable enable
using System;
using Dvoroviki.R1.Client;
using UnityEngine;
using UnityEngine.UI;

namespace Dvoroviki.R1.Presentation
{
    /// <summary>Owns only the current volatile clue surface; never stores, logs or advances on suspend.</summary>
    public sealed class NearbyPrivateCardGuard : MonoBehaviour
    {
        private NearbyCodeGame? game;
        private Text? clue, cover;
        private Button? reveal, pass;
        private Func<bool>? current;
        private int guest;
        private bool paused, focused = true;
        private bool released;
        public void Bind(NearbyCodeGame round, Text privateText, Text coverText, Button revealButton,
            Button passButton, Func<bool> isCurrent)
        {
            game = round; clue = privateText; cover = coverText; reveal = revealButton; pass = passButton;
            current = isCurrent; guest = round.NextGuest; released = false;
            Conceal(true);
        }
        private bool Current => !released && game != null && current != null && current() &&
            !game.Ready && game.NextGuest == guest && isActiveAndEnabled;
        private bool CanAct => Current && !paused && focused;
        public bool Reveal()
        {
            if (!CanAct || game!.CardVisible) return false;
            clue!.text = game.RevealCard();
            cover!.text = "Твоя часть кода · запомни и закрой карточку перед передачей.";
            reveal!.gameObject.SetActive(false); pass!.gameObject.SetActive(true); pass.interactable = true;
            return true;
        }
        public bool Pass()
        {
            if (!CanAct || !game!.CardVisible) return false;
            clue!.text = string.Empty; // Clear the rendered secret BEFORE changing guest.
            game.HideAndPass();
            pass!.interactable = false; pass.gameObject.SetActive(false);
            return true;
        }
        private void Conceal(bool showCoveredAction)
        {
            if (clue != null) clue.text = string.Empty;
            if (!released && game != null && game.NextGuest == guest) game.ConcealCard();
            if (cover != null) cover.text = "Карточка закрыта. Участник " + (guest + 1) + ": остальные пока не смотрят.";
            if (pass != null) { pass.interactable = false; pass.gameObject.SetActive(false); }
            if (showCoveredAction && reveal != null) reveal.gameObject.SetActive(true);
            RefreshAvailability();
        }
        private void RefreshAvailability()
        {
            if (reveal != null) reveal.interactable = CanAct && !game!.CardVisible;
            if (pass != null) pass.interactable = CanAct && game!.CardVisible;
        }
        private void OnApplicationPause(bool value)
        { paused = value; if (value) Conceal(true); else RefreshAvailability(); }
        private void OnApplicationFocus(bool value)
        { focused = value; if (!value) Conceal(true); else RefreshAvailability(); }
        private void OnEnable()
        {
            if (game != null && current != null && current() && game.NextGuest == guest)
            { released = false; Conceal(true); }
            else RefreshAvailability();
        }
        private void OnDisable() { Conceal(false); released = true; }
        private void OnDestroy()
        {
            if (clue != null) clue.text = string.Empty;
            // OnDisable already released this view. A deferred destroy must not conceal a newer guest/view.
            current = null; game = null;
        }
    }
}
