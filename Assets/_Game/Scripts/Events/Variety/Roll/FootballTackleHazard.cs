using UnityEngine;

namespace DeliveryRider
{
    // 28 Football club: a huddle mistakes the rider's food for the ball. On the snap the players break one after
    // another and chase, turning hard toward the rider, and tackle low and heavy. Every player is a separate hazard,
    // so a dogpile chains. Punch a player to flatten him; dodge the rest. Only strikes while food is carried.
    public sealed class FootballTackleHazard : RollActorHazard
    {
        [Header("Football club (test values)")]
        [SerializeField, Min(0.1f)] private float speed = 8.5f;
        [SerializeField, Min(0f)] private float turnDegrees = 140f;
        [SerializeField, Min(0f)] private float stagger = 0.25f;
        [SerializeField, Min(0.1f)] private float chaseSeconds = 4.5f;
        [SerializeField, Min(0.05f)] private float radius = 0.42f;
        [SerializeField, Min(0.1f)] private float height = 1.85f;
        [SerializeField, Min(0f)] private float tacklePush = 4.5f;
        [SerializeField, Min(0f)] private float tackleUp = 3f;
        [SerializeField, Min(0.1f)] private float recoverySeconds = 1.4f;
        [SerializeField, Min(0f)] private float punchFlight = 8f;
        [SerializeField, Min(0f)] private float punchLift = 6f;
        private Vector3[] headings = System.Array.Empty<Vector3>(), flights = System.Array.Empty<Vector3>();
        private bool[] down = System.Array.Empty<bool>(), knocked = System.Array.Empty<bool>();

        protected override void Prepare()
        {
            int n = actors.Length;
            headings = new Vector3[n];
            flights = new Vector3[n];
            down = new bool[n];
            knocked = new bool[n];
        }

        protected override void Idle(float dt)
        {
            for (int i = 0; i < actors.Length; i++)
                actors[i].localScale = new Vector3(1f, 1f + Mathf.Sin(Time.time * 2f + i) * 0.02f, 1f);
        }

        // Crouch for the snap.
        protected override void WarnStep(float dt)
        {
            foreach (var actor in actors) actor.localScale = new Vector3(1.05f, 0.85f, 1.05f);
        }

        protected override void Begin()
        {
            Sound("crowd_cheer", transform.position);
            for (int i = 0; i < actors.Length; i++)
            {
                actors[i].localScale = Vector3.one;
                headings[i] = Toward(actors[i].position, rider.transform.position, Flat(actors[i].forward).normalized);
                down[i] = knocked[i] = false;
            }
        }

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
                    actor.SetPositionAndRotation(actor.position + flights[i] * dt, actor.rotation * Quaternion.Euler(500f * dt, 0f, 0f));
                    if (actor.position.y < OnGround(actor.position).y - 2f || elapsed > chaseSeconds + 3f) Show(i, false);
                    else busy = true;
                    continue;
                }
                if (down[i] || elapsed < i * stagger || elapsed > chaseSeconds + i * stagger) continue;
                busy = true;
                var want = Toward(actor.position, rider.transform.position, headings[i]);
                headings[i] = Vector3.RotateTowards(headings[i], want, turnDegrees * Mathf.Deg2Rad * dt, 0f);
                var from = actor.position;
                var feet = OnGround(from + headings[i] * (speed * dt), 0.05f);
                actor.SetPositionAndRotation(feet, Quaternion.LookRotation(headings[i]) * Quaternion.Euler(15f, 0f, 0f));
                if (Touches(from, feet, radius, height))
                {
                    down[i] = true;
                    actor.rotation = Quaternion.LookRotation(headings[i]) * Quaternion.Euler(70f, 0f, 0f);
                    if (Crash(actor, headings[i] * tacklePush + Vector3.up * tackleUp, recoverySeconds)) AudioManager.Instance?.PlaySFX("muscleman_hit");
                }
            }
            return busy || elapsed < actors.Length * stagger;
        }

        public override bool ReceiveActorPunch(int index, Vector3 punch)
        {
            if (phase == Phase.Spent || index < 0 || index >= actors.Length || knocked[index] || !actors[index].gameObject.activeSelf) return false;
            // Punching the huddle starts the play: the others break at once.
            if (phase != Phase.Active) { SetLamp(false); Enter(Phase.Active); Begin(); }
            knocked[index] = true;
            flights[index] = Flat(punch).normalized * punchFlight + Vector3.up * punchLift;
            AudioManager.Instance?.PlaySFX("cat_punch");
            return true;
        }

        protected override void OnReset()
        {
            for (int i = 0; i < actors.Length; i++)
            {
                actors[i].localScale = Vector3.one;
                if (i < down.Length) down[i] = knocked[i] = false;
            }
        }
    }
}
