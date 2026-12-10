using UnityEngine;

namespace DeliveryRider
{
    public sealed class CreeperModelVisual : MonoBehaviour
    {
        [SerializeField] private Animator animator;
        [SerializeField] private Transform rig, blast;
        [SerializeField] private Renderer[] skin = System.Array.Empty<Renderer>();
        [SerializeField] private Transform[] puffs = System.Array.Empty<Transform>();
        private MaterialPropertyBlock properties;
        private Vector3[] puffDirections;
        private IncidentFx fx;
        private Vector3 rigRest;
        private float fuse = -1f, blastRadius, nextSpark;
        private bool exploded;
        private static readonly int Walking = Animator.StringToHash("Walking");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        private void Awake()
        {
            properties = new MaterialPropertyBlock();
            puffDirections = new Vector3[puffs.Length];
            for (int i = 0; i < puffs.Length; i++) puffDirections[i] = puffs[i].localPosition.normalized;
            blast.gameObject.SetActive(false);
            rigRest = rig.localPosition;
            fx = IncidentFx.For(this);
        }
        public void Motion(float speed, bool paused)
        {
            if (!rig.gameObject.activeSelf) return;
            animator.SetBool(Walking, speed > 0.05f);
            animator.speed = paused ? 0f : speed > 0.05f ? Mathf.Clamp(speed / 1.5f, 0.1f, 4f) : 1f;
        }
        public void Fuse(float progress, float radius) { fuse = progress; blastRadius = radius; }

        // White pulses that come faster and faster while the body swells and trembles.
        private void LateUpdate()
        {
            if (fuse < 0f || exploded) return;
            float beat = 2.2f * fuse + 5f * fuse * fuse;
            float flash = IncidentFx.Smooth(.35f, .65f, .5f - .5f * Mathf.Cos(beat * Mathf.PI * 2f));
            properties.SetColor(BaseColor, Color.Lerp(Color.white, Color.black, flash));
            properties.SetColor(Emission, new Color(1f, .95f, .82f) * (flash * 1.8f));
            foreach (var renderer in skin) renderer.SetPropertyBlock(properties);
            float swell = 1f + .22f * fuse * fuse + .07f * flash;
            rig.localScale = new Vector3(swell, swell * (1f - .05f * flash), swell);
            rig.localPosition = rigRest + Vector3.right * (Mathf.Sin(Time.time * 60f) * .035f * fuse);
            fx?.ShowCreeperFuse(transform.position, 1.75f * swell, blastRadius, fuse, flash, ref nextSpark);
        }

        public void Explosion(float elapsed, float radius)
        {
            if (!exploded)
            {
                exploded = true;
                rig.gameObject.SetActive(false);
                if (fx != null) fx.PlayCreeperBlast(transform.position, radius);
                else blast.gameObject.SetActive(true);
            }
            if (fx != null) return;
            float t = Mathf.Clamp01(elapsed / 0.8f);
            for (int i = 0; i < puffs.Length; i++)
            {
                float offset = i / (float)Mathf.Max(1, puffs.Length) * 0.12f;
                float age = Mathf.Clamp01((t - offset) / (1f - offset));
                puffs[i].localPosition = puffDirections[i] * (radius * Mathf.Lerp(0.12f, 0.85f, Mathf.Sqrt(age))) + Vector3.up * (age * 0.7f);
                float size = radius * 0.5f * Mathf.Sin(age * Mathf.PI);
                puffs[i].localScale = Vector3.one * size;
            }
        }
    }
}
