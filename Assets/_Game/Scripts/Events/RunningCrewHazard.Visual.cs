using UnityEngine;

namespace DeliveryRider
{
    // How the crew looks. Reads the runners and moves only their models; the hazard itself decides everything.
    public sealed partial class RunningCrewHazard
    {
        private const float AppearSeconds = .26f, Lean = 7.5f;
        private IncidentFx fx;
        private System.Random chance;
        private Transform[] looks;
        private Vector3[] lookPlaces, lookSizes;
        private Quaternion[] lookTurns;
        private Footfalls[] footfalls;
        private float startedAt, nextAir, nextBump, pushedAt = -9f;
        private bool bumped;

        private void PrepareVisual()
        {
            int count = runners.Length;
            looks = new Transform[count];
            lookPlaces = new Vector3[count];
            lookSizes = new Vector3[count];
            lookTurns = new Quaternion[count];
            footfalls = new Footfalls[count];
            for (int i = 0; i < count; i++)
            {
                var model = runners[i].GetComponentInChildren<CharacterModelVisual>(true);
                if (model == null || model.Root.transform == runners[i]) return;
                looks[i] = model.Root.transform;
                lookPlaces[i] = looks[i].localPosition;
                lookSizes[i] = looks[i].localScale;
                lookTurns[i] = looks[i].localRotation;
                footfalls[i] = new Footfalls(looks[i], "LeftFoot", "RightFoot");
            }
            // Cosmetic picks stay away from the gameplay random numbers.
            chance = new System.Random(4253);
            fx = IncidentFx.For(this);
        }

        // A row of dust in front, then the runners spring up from the middle outward.
        private void ShowStart()
        {
            startedAt = Time.time;
            bumped = false;
            if (fx == null) return;
            Vector3 left = runners[0].position, right = runners[Columns - 1].position;
            for (int i = 0; i < 12; i++) fx.DustBurst(Vector3.Lerp(left, right, (i + .5f) / 12f), 4, .95f);
        }

        private void LateUpdate()
        {
            if (fx == null || !running || session.IsSettled) return;
            float now = Time.time, age = now - startedAt;
            var forward = runners[0].forward;
            for (int i = 0; i < runners.Length; i++)
            {
                int column = i % Columns, row = i / Columns;
                float late = Mathf.Abs(column - (Columns - 1) / 2) * .03f + row * .05f;
                looks[i].localScale = lookSizes[i] * IncidentFx.Pop((age - late) / AppearSeconds);
                looks[i].localPosition = lookPlaces[i] + Vector3.up * (Mathf.Abs(Mathf.Sin(now * 9f + i * .37f)) * .07f);
                looks[i].localRotation = Quaternion.Euler(Lean, 0f, 0f) * lookTurns[i];
                var feet = runners[i].position;
                for (int foot = 0; foot < 2; foot++)
                    if (footfalls[i].Landed(foot, feet.y, .45f, out var ground)) fx.CrewStep(ground, forward);
            }
            for (int i = IncidentFx.Due(ref nextAir, now, .035f); i > 0; i--)
            {
                fx.SweatDrop(runners[chance.Next(runners.Length)].position, forward);
                fx.Gust(runners[chance.Next(runners.Length)].position, forward, 1.6f, .5f, 4f, .43f);
            }
            if (now - pushedAt < .1f && now >= nextBump) ShowBump(now);
        }

        private void ShowBump(float now)
        {
            nextBump = now + .3f;
            var at = rider.transform.position;
            var nearest = runners[0].position;
            foreach (var runner in runners)
                if (Vector3.ProjectOnPlane(runner.position - at, Vector3.up).sqrMagnitude < Vector3.ProjectOnPlane(nearest - at, Vector3.up).sqrMagnitude)
                    nearest = runner.position;
            var contact = Vector3.Lerp(nearest, at, .5f);
            contact.y = nearest.y + 1.2f;
            fx.Star(contact, bumped ? 1.5f : 2.4f);
            fx.DustBurst(new Vector3(at.x, nearest.y, at.z), 7, .9f);
            bumped = true;
        }

        // The crew is switched off in one go when its run is over; each runner leaves a small cloud.
        private void Vanish()
        {
            if (fx != null && running)
                foreach (var runner in runners) fx.SmallPoof(runner.position);
            Finish();
        }
    }
}
