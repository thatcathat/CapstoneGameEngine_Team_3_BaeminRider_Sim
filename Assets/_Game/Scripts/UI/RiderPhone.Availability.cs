using UnityEngine;

namespace DeliveryRider
{
    public sealed partial class RiderPhone
    {
        private bool phoneWasMissing;
        public Vector3 PhoneDropOrigin => heldPhone != null ? heldPhone.position : rider.transform.position + Vector3.up * 0.3f;
        public Quaternion PhoneDropRotation => heldPhone != null ? heldPhone.rotation : rider.transform.rotation;

        private bool SuppressMissingPhone()
        {
            bool missing = !session.HasPhone;
            if (missing != phoneWasMissing)
            {
                phoneWasMissing = missing;
                foreach (var note in notePool) note.root.gameObject.SetActive(false);
                noteStack.Clear(); noteFading.Clear(); rewardLeft = 0f;
                lastCompleted = session.CompletedCount; lastOrder = session.ActiveOrder; lastStage = session.Stage;
                dayStarted = session.HasDayStarted; lastPhase = session.DayPhase;
                warnedDayEnd = session.HasDayStarted && session.DayRemainingSeconds <= dayEndWarningSeconds;
                warnedLate = session.HasPickedUp && session.OrderRemainingSeconds <= lateWarningSeconds; notedLate = session.IsOrderLate;
                openAmount = openVelocity = mapAmount = mapVelocity = outAmount = mapShare = 0f;
                glow = 0f; hudOrder = null; hudMeters = hudSeconds = -1;
                ResetMotion();
            }
            if (missing)
            {
                if (heldPhone != null) heldPhone.gameObject.SetActive(false);
                foreach (var part in phoneBody) if (part != null) part.SetActive(false);
            }
            return missing;
        }
    }
}
