using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // Air running through the tube, tassels, and the wobble after a hit. The joints decide what the dancer touches, so
    // they are bent further only while it is not armed; everything else moves drawn parts.
    public sealed partial class SkyDancerHazard
    {
        private const float WobbleSeconds = 1.6f;
        private const int CrownTassels = 5, HandTassels = 3;
        private struct Swelling { public Transform part; public Vector3 size; public int joint; public bool round; }
        private struct Tassel { public Transform pivot; public Renderer strip; public float place; public bool crown; }
        private readonly System.Collections.Generic.List<Swelling> swellings = new System.Collections.Generic.List<Swelling>();
        private readonly System.Collections.Generic.List<Tassel> tassels = new System.Collections.Generic.List<Tassel>();
        private IncidentFx fx;
        private float hitAt = -10f, nextAir;
        private bool tasselsShown = true;

        private void PrepareVisual()
        {
            fx = IncidentFx.For(this);
            var blower = transform.Find("Blower");
            var cube = blower != null ? blower.GetComponent<MeshFilter>() : null;
            if (fx == null || segments.Length == 0 || tinted.Length == 0 || tinted[0] == null || cube == null) { fx = null; return; }
            for (int i = 0; i < segments.Length; i++)
            {
                AddSwelling(i, "Tube", false);
                AddSwelling(i, "Joint", true);
            }
            var crown = new Vector3(0f, segmentLength + headRadius * 1.5f, 0f);
            for (int i = 0; i < CrownTassels; i++)
            {
                int place = i - CrownTassels / 2;
                AddTassel(segments[segments.Length - 1], crown + Vector3.right * (place * .07f), new Vector3(.1f, .3f, .03f), place, true, cube.sharedMesh);
            }
            AddHand(leftArm, cube.sharedMesh);
            AddHand(rightArm, cube.sharedMesh);
        }

        private void AddSwelling(int joint, string name, bool round)
        {
            var part = segments[joint] != null ? segments[joint].Find(name) : null;
            if (part != null) swellings.Add(new Swelling { part = part, size = part.localScale, joint = joint, round = round });
        }

        private void AddHand(Transform[] arm, Mesh mesh)
        {
            if (arm.Length == 0) return;
            for (int i = 0; i < HandTassels; i++)
            {
                int place = i - HandTassels / 2;
                AddTassel(arm[arm.Length - 1], new Vector3(0f, armSegmentLength + .06f, place * .05f), new Vector3(.03f, .32f, .045f), place, false, mesh);
            }
        }

        private void AddTassel(Transform joint, Vector3 root, Vector3 size, float place, bool crown, Mesh mesh)
        {
            if (joint == null) return;
            var pivot = new GameObject("Tassel").transform;
            pivot.SetParent(joint, false);
            pivot.localPosition = root;
            var strip = new GameObject("Strip") { layer = joint.gameObject.layer };
            strip.transform.SetParent(pivot, false);
            strip.transform.localPosition = Vector3.up * (size.y * .45f);
            strip.transform.localScale = size;
            strip.AddComponent<MeshFilter>().sharedMesh = mesh;
            var picture = strip.AddComponent<MeshRenderer>();
            picture.sharedMaterial = tinted[0].sharedMaterial;
            picture.shadowCastingMode = ShadowCastingMode.Off;
            if (block != null) picture.SetPropertyBlock(block);
            tassels.Add(new Tassel { pivot = pivot, strip = picture, place = place, crown = crown });
        }

        private void LateUpdate()
        {
            if (fx == null || session != null && session.IsSettled) return;
            bool near = simulation.IsNear(session, transform.position);
            if (tasselsShown != near)
            {
                tasselsShown = near;
                foreach (var tassel in tassels) tassel.strip.enabled = near;
            }
            if (!near) return;

            float now = Time.time;
            foreach (var swelling in swellings)
            {
                float width = 1f + .085f * Mathf.Sin(now * 9f - swelling.joint * 1.25f + seeds.x);
                // A tube only widens: its length must keep meeting the next joint.
                swelling.part.localScale = Vector3.Scale(swelling.size, new Vector3(width, swelling.round ? width : 1f, width));
            }
            foreach (var tassel in tassels)
            {
                float place = tassel.place;
                tassel.pivot.localRotation = tassel.crown
                    ? Quaternion.Euler(Mathf.Sin(now * 13f + place) * 20f, 0f, place * -19.5f + Mathf.Sin(now * 17f + place * 1.3f) * 17f)
                    : Quaternion.Euler(place * 23f + Mathf.Sin(now * 19f + place) * 20f, 0f, Mathf.Sin(now * 15f + place * 2f) * 29f);
            }
            for (int i = IncidentFx.Due(ref nextAir, now, .12f); i > 0; i--) fx.BlowerAir(transform.position);
        }

        private void ShowHit()
        {
            if (fx == null) return;
            hitAt = Time.time;
            var at = Vector3.Lerp(riderBody.position, transform.position, .4f);
            at.y = riderBody.position.y + .15f;
            fx.Impact(at, 2.6f, riderBody.position + Vector3.down);
            fx.DustBurst(transform.position, 6, .8f);
        }

        // Called right after the joints were posed.
        private void Wobble()
        {
            float age = Time.time - hitAt;
            if (fx == null || armed || age >= WobbleSeconds) return;
            float share = Mathf.Exp(-2.6f * age) * Mathf.Rad2Deg;
            for (int i = 0; i < segments.Length; i++)
                if (segments[i] != null)
                    segments[i].localRotation *= Quaternion.Euler(Mathf.Sin(age * 17f - i * .7f) * .3f * share, 0f, Mathf.Cos(age * 14f - i * .7f) * .24f * share);
        }
    }
}
