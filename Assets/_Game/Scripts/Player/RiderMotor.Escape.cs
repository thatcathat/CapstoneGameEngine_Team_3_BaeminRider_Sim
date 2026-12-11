using UnityEngine;

namespace DeliveryRider
{
    // Esc menu 「긴급 탈출」 (user request 2026-12-11): for a rider stuck in a gap, or a phone or food bag that fell where
    // it cannot be reached. The rider goes to the nearest safe open road (the R key's old recovery, now Esc only, user
    // decision 12/11), a dropped phone comes back to the hand and a dropped food bag lands beside the rider.
    public sealed partial class RiderMotor
    {
        public bool CanEmergencyEscape => session != null && !session.IsSettled && !session.IsOpening && !IsCarried;

        public bool EmergencyEscape()
        {
            if (!CanEmergencyEscape) return false;
            RestoreSafePosition();
            Physics.SyncTransforms();
            var side = Vector3.ProjectOnPlane(transform.right, Vector3.up).normalized;
            if (side.sqrMagnitude < 0.1f) side = Vector3.right;
            if (TryGetComponent<RiderPhoneRecovery>(out var phone)) phone.ReturnToRider();
            var bag = session.DroppedFood;
            if (bag != null && GroundBeside(-side, out var bagSpot, out var normal) && bag.TryGetComponent<MeshFilter>(out var mesh) && mesh.sharedMesh != null)
            {
                var bounds = mesh.sharedMesh.bounds;
                bag.rotation = Quaternion.FromToRotation(Vector3.up, normal);
                bag.position = bagSpot - bag.TransformVector(bounds.center - Vector3.up * bounds.extents.y);
            }
            return true;
        }

        private bool GroundBeside(Vector3 side, out Vector3 point, out Vector3 normal)
        {
            var from = body.position + side * 1.2f + Vector3.up * 2f;
            foreach (var hit in Physics.RaycastAll(from, Vector3.down, 5f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.rigidbody == null) { point = hit.point; normal = hit.normal; return true; }
            point = body.position; normal = Vector3.up;
            return true;
        }
    }
}
