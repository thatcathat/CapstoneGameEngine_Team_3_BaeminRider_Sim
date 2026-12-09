using UnityEngine;

namespace DeliveryRider
{
    // Zone barriers stop only the rider, so "anything in the way" checks for hazards and walkers must not see them.
    public static class HazardPhysics
    {
        public const string BarrierLayerName = "ZoneBarrier";
        private static readonly int BarrierLayer = LayerMask.NameToLayer(BarrierLayerName);
        private static int everything;
        private static bool resolved;

        // Road meshes can also have vertical edges. Match the map's building groups and zone walls.
        internal static bool IsBuildingOrBarrier(Collider collider)
        {
            if (collider.gameObject.layer == BarrierLayer || collider.GetComponentInParent<ZoneBarrier>() != null) return true;
            if (collider.attachedRigidbody != null) return false;
            for (var node = collider.transform; node != null; node = node.parent)
                if (node.name.StartsWith("Building", System.StringComparison.OrdinalIgnoreCase)
                    || node.name == "NeighborhoodBuildings" || node.name == "MapBoundary") return true;
            return false;
        }

        public static int Everything
        {
            get
            {
                if (resolved) return everything;
                everything = BarrierLayer >= 0 ? ~(1 << BarrierLayer) : ~0;
                resolved = true;
                return everything;
            }
        }
    }
}
