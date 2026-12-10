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
        private struct Tassel { public Transform pivot; public Renderer strip; public float place; public bool crown; }
        private FabricTube[] fabricTubes;
        private readonly System.Collections.Generic.List<Tassel> tassels = new System.Collections.Generic.List<Tassel>();
        private IncidentFx fx;
        private float hitAt = -10f, nextAir;
        private bool tasselsShown = true;

        private void PrepareVisual()
        {
            PrepareTubes();
            fx = IncidentFx.For(this);
            var blower = transform.Find("Blower");
            var cube = blower != null ? blower.GetComponent<MeshFilter>() : null;
            if (fx == null || segments.Length == 0 || tinted.Length == 0 || tinted[0] == null || cube == null) { fx = null; return; }
            var top = segments[segments.Length - 1];
            bool hasFabricHead = fabricTubes[0] != null && head != null && head.parent == top;
            for (int i = 0; i < CrownTassels; i++)
            {
                int place = i - CrownTassels / 2;
                float x = place * .07f;
                float y = segmentLength + headRadius * 1.5f;
                if (hasFabricHead)
                {
                    float widthFraction = x / (headRadius * .98f);
                    y = head.localPosition.y + headRadius * Mathf.Sqrt(Mathf.Max(0f, 1f - widthFraction * widthFraction)) - .015f;
                }
                AddTassel(top, new Vector3(x, y, 0f), new Vector3(.1f, .3f, .03f), place, true, cube.sharedMesh);
            }
            AddHand(leftArm, cube.sharedMesh);
            AddHand(rightArm, cube.sharedMesh);
        }

        // Use the existing collision joints as control points. Only the rendered surface rounds each bend.
        private void PrepareTubes()
        {
            var bodyHead = segments.Length > 0 && head != null && head.parent == segments[segments.Length - 1] ? head : null;
            var tubes = new[]
            {
                MakeTube("Body Fabric", segments, segmentLength, bodyRadius, .79f, false, bodyHead),
                MakeTube("Left Sleeve", leftArm, armSegmentLength, armRadius, .85f, true),
                MakeTube("Right Sleeve", rightArm, armSegmentLength, armRadius, .85f, true)
            };
            fabricTubes = tubes;
            UpdateTubes();
        }

        private FabricTube MakeTube(string name, Transform[] joints, float length, float radius, float taper, bool sleeve, Transform fabricHead = null)
        {
            if (joints.Length == 0) return null;
            foreach (var joint in joints) if (joint == null) return null;
            var first = joints[0].Find("Tube");
            var original = first != null ? first.GetComponent<Renderer>() : null;
            if (original == null || original.sharedMaterial == null) return null;

            var part = new GameObject(name) { layer = original.gameObject.layer };
            part.transform.SetParent(transform, false);
            var renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = original.sharedMaterial;
            renderer.shadowCastingMode = original.shadowCastingMode;
            renderer.receiveShadows = original.receiveShadows;
            if (block != null) renderer.SetPropertyBlock(block);
            float headRise = fabricHead != null ? Mathf.Max(0.05f, fabricHead.localPosition.y - length) : 0f;
            var tube = new FabricTube(joints, length, radius, taper, sleeve, headRise, headRadius);
            part.AddComponent<MeshFilter>().sharedMesh = tube.Mesh;

            foreach (var joint in joints)
            {
                HidePart(joint, "Tube");
                HidePart(joint, "Joint");
            }
            if (sleeve) HidePart(joints[joints.Length - 1], "Hand");
            // Only hide the sphere renderer: its transform still carries the face and the original hit position.
            if (fabricHead != null && fabricHead.TryGetComponent<Renderer>(out var headShell)) headShell.enabled = false;
            return tube;
        }

        private static void HidePart(Transform joint, string name)
        {
            var part = joint.Find(name);
            if (part != null && part.TryGetComponent<Renderer>(out var renderer)) renderer.enabled = false;
        }

        private void UpdateTubes()
        {
            if (fabricTubes == null) return;
            var local = transform.worldToLocalMatrix;
            foreach (var tube in fabricTubes) tube?.Pose(local, Time.time * 9f + seeds.x);
        }

        private void OnDestroy()
        {
            if (fabricTubes == null) return;
            foreach (var tube in fabricTubes)
                if (tube != null) Destroy(tube.Mesh);
        }

        private sealed class FabricTube
        {
            private const int Sides = 12, BendSteps = 6, HeadBlendSteps = 3, DomeSteps = 6;
            private const float BendShare = .43f;
            private readonly Transform[] joints;
            private readonly float length, radius, taper, headRise, headHeight;
            private readonly bool sleeve;
            private readonly Vector3[] points, vertices, normals;
            private readonly int endRing;
            private readonly Vector2[] circle = new Vector2[Sides];
            private Vector3 tangent, radial;
            private int ring;

            public Mesh Mesh { get; }

            public FabricTube(Transform[] joints, float length, float radius, float taper, bool sleeve, float headRise, float headHeight)
            {
                this.joints = joints;
                this.length = length;
                this.radius = radius;
                this.taper = taper;
                this.sleeve = sleeve;
                this.headRise = headRise;
                this.headHeight = headHeight;
                points = new Vector3[joints.Length + 1];
                endRing = 1 + (joints.Length - 1) * (BendSteps + 1);
                if (headRise > 0f) endRing += HeadBlendSteps + DomeSteps - 1;
                int cap = (endRing + 1) * Sides;
                vertices = new Vector3[cap + 2];
                normals = new Vector3[vertices.Length];
                var triangles = new int[(endRing + 1) * Sides * 6];
                int k = 0;
                for (int s = 0; s < Sides; s++)
                {
                    float angle = 2f * Mathf.PI * s / Sides;
                    circle[s] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    int next = (s + 1) % Sides;
                    for (int row = 0; row < endRing; row++)
                    {
                        int a = row * Sides + s, b = row * Sides + next;
                        triangles[k++] = a; triangles[k++] = b; triangles[k++] = a + Sides;
                        triangles[k++] = b; triangles[k++] = b + Sides; triangles[k++] = a + Sides;
                    }
                    triangles[k++] = cap; triangles[k++] = next; triangles[k++] = s;
                    triangles[k++] = cap + 1; triangles[k++] = endRing * Sides + s; triangles[k++] = endRing * Sides + next;
                }

                Mesh = new Mesh { name = "Sky Dancer Fabric" };
                Mesh.MarkDynamic();
                Mesh.vertices = vertices;
                Mesh.triangles = triangles;
            }

            public void Pose(Matrix4x4 local, float phase)
            {
                int count = joints.Length;
                for (int i = 0; i < count; i++) points[i] = local.MultiplyPoint3x4(joints[i].position);
                points[count] = local.MultiplyPoint3x4(joints[count - 1].TransformPoint(Vector3.up * length));
                ring = 0;
                tangent = (points[1] - points[0]).normalized;
                radial = Vector3.ProjectOnPlane(local.MultiplyVector(joints[0].forward), tangent).normalized;
                // Hide the open seam inside the blower or the body, even with the sleeve lifted.
                var start = sleeve
                    ? Vector3.Lerp(points[0], local.MultiplyPoint3x4(joints[0].parent.position), .55f)
                    : points[0] - tangent * .13f;
                WriteRing(start, tangent, 0f, phase);
                for (int i = 1; i < count; i++)
                {
                    var joint = points[i];
                    var before = Vector3.Lerp(joint, points[i - 1], BendShare);
                    var after = Vector3.Lerp(joint, points[i + 1], BendShare);
                    for (int step = 0; step <= BendSteps; step++)
                    {
                        float t = step / (float)BendSteps;
                        var a = Vector3.Lerp(before, joint, t);
                        var b = Vector3.Lerp(joint, after, t);
                        float along = i + (2f * t - 1f) * BendShare;
                        WriteRing(Vector3.Lerp(a, b, t), (b - a).normalized, along, phase);
                    }
                }
                var end = points[count];
                var axis = (end - points[count - 1]).normalized;
                float neck = TubeWidth(count, phase);
                WriteSection(end, axis, neck);
                var tip = headRise > 0f ? WriteHead(end, axis, neck) : end;
                int cap = vertices.Length - 2;
                vertices[cap] = start;
                vertices[cap + 1] = tip;
                normals[cap] = (points[0] - points[1]).normalized;
                normals[cap + 1] = tangent;
                Mesh.vertices = vertices;
                Mesh.normals = normals;
                Mesh.RecalculateBounds();
            }

            private Vector3 WriteHead(Vector3 neck, Vector3 axis, float neckWidth)
            {
                // Continue the last body ring into the head, then close with a rounded fabric crown.
                float headWidth = headHeight * .98f;
                for (int i = 1; i <= HeadBlendSteps; i++)
                {
                    float t = i / (float)HeadBlendSteps;
                    float slope = (headWidth - neckWidth) * (6f * t * (1f - t)) / headRise;
                    WriteSection(neck + axis * (headRise * t), axis, Mathf.SmoothStep(neckWidth, headWidth, t), -Mathf.Atan(slope));
                }
                var equator = neck + axis * headRise;
                for (int i = 1; i < DomeSteps; i++)
                {
                    float angle = .5f * Mathf.PI * i / DomeSteps;
                    float rise = Mathf.Sin(angle), span = Mathf.Cos(angle);
                    float tilt = Mathf.Atan2(rise * headWidth, span * headHeight);
                    WriteSection(equator + axis * (rise * headHeight), axis, span * headWidth, tilt);
                }
                return equator + axis * headHeight;
            }

            private float TubeWidth(float along, float phase) =>
                radius * Mathf.Lerp(1f, taper, along / joints.Length) * (1f + .085f * Mathf.Sin(phase - along * 1.25f));

            private void WriteRing(Vector3 center, Vector3 direction, float along, float phase) =>
                WriteSection(center, direction, TubeWidth(along, phase));

            private void WriteSection(Vector3 center, Vector3 direction, float width, float tilt = 0f)
            {
                radial = Quaternion.FromToRotation(tangent, direction) * radial;
                tangent = direction;
                Vector3 across = Vector3.Cross(tangent, radial);
                float outward = Mathf.Cos(tilt);
                Vector3 vertical = tangent * Mathf.Sin(tilt);
                for (int s = 0; s < Sides; s++)
                {
                    var normal = radial * circle[s].x + across * circle[s].y;
                    int index = ring * Sides + s;
                    normals[index] = normal * outward + vertical;
                    vertices[index] = center + normal * width;
                }
                ring++;
            }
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
