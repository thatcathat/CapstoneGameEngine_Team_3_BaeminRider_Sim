using UnityEngine;

namespace DeliveryRider
{
    // 불도저's giant body (spec section 4, user "엄청 커지면서 다 밀어 버리는"): the drawn model grows from the feet to the
    // body size (2.5× → 3.5× with 거대화) and the camera pulls back a little; the physics capsule keeps its size, so the
    // rider never sinks into the floor or snags on doorways. The bulldozer's reach grows with BodyScale
    // (RiderMotor.Shield.cs). The run ends, and the body is back at once, when the rider is grabbed, thrown, hops out of
    // a closed zone, the day ends or the rider is switched off; a run that ends on its own shrinks back over a moment.
    public sealed partial class RiderMotor
    {
        private Transform giantModel;
        private Vector3 giantRestScale;
        private bool giantSearched;

        // The drawn body's size (1 normal); the bulldozer's reach and the camera follow it.
        public float BodyScale { get; private set; } = 1f;
        public Transform GiantModel { get { FindGiantModel(); return giantModel; } }
        // The camera's distance multiplier and how much higher it looks (ThirdPersonCamera).
        public float CameraDistanceScale => session != null ? 1f + (BodyScale - 1f) * Tuning.GiantCameraPullBack : 1f;
        public float CameraLift => BodyScale - 1f;

        private void FindGiantModel()
        {
            if (giantSearched) return;
            giantSearched = true;
            var visual = GetComponentInChildren<RiderModelVisual>(true);
            giantModel = visual != null ? visual.ModelRoot : null;
            if (giantModel != null) giantRestScale = giantModel.localScale;
        }

        private void BeginGiant() => FindGiantModel();

        // Every frame: grow toward the bulldozer's size, or back. Anything that takes the rider out of a free run on the
        // feet ends the bulldozer here at the latest (the accident entries end it at once, see SetReactionState).
        private void UpdateGiant()
        {
            if (IsBulldozing && (session == null || session.IsSettled || IsCarried || zoneHopping || ReactionState != RiderReactionState.Normal))
                EndBulldozer(true);
            float target = IsBulldozing && session != null ? session.Growth.BulldozerBodyScale : 1f;
            if (Mathf.Approximately(BodyScale, target)) return;
            float rate = session != null ? Mathf.Max(0.01f, Mathf.Abs(session.Growth.BulldozerBodyScale - 1f)) / Tuning.GiantGrowSeconds : 100f;
            SetBodyScale(Mathf.MoveTowards(BodyScale, target, rate * Time.deltaTime));
        }

        // The bulldozer stops now; with at once the body is back this frame (grab, throw, day end).
        private void EndBulldozer(bool atOnce)
        {
            skillUntil[BulldozerSlot] = Mathf.Min(skillUntil[BulldozerSlot], Time.time);
            if (atOnce) SetBodyScale(1f);
        }

        private void SetBodyScale(float scale)
        {
            BodyScale = scale;
            FindGiantModel();
            if (giantModel != null) giantModel.localScale = giantRestScale * scale;
        }
    }
}
