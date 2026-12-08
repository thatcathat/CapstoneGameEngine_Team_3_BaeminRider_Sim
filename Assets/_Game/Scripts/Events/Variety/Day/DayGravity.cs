using UnityEngine;

namespace DeliveryRider
{
    // events-trial pack Day (#94 저중력 날): weaker gravity for the whole town, so jumps go twice as high and every
    // launch, thrown car and bowled walker hangs in the air longer. Physics.gravity is global and outlives Play Mode,
    // so the value it had is put back when this part is disabled (day change, effect swap, leaving Play Mode).
    public sealed class DayGravity : MonoBehaviour, IDayEffectPart
    {
        [Tooltip("Share of normal gravity. 0.5 = jump height and air time x2.")]
        [SerializeField, Range(0.1f, 1f)] private float scale = 0.5f;
        private Vector3 previous;
        private bool applied;

        public void Begin(DayContext context)
        {
            if (applied) return;
            previous = Physics.gravity;
            Physics.gravity = previous * scale;
            applied = true;
        }

        private void OnDisable()
        {
            if (!applied) return;
            Physics.gravity = previous;
            applied = false;
        }
    }
}
