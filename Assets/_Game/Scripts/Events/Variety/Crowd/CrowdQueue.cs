using UnityEngine;

namespace DeliveryRider
{
    // 43 restaurant queue: a line so long it runs out of the shop door and across most of the road. Pushing into the
    // line counts as cutting in: the people touched get angry, leave the line to chase and shove the rider (which also
    // opens a gap). Punching someone sends them flying and angers everyone near. Going round the end avoids it all.
    public sealed class CrowdQueue : CrowdHazard
    {
        private enum Mood { Waiting, Chasing, Returning }
        [SerializeField] private CrowdFigure[] people = System.Array.Empty<CrowdFigure>();
        [Tooltip("Same order as people; shown while that person is angry.")]
        [SerializeField] private GameObject[] angryMarks = System.Array.Empty<GameObject>();
        [Tooltip("Awning moved to the shop door.")]
        [SerializeField] private Transform shop;
        [Header("Test values")]
        [SerializeField, Min(0.3f)] private float spacing = 0.8f;
        [Tooltip("Share of the road width the line reaches across.")]
        [SerializeField, Range(0.2f, 1f)] private float reachShare = 0.7f;
        [SerializeField, Min(0.1f)] private float chaseSpeed = 7.5f, returnSpeed = 2.5f;
        [SerializeField, Min(0.1f)] private float chaseSeconds = 3.5f;
        [SerializeField, Min(0f)] private float shoveSpeed = 9f, shoveLift = 5f;
        [SerializeField, Min(0.1f)] private float shoveRecovery = 0.7f;
        [Tooltip("Pushing in angers this many people (the touched one and the nearest others).")]
        [SerializeField, Min(1)] private int angeredByPush = 2;
        [Tooltip("A punch angers everyone within this distance of the punched person.")]
        [SerializeField, Min(0f)] private float angerRadius = 3.5f;
        [SerializeField, Min(0f)] private float calmSeconds = 3f;
        [SerializeField] private string angrySound = "muscleman_notice", shoveSound = "muscleman_hit";
        private Vector3[] slots;
        private Quaternion[] slotFacing;
        private Mood[] moods;
        private float[] chaseUntil;
        private int count;
        private float calmUntil;

        protected override bool Setup()
        {
            if (people.Length == 0) return false;
            CrowdKit.Kerbs(ground, spot, 2f, out var nearKerb, out var farKerb);
            bool nearSide = CrowdKit.FindWall(nearKerb, nearKerb - farKerb, 5f, -0.5f, out var door);
            if (!nearSide && !CrowdKit.FindWall(farKerb, farKerb - nearKerb, 5f, -0.5f, out door)) return false;
            var outward = CrowdKit.Flat(nearSide ? nearKerb - farKerb : farKerb - nearKerb).normalized;
            var edge = CrowdKit.Ground(ground, spot.position + outward * spot.halfWidth);
            var tip = CrowdKit.Ground(ground, edge - outward * (spot.halfWidth * 2f * reachShare));
            var line = new CrowdPolyline(new[] { CrowdKit.Ground(ground, door), edge, tip });
            count = Mathf.Min(people.Length, Mathf.FloorToInt(line.Length / spacing));
            if (count < 4) return false;
            slots = new Vector3[count];
            slotFacing = new Quaternion[count];
            moods = new Mood[people.Length];
            chaseUntil = new float[people.Length];
            for (int i = 0; i < people.Length; i++)
            {
                people[i].Punched += OnPunched;
                SetAngry(i, false);
                if (i >= count) { people[i].Hide(); continue; }
                slots[i] = line.Sample(spacing * (i + 0.5f), out var forward);
                slotFacing[i] = Quaternion.LookRotation(-forward);
                people[i].Show(slots[i], slotFacing[i]);
            }
            if (shop != null) shop.SetPositionAndRotation(CrowdKit.Ground(ground, door), Quaternion.LookRotation(-outward));
            return true;
        }

        private void OnDestroy() { foreach (var person in people) if (person != null) person.Punched -= OnPunched; }

        private void FixedUpdate()
        {
            if (!Live) return;
            float now = Time.time;
            for (int i = 0; i < count; i++)
            {
                var person = people[i];
                if (!person.Standing) continue;
                switch (moods[i])
                {
                    case Mood.Waiting:
                        // Knocked over by a flying neighbour: walk back rather than jump back.
                        if (CrowdKit.FlatDistance(person.Feet, slots[i]) > 0.25f) { moods[i] = Mood.Returning; break; }
                        person.MoveTo(slots[i], slotFacing[i]);
                        person.Pose(Mathf.Abs(Mathf.Sin(now * 1.7f + i * 0.9f)) * 0.03f, Mathf.Sin(now * 1.1f + i) * 3f);
                        if (now >= calmUntil && MayStart && CrowdKit.Touches(riderShape, person.Center, person.ContactRadius + 0.2f)) AngerNearest(i);
                        break;
                    case Mood.Chasing:
                        person.StepToward(RiderPosition, chaseSpeed, ground);
                        person.Pose(Mathf.Abs(Mathf.Sin(now * 16f + i)) * 0.1f, 15f);
                        if (now >= chaseUntil[i]) Calm(i);
                        else if (CrowdKit.Touches(riderShape, person.Center, person.ContactRadius + 0.1f)
                            && HitRider(person.Feet, person.transform.forward, shoveSpeed, shoveLift, shoveRecovery, shoveSound)) Calm(i);
                        break;
                    case Mood.Returning:
                        if (person.StepToward(slots[i], returnSpeed, ground)) moods[i] = Mood.Waiting;
                        person.Pose(Mathf.Abs(Mathf.Sin(now * 8f + i)) * 0.05f, 0f);
                        break;
                }
            }
        }

        // A punched person flies (the figure does that); everyone near gets angry. After landing they come back calm.
        private void OnPunched(CrowdFigure who, Vector3 direction)
        {
            int index = System.Array.IndexOf(people, who);
            if (index < 0 || index >= count) return;
            moods[index] = Mood.Returning;
            SetAngry(index, false);
            for (int i = 0; i < count; i++)
                if (i != index && moods[i] == Mood.Waiting && Vector3.Distance(people[i].Feet, who.Feet) <= angerRadius) Anger(i);
        }

        private void AngerNearest(int touched)
        {
            Anger(touched);
            for (int n = 1; n < angeredByPush; n++)
            {
                int best = -1;
                float bestDistance = float.PositiveInfinity;
                for (int i = 0; i < count; i++)
                {
                    if (moods[i] != Mood.Waiting) continue;
                    float d = Vector3.Distance(people[i].Feet, people[touched].Feet);
                    if (d < bestDistance) { bestDistance = d; best = i; }
                }
                if (best >= 0) Anger(best);
            }
        }

        private void Anger(int i)
        {
            if (moods[i] == Mood.Chasing) return;
            moods[i] = Mood.Chasing;
            chaseUntil[i] = Time.time + chaseSeconds;
            SetAngry(i, true);
            Note("angry: " + people[i].name);
            Sound(angrySound, people[i].Feet);
        }

        private void Calm(int i)
        {
            moods[i] = Mood.Returning;
            SetAngry(i, false);
            calmUntil = Time.time + calmSeconds;
        }

        private void SetAngry(int i, bool angry) { if (i < angryMarks.Length && angryMarks[i] != null) angryMarks[i].SetActive(angry); }
    }
}
