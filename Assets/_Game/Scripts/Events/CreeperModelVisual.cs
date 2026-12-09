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
        private static readonly int Walking = Animator.StringToHash("Walking");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        private void Awake()
        {
            properties = new MaterialPropertyBlock();
            puffDirections = new Vector3[puffs.Length];
            for (int i = 0; i < puffs.Length; i++) puffDirections[i] = puffs[i].localPosition.normalized;
            blast.gameObject.SetActive(false);
        }
        public void Motion(float speed, bool paused)
        {
            if (!rig.gameObject.activeSelf) return;
            animator.SetBool(Walking, speed > 0.05f);
            animator.speed = paused ? 0f : speed > 0.05f ? Mathf.Clamp(speed / 1.5f, 0.1f, 4f) : 1f;
        }
        public void Fuse(float progress, float elapsed)
        {
            float flash = Mathf.Sin(elapsed * Mathf.Lerp(12f, 35f, progress)) > 0f ? progress : 0f;
            properties.SetColor(BaseColor, Color.Lerp(Color.white, Color.black, flash));
            properties.SetColor(Emission, Color.white * flash * 1.8f);
            foreach (var renderer in skin) renderer.SetPropertyBlock(properties);
            rig.localScale = new Vector3(1f + progress * 0.16f, 1f + progress * 0.08f, 1f + progress * 0.16f);
        }
        public void Explosion(float elapsed, float radius)
        {
            rig.gameObject.SetActive(false); blast.gameObject.SetActive(true);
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
