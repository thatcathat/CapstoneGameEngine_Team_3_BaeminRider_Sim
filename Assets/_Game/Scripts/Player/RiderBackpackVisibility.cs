using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Presentation only: the delivery bag on the back is not drawn while the scooter shows (it carries its own box) or
    // the jetpack flies (it takes the same place). Only rendering is switched off: the bag stays active with its
    // collider and bounds, which the pigeon thief aims at, and DeliverySession keeps driving its active state.
    [DisallowMultipleComponent]
    public sealed class RiderBackpackVisibility : MonoBehaviour
    {
        [SerializeField] private Transform backpackAnchor;
        [SerializeField] private RiderVehicleVisual vehicle;
        [SerializeField] private RiderSkillPropVisual props;
        // A body part of the rider: 맷집's blink (RiderMotor.Moves2) switches it with the bag; shown again, the bag
        // follows the blink's current phase.
        [SerializeField] private Renderer blinkReference;

        private readonly List<Renderer> parts = new List<Renderer>(8);
        private bool hidden;

        public bool BagPutAway => (vehicle != null && vehicle.Riding == RiderVehicleVisual.Scooter) || (props != null && props.Jetting);
        public bool BagDrawn
        {
            get
            {
                if (backpackAnchor == null) return false;
                backpackAnchor.GetComponentsInChildren(true, parts);
                foreach (var part in parts) if (part != null && part.enabled && !part.forceRenderingOff && part.gameObject.activeInHierarchy) return true;
                return false;
            }
        }

        private void OnDisable()
        {
            if (hidden) Draw(true);
        }

        private void LateUpdate()
        {
            if (backpackAnchor == null) return;
            bool hide = BagPutAway;
            // While hidden, every frame: the session may add parts to the bag, the blink may switch them back on.
            if (hide) Draw(false);
            else if (hidden) Draw(true);
            hidden = hide;
        }

        private void Draw(bool on)
        {
            bool off = !on || (blinkReference != null && blinkReference.forceRenderingOff);
            backpackAnchor.GetComponentsInChildren(true, parts);
            foreach (var part in parts) if (part != null) part.forceRenderingOff = off;
        }
    }
}
