using UnityEngine;

namespace DeliveryRider
{
    // 31 Clone riders: three riders who look exactly like the player pop up ahead and run at them. The leader snatches
    // the food and runs off with it along the road (punch him to get it back, as with the pigeon); the other two shove
    // the rider over (punch them to send them flying). Only strikes while food is carried; the leader is the only one
    // a punch cannot stop before he steals.
    public sealed class CloneRiderHazard : RollActorHazard
    {
        [Header("Clones (test values)")]
        [SerializeField] private FoodThief thief;
        [Tooltip("Escape points along the road, laid out per spot like the pigeon's.")]
        [SerializeField] private Transform[] route = System.Array.Empty<Transform>();
        [SerializeField, Min(1f)] private float spawnAhead = 12f;
        [SerializeField, Min(0f)] private float spread = 2.5f;
        [SerializeField, Min(0.1f)] private float leaderSpeed = 9.5f;
        [SerializeField, Min(0.1f)] private float blockerSpeed = 8f;
        [SerializeField, Min(0.1f)] private float chaseSeconds = 6f;
        [SerializeField, Min(0.05f)] private float radius = 0.4f;
        [SerializeField, Min(0.1f)] private float height = 1.8f;
        [SerializeField, Min(0f)] private float shovePush = 5f;
        [SerializeField, Min(0f)] private float shoveUp = 4f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 0.8f;
        [SerializeField, Min(0.1f)] private float thiefSpeed = 6.5f;
        [SerializeField, Min(1f)] private float thiefSeconds = 30f;
        [SerializeField, Min(0f)] private float punchFlight = 9f;
        [SerializeField, Min(0f)] private float punchLift = 6f;
        private Transform[] openRoute = System.Array.Empty<Transform>();
        private Vector3[] flights = System.Array.Empty<Vector3>();
        private bool[] done = System.Array.Empty<bool>(), knocked = System.Array.Empty<bool>();
        private bool stolen;

        public override void Place(DeliverySession owner, RoadNetwork roads, HazardCandidate at)
        {
            base.Place(owner, roads, at);
            if (route.Length == 0) return;
            int open = Mathf.Max(1, PigeonSnatchHazard.OpenEscapePoints(at, new HazardZoneFilter(owner.ZoneMap, owner.IsZoneOpen), route.Length));
            openRoute = new Transform[open];
            for (int i = 0; i < route.Length; i++)
            {
                route[i].position = OnGround(PigeonSnatchHazard.EscapePoint(at, Mathf.Min(i, open - 1)), 1f);
                if (i < open) openRoute[i] = route[i];
            }
        }

        protected override void Prepare()
        {
            int n = actors.Length;
            flights = new Vector3[n];
            done = new bool[n];
            knocked = new bool[n];
        }

        protected override void Warn()
        {
            var ahead = rider.transform.position + Heading * spawnAhead;
            var side = Vector3.Cross(Vector3.up, Heading);
            for (int i = 0; i < actors.Length; i++)
            {
                float offset = i == 0 ? 0f : (i % 2 == 1 ? -1f : 1f) * spread * ((i + 1) / 2);
                var feet = OnGround(ahead + side * offset, 0.05f);
                actors[i].SetPositionAndRotation(feet, Quaternion.LookRotation(Toward(feet, rider.transform.position, -Heading)));
                done[i] = knocked[i] = false;
            }
            stolen = false;
            ShowActors(true);
            Sound("muscleman_notice", ahead);
        }

        // They pop up out of the ground.
        protected override void WarnStep(float dt)
        {
            float grow = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, warningSeconds));
            foreach (var actor in actors) actor.localScale = new Vector3(1f, Mathf.Lerp(0.2f, 1f, grow), 1f);
        }

        protected override void Begin() { foreach (var actor in actors) actor.localScale = Vector3.one; }

        protected override bool Step(float dt)
        {
            bool busy = false;
            for (int i = 0; i < actors.Length; i++)
            {
                var actor = actors[i];
                if (!actor.gameObject.activeSelf) continue;
                if (knocked[i])
                {
                    flights[i] += Physics.gravity * dt;
                    actor.SetPositionAndRotation(actor.position + flights[i] * dt, actor.rotation * Quaternion.Euler(0f, 0f, 600f * dt));
                    if (elapsed > chaseSeconds + 2f || actor.position.y < OnGround(actor.position).y - 2f) Show(i, false);
                    else busy = true;
                    continue;
                }
                if (i == 0 && stolen) { busy |= thief != null && !thief.Finished; continue; }
                if (done[i] || elapsed > chaseSeconds) continue;
                busy = true;
                var from = actor.position;
                var direction = Toward(from, rider.transform.position, Flat(actor.forward).normalized);
                var feet = OnGround(from + direction * ((i == 0 ? leaderSpeed : blockerSpeed) * dt), 0.05f);
                actor.SetPositionAndRotation(feet + Vector3.up * (Mathf.Abs(Mathf.Sin(elapsed * 9f + i)) * 0.1f), Quaternion.LookRotation(direction));
                if (Touches(from, feet, radius, height)) Contact(i, direction);
            }
            return busy;
        }

        private void Contact(int i, Vector3 direction)
        {
            done[i] = true;
            if (i == 0 && thief != null && openRoute.Length > 0 && session.TryLoseFood(thief.transform))
            {
                stolen = true;
                var body = thief.GetComponent<Rigidbody>();
                body.isKinematic = false;
                thief.Initialize(session, openRoute, thiefSpeed, thiefSeconds);
                AudioManager.Instance?.PlaySFX3D("pigeon_swoop", thief.transform.position);
                return;
            }
            if (Crash(actors[i], direction * shovePush + Vector3.up * shoveUp, recoverySeconds)) AudioManager.Instance?.PlaySFX("muscleman_hit");
        }

        public override bool ReceiveActorPunch(int index, Vector3 punch)
        {
            if (phase != Phase.Active || index <= 0 || index >= actors.Length || knocked[index] || !actors[index].gameObject.activeSelf) return false;
            knocked[index] = true;
            flights[index] = Flat(punch).normalized * punchFlight + Vector3.up * punchLift;
            AudioManager.Instance?.PlaySFX("cat_punch");
            return true;
        }

        protected override void OnReset()
        {
            foreach (var actor in actors) actor.localScale = Vector3.one;
            if (thief == null) return;
            thief.Rest();
            var body = thief.GetComponent<Rigidbody>();
            if (body != null) body.isKinematic = true;
        }
    }
}
