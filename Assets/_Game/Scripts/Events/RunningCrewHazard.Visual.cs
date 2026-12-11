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
            if (fx == null || !IsRunning || session.IsSettled) return;
            float now = Time.time, age = now - startedAt;
            for (int i = 0; i < runners.Length; i++)
            {
                if (!motions[i].Active) continue;
                int column = i % Columns, row = i / Columns;
                float late = Mathf.Abs(column - (Columns - 1) / 2) * .03f + row * .05f;
                looks[i].localScale = lookSizes[i] * IncidentFx.Pop((age - late) / AppearSeconds);
                looks[i].localPosition = lookPlaces[i] + Vector3.up * (Mathf.Abs(Mathf.Sin(now * 9f + i * .37f)) * .07f);
                looks[i].localRotation = Quaternion.Euler(Lean, 0f, 0f) * lookTurns[i];
                var feet = runners[i].position;
                var forward = runners[i].forward;
                for (int foot = 0; foot < 2; foot++)
                    if (footfalls[i].Landed(foot, feet.y, .45f, out var ground)) fx.CrewStep(ground, forward);
            }
            for (int i = IncidentFx.Due(ref nextAir, now, .035f); i > 0; i--)
            {
                int sweat = chance.Next(runners.Length);
                int gust = chance.Next(runners.Length);
                if (motions[sweat].Active) fx.SweatDrop(runners[sweat].position, runners[sweat].forward);
                if (motions[gust].Active) fx.Gust(runners[gust].position, runners[gust].forward, 1.6f, .5f, 4f, .43f);
            }
            if (now - pushedAt < .1f && now >= nextBump) ShowBump(now);
        }

        private void ShowBump(float now)
        {
            nextBump = now + .3f;
            var at = rider.transform.position;
            Transform nearest = null;
            float closest = float.PositiveInfinity;
            for (int i = 0; i < runners.Length; i++)
            {
                if (!motions[i].Active) continue;
                var runner = runners[i];
                float distance = Vector3.ProjectOnPlane(runner.position - at, Vector3.up).sqrMagnitude;
                if (distance >= closest) continue;
                closest = distance;
                nearest = runner;
            }
            if (nearest == null) return;
            var contact = Vector3.Lerp(nearest.position, at, .5f);
            contact.y = nearest.position.y + 1.2f;
            fx.Star(contact, bumped ? 1.5f : 2.4f);
            fx.DustBurst(new Vector3(at.x, nearest.position.y, at.z), 7, .9f);
            bumped = true;
        }
    }
}
