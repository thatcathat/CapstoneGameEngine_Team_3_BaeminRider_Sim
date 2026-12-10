using UnityEngine;

namespace DeliveryRider
{
    // The drawn part of one bird in a flock. Its parent is what the hazard moves and measures, so only this child is posed.
    internal sealed class FlockModel
    {
        private readonly Transform model;
        private readonly Vector3 place, size;
        private readonly Quaternion turn;
        internal float shownAt, flap, nextDust;
        internal bool shown;
        internal int step;

        internal FlockModel(Transform bird)
        {
            var visual = bird != null ? bird.GetComponentInChildren<AnimalModelVisual>(true) : null;
            if (visual == null) return;
            model = visual.transform;
            place = model.localPosition;
            turn = model.localRotation;
            size = model.localScale;
        }

        // Offset in the bird's own space; degrees nose-down, left-right and sideways; scale relative to the model's own.
        internal void Pose(Vector3 offset, float pitch, float yaw, float roll, Vector3 scale)
        {
            if (model == null) return;
            model.localPosition = place + offset;
            model.localRotation = Quaternion.Euler(pitch, yaw, roll) * turn;
            model.localScale = Vector3.Scale(size, scale);
        }
    }
}
