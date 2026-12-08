using System.Collections.Generic;
using UnityEngine;

namespace DeliveryRider
{
    // Debris and smoke where two cars meet head-on (user choice 2026-12-05; the project has no particle effects, so
    // these are plain shapes in CurvedLit like the hydrant's water). Burst: small cubes in both cars' colours and dark
    // grey fly out and up, bounce about, then shrink away; grey balls rise, swell and shrink away. Puff: one small
    // smoke ball, trailed by a car thrown head-on. Never knocks anybody over: the debris ignores the rider's collider.
    // Spawned and removed rarely, so it simply creates its pieces; it destroys itself when all are gone.
    public sealed class CarCrashEffect : MonoBehaviour
    {
        [SerializeField] private Material debrisMaterial;
        [SerializeField] private Material smokeMaterial;
        [Header("Debris (test values)")]
        [SerializeField, Min(0)] private int debrisCount = 12;
        [SerializeField] private Vector2 debrisSize = new Vector2(0.15f, 0.4f);
        [SerializeField] private Vector2 debrisSpeed = new Vector2(4f, 9f);
        [SerializeField, Min(0.1f)] private float debrisSeconds = 3f;
        [SerializeField, Min(0.05f)] private float debrisFadeSeconds = 0.5f;
        [SerializeField] private Color debrisDark = new Color(0.22f, 0.22f, 0.24f);
        [Header("Smoke (test values)")]
        [SerializeField, Min(0)] private int smokeCount = 6;
        [SerializeField, Min(0f)] private float smokeRise = 1.5f;
        [SerializeField] private Vector2 smokeSize = new Vector2(0.6f, 2.2f);
        [SerializeField, Min(0.05f)] private float smokeGrowSeconds = 0.8f;
        [SerializeField, Min(0.05f)] private float smokeFadeSeconds = 2.5f;
        [Tooltip("The puffs a car thrown head-on trails: smallest and largest size.")]
        [SerializeField] private Vector2 puffSize = new Vector2(0.4f, 1f);
        [SerializeField, Min(0.05f)] private float puffSeconds = 1.2f;

        private enum Kind { Debris, Smoke, Puff }

        private struct Piece
        {
            public Transform transform;
            public Kind kind;
            public float born, size;
        }

        private readonly List<Piece> pieces = new List<Piece>();
        private MaterialPropertyBlock block;

        public void Burst(Vector3 at, Color first, Color second, Collider ignore)
        {
            block ??= new MaterialPropertyBlock();
            for (int i = 0; i < debrisCount; i++)
            {
                var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.name = "Debris";
                cube.transform.SetParent(transform, false);
                cube.transform.position = at + Random.insideUnitSphere * 0.5f;
                cube.transform.rotation = Random.rotation;
                float size = Random.Range(debrisSize.x, debrisSize.y);
                cube.transform.localScale = Vector3.one * size;
                var renderer = cube.GetComponent<Renderer>();
                if (debrisMaterial != null) renderer.sharedMaterial = debrisMaterial;
                block.SetColor("_BaseColor", (i % 3) switch { 0 => first, 1 => second, _ => debrisDark });
                renderer.SetPropertyBlock(block);
                var collider = cube.GetComponent<Collider>();
                if (ignore != null) Physics.IgnoreCollision(collider, ignore);
                var piece = cube.AddComponent<Rigidbody>();
                piece.mass = 2f;
                var direction = Random.onUnitSphere;
                direction.y = Mathf.Abs(direction.y) + 0.3f;
                piece.linearVelocity = direction.normalized * Random.Range(debrisSpeed.x, debrisSpeed.y);
                piece.angularVelocity = Random.insideUnitSphere * 12f;
                pieces.Add(new Piece { transform = cube.transform, kind = Kind.Debris, born = Time.time, size = size });
            }
            for (int i = 0; i < smokeCount; i++)
                Smoke(at + new Vector3(Random.Range(-0.8f, 0.8f), Random.Range(0f, 0.6f), Random.Range(-0.8f, 0.8f)), Kind.Smoke);
        }

        public void Puff(Vector3 at) => Smoke(at, Kind.Puff);

        private void Smoke(Vector3 at, Kind kind)
        {
            var ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ball.name = kind == Kind.Puff ? "Puff" : "Smoke";
            Destroy(ball.GetComponent<Collider>());
            ball.transform.SetParent(transform, false);
            ball.transform.position = at;
            float start = kind == Kind.Puff ? puffSize.x : smokeSize.x;
            ball.transform.localScale = Vector3.one * start;
            if (smokeMaterial != null) ball.GetComponent<Renderer>().sharedMaterial = smokeMaterial;
            pieces.Add(new Piece { transform = ball.transform, kind = kind, born = Time.time, size = start });
        }

        // Pauses with the game (deltaTime 0, Time.time stopped).
        private void Update()
        {
            float dt = Time.deltaTime;
            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                var piece = pieces[i];
                if (piece.transform == null) { pieces.RemoveAt(i); continue; }
                float age = Time.time - piece.born;
                float scale;
                bool done;
                switch (piece.kind)
                {
                    case Kind.Debris:
                        scale = piece.size * (1f - Mathf.Clamp01((age - debrisSeconds) / debrisFadeSeconds));
                        done = age >= debrisSeconds + debrisFadeSeconds;
                        break;
                    case Kind.Smoke:
                        piece.transform.position += Vector3.up * (smokeRise * dt);
                        scale = age < smokeGrowSeconds
                            ? Mathf.Lerp(smokeSize.x, smokeSize.y, age / smokeGrowSeconds)
                            : smokeSize.y * (1f - Mathf.Clamp01((age - smokeGrowSeconds) / smokeFadeSeconds));
                        done = age >= smokeGrowSeconds + smokeFadeSeconds;
                        break;
                    default:
                        piece.transform.position += Vector3.up * (smokeRise * 0.6f * dt);
                        float t = Mathf.Clamp01(age / puffSeconds);
                        scale = Mathf.Lerp(puffSize.x, puffSize.y, t) * (1f - t * t);
                        done = age >= puffSeconds;
                        break;
                }
                if (done) { Destroy(piece.transform.gameObject); pieces.RemoveAt(i); continue; }
                piece.transform.localScale = Vector3.one * Mathf.Max(0.001f, scale);
            }
            if (pieces.Count == 0) Destroy(gameObject);
        }

        // Editor-time wiring by the installer.
        public void SetMaterials(Material debris, Material smoke) { debrisMaterial = debris; smokeMaterial = smoke; }
    }
}
