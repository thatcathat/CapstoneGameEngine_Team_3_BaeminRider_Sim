using UnityEngine;

namespace DeliveryRider
{
    // The bills of the ending: shot out of the gun, bouncing off the grandfather and fluttering down onto a heap, then a
    // light rain of them. A bill's place follows from the time alone, so nothing here remembers the last frame. All of
    // them are one mesh, written anew every frame, in the set's own space.
    public sealed partial class DebtPayoff
    {
        private struct Shot
        {
            public float at, fly, fall, up, side, kick, sway, yaw, flip;
            public Vector3 hit, land, spin;
            public Vector2 tilt;
        }

        private struct Drop { public float x, z, late, seconds, sway, spin; }

        private const int BillParts = 3, Shots = 820, Drops = 130;
        private const float HeapWidth = 2.3f, RainFrom = 12.2f;

        private readonly Shot[] shots = new Shot[Shots];
        private readonly Drop[] drops = new Drop[Drops];
        private Material billPaint;
        private Mesh bills;
        private Vector3[] billPoints, billNormals, allPoints, allNormals;
        private Transform heap;
        private int placed;
        private Vector3 eye, faceWay;
        private float faceFar, faceOpen;

        private static float HeapHeight(float r) => .82f * Mathf.Exp(-(r / .95f) * (r / .95f));

        private void BuildMoney()
        {
            var random = new System.Random(41);
            float R() => (float)random.NextDouble();
            float Q() => R() * 2f - 1f;
            for (int i = 0; i < Shots; i++)
            {
                float k = i / (float)Shots, angle = R() * 2f * Mathf.PI, r = Mathf.Abs(Q() + Q() + Q()) / 3f * 3.1f + R() * .25f;
                shots[i] = new Shot
                {
                    at = Mathf.Lerp(First, Last, k), fly = .26f + R() * .12f, fall = 1.1f + R() * 1.5f,
                    hit = new Vector3(OldSpot.x - .2f + Q() * .16f, 1.22f + Q() * .5f, OldSpot.z + Q() * .42f),
                    land = new Vector3(OldSpot.x + .05f + Mathf.Cos(angle) * r * 1.15f, .015f + R() * .03f + HeapHeight(r) * k, OldSpot.z + Mathf.Sin(angle) * r),
                    up = .25f + R() * 1.5f, side = Q() * .9f, kick = Q() * .8f - .25f, sway = R() * 6.3f,
                    spin = new Vector3(Q() * 9f, Q() * 7f, Q() * 8f), yaw = R() * 2f * Mathf.PI,
                    tilt = new Vector2(Q() * .22f, Q() * .22f), flip = R() < .5f ? 0f : Mathf.PI
                };
            }
            for (int i = 0; i < Drops; i++)
                drops[i] = new Drop { x = Q() * 6.5f + .3f, z = OldSpot.z + Q() * 4.4f + .6f, late = R(), seconds = 4.5f + R() * 2.5f, sway = R() * 6.3f, spin = Q() * 1.5f };

            var one = Bill(.014f);
            billPoints = one.vertices;
            billNormals = one.normals;
            var uv = one.uv;
            var faces = one.triangles;
            const int count = Shots + Drops;
            int corners = billPoints.Length;
            allPoints = new Vector3[count * corners];
            allNormals = new Vector3[allPoints.Length];
            var uvs = new Vector2[allPoints.Length];
            var all = new int[count * faces.Length];
            for (int i = 0; i < count; i++)
            {
                uv.CopyTo(uvs, i * corners);
                for (int k = 0; k < faces.Length; k++) all[i * faces.Length + k] = faces[k] + i * corners;
            }
            bills = Keep(new Mesh { name = "Bills", hideFlags = HideFlags.DontSave });
            bills.MarkDynamic();
            bills.vertices = allPoints;
            bills.normals = allNormals;
            bills.uv = uvs;
            bills.SetTriangles(all, 0, false);
            bills.bounds = new Bounds(Along(0f, 3f, 5.6f), new Vector3(30f, 12f, 30f));
            Solid(set, "Bills", bills, 0f, 0f, 0f, billPaint, true);
            // Fills the heap out, so no hollow shows between the bills.
            heap = Solid(set, "Heap", Turned(36, 16, v => new Vector2(HeapWidth * (1f - v), HeapHeight(HeapWidth * (1f - v)) - HeapHeight(HeapWidth))),
                OldSpot.x + .05f, 0f, OldSpot.z, Paint(0x6fae70), true);
        }

