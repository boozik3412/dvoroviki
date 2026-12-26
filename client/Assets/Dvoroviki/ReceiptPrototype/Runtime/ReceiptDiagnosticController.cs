using System;

namespace Dvoroviki.ReceiptPrototype.Client
{
    // The INTERNAL diagnostic has one visible profile. Network callbacks retain their own
    // captured profile and write through ReceiptDelivery, never through this selection.
    public sealed class ReceiptDiagnosticController
    {
        private readonly ReceiptDelivery delivery;
        private string messageA = string.Empty;
        private string messageB = string.Empty;

        public ReceiptDiagnosticController(ReceiptDelivery delivery)
        {
            this.delivery = delivery ?? throw new ArgumentNullException(nameof(delivery));
            SelectedProfile = ReceiptDelivery.ProfileA;
        }

        public Guid SelectedProfile { get; private set; }
        public ReceiptView CurrentView => delivery.View(SelectedProfile);
        public string CurrentMessage => SelectedProfile == ReceiptDelivery.ProfileA ? messageA : messageB;

        public void SetMessage(Guid profileId, string message)
        {
            if (profileId == ReceiptDelivery.ProfileA) messageA = message ?? string.Empty;
            else if (profileId == ReceiptDelivery.ProfileB) messageB = message ?? string.Empty;
            else throw new InvalidOperationException("Only synthetic profiles have diagnostic messages.");
        }

        public void SelectProfile(Guid profileId)
        {
            if (profileId != ReceiptDelivery.ProfileA && profileId != ReceiptDelivery.ProfileB)
                throw new InvalidOperationException("Only the two synthetic profiles can be selected.");
            SelectedProfile = profileId;
        }

        public void QueueOfflinePuzzle(Guid eventId, DateTimeOffset occurredAt)
        {
            delivery.QueuePuzzle(SelectedProfile, "PUZ-001", new[] { "D", "D", "D", "R", "R", "R" },
                eventId, occurredAt);
        }

        public bool TryPrepareTicket(Guid capturedProfile, out string requestJson)
        {
            string phase = delivery.View(capturedProfile).Phase;
            if (phase != "empty" && phase != "acknowledged")
            {
                requestJson = null;
                return false;
            }
            requestJson = "{\"profile_id\":\"" + capturedProfile.ToString("D") +
                "\",\"kind\":\"puzzle_completed\",\"content_id\":\"PUZ-001\"}";
            return true;
        }
    }
}