        // Bills right before the camera, and those hiding a face that is being shown (open metres around the line to it),
        // shrink out of the way.
        private void PoseMoney(Vector3 face, float open)
        {
            eye = set.InverseTransformPoint(lens.transform.position);
            faceWay = set.InverseTransformPoint(face) - eye;
            faceFar = faceWay.magnitude;
            faceWay /= faceFar;
            faceOpen = open;
            placed = 0;
            float full = Mathf.Clamp01((time - First - 1.8f) / (Last - First)), wide = .25f + .75f * Mathf.Sqrt(full);
            heap.gameObject.SetActive(full > .01f);
            heap.localScale = new Vector3(wide, Mathf.Max(.01f, full * .93f), wide);
            var muzzle = new Vector3(-.62f, 1.2f, 5.83f);
            for (int i = 0; i < Shots; i++)
            {
                ref readonly var b = ref shots[i];
                float s = time - b.at;
                if (s <= 0f) break; // Shot one after another.
                float f = s / b.fly;
                if (f < 1f)
                {
                    var way = Vector3.Lerp(muzzle, b.hit, f) + Vector3.up * (.1f * Mathf.Sin(f * Mathf.PI));
                    Put(way, Turn(Mathf.PI / 2f + f * b.spin.x * .25f, f * b.spin.y * .12f, f * b.spin.z * .1f), Mathf.Clamp01(f * 6f + .25f), false);
                    continue;
                }
                float k = Mathf.Clamp01((s - b.fly) / b.fall), e = 1f - (1f - k) * (1f - k), loose = Mathf.Clamp01((1f - k) * 3f);
                float flutter = Mathf.Sin(s * 6f + b.sway) * .16f * Mathf.Min(1f, k * 3f) * loose, arc = Mathf.Sin(k * Mathf.PI);
                var place = new Vector3(Mathf.Lerp(b.hit.x, b.land.x, e) + b.kick * arc + flutter,
                    Mathf.Pow(1f - k, 1.15f) * b.hit.y + b.land.y * k + b.up * 4f * k * (1f - k) * (1f - k * .45f),
                    Mathf.Lerp(b.hit.z, b.land.z, e) + b.side * arc + flutter * .6f);
                Put(place, Turn(-Mathf.PI / 2f + b.flip + b.tilt.x + b.spin.x * (1f - k) * .8f * loose, b.tilt.y + b.spin.y * (1f - k) * .6f * loose,
                    b.yaw + b.spin.z * (1f - k) * .3f), 1f, k >= 1f);
            }
            for (int i = 0; i < Drops; i++)
            {
                ref readonly var b = ref drops[i];
                float s = time - RainFrom - b.late * b.seconds;
                if (s < 0f) continue;
                float k = Mathf.Repeat(s / b.seconds, 1f), swing = Mathf.Sin(s * 2.6f + b.sway);
                Put(new Vector3(b.x + swing * .3f, 6.4f * (1f - k) + .02f, b.z + Mathf.Cos(s * 2.1f + b.sway) * .22f),
                    Turn(-Mathf.PI / 2f + swing * .7f, Mathf.Cos(s * 3.1f + b.sway) * .6f, b.sway + s * b.spin), Mathf.Min(1f, k * 9f, (1f - k) * 14f), false);
            }
            // The unused ones keep no area.
            for (int i = placed * billPoints.Length; i < allPoints.Length; i++) allPoints[i] = Vector3.zero;
            bills.vertices = allPoints;
            bills.normals = allNormals;
        }

        private void Put(Vector3 place, Quaternion turn, float size, bool resting)
        {
            place.z = -place.z; // As Along.
            if (!resting)
            {
                var off = place - eye;
                float ahead = Vector3.Dot(off, faceWay);
                size *= Mathf.Clamp01((off.magnitude - .75f) / .6f);
                if (faceOpen > 0f && ahead > 0f && ahead < faceFar) size *= Mathf.Clamp01(((off - faceWay * ahead).magnitude - faceOpen * .6f) / (faceOpen * .4f));
            }
            Vector3 right = turn * Vector3.right, up = turn * Vector3.up, forward = turn * Vector3.forward;
            int first = placed++ * billPoints.Length;
            for (int i = 0; i < billPoints.Length; i++)
            {
                Vector3 p = billPoints[i] * size, n = billNormals[i];
                allPoints[first + i] = place + right * p.x + up * p.y + forward * p.z;
                allNormals[first + i] = right * n.x + up * n.y + forward * n.z;
            }
        }
    }
}
