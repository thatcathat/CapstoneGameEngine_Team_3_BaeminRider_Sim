using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // The phone held in the rider's hand (user decision 2026-12-01). Normally it is not on the screen: the rider holds
    // a small 3D phone in the right hand. Tab or M brings it up out of the hand onto the screen (it grows from where
    // the right hand is on screen into the call, order or map screen) and puts it back after. The pocket watch that
    // was in the left hand is gone; the sundial at the top left tells the time again (user decision 2026-12-04).
    // Notices come up as speech bubbles around the rider while it holds the phone (RiderPhone.Bubbles.cs), and the
    // phone's screen lights up. This is the base for
    // dropping the phone in a crash later (next step), when none of this information would come. The rider is a capsule
    // without arms for now, so the hands are points at its front sides, at chest height.
    public sealed partial class RiderPhone
    {
        [Header("In the hands (test values)")]
        [Tooltip("Where the right hand holds the phone, on the rider's visual root, in metres.")]
        [SerializeField] private Vector3 rightHand = new Vector3(0.62f, 0f, 0.08f);
        [Tooltip("The held phone is drawn this much larger than life, so it reads next to the 1 m wide capsule.")]
        [SerializeField, Range(0.5f, 4f)] private float heldSize = 2f;
        [Tooltip("Held tipped toward the rider's face, which also turns its screen up toward the camera behind.")]
        [SerializeField] private Vector3 heldTilt = new Vector3(45f, 0f, 0f);
        [Tooltip("On the rider model: the held phone's centre in metres from the wrist, x toward the fingers and y out of the palm.")]
        [SerializeField] private Vector2 palmHold = new Vector2(0.085f, 0.058f);
        [Tooltip("Size at the hand, as a share of the full screen phone: it grows from there when brought up.")]
        [SerializeField, Range(0.005f, 0.3f)] private float handScale = 0.03f;
        [Tooltip("Screen tilt at the hand; also the tilt of the notices beside the hand.")]
        [SerializeField] private Vector3 handTilt = new Vector3(5f, 20f, 0f);
        [Tooltip("Seconds the held phone's screen glows after a notice.")]
        [SerializeField, Min(0.1f)] private float glowSeconds = 1.5f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly Color DarkScreen = new Color32(30, 34, 38, 255);
        private Transform heldPhone;
        private Material heldScreen;
        private readonly System.Collections.Generic.List<Material> heldMaterials = new System.Collections.Generic.List<Material>();
        // 0 in the hands, 1 out on the screen; and of being out, the share that is the map (the rest Tab).
        private float outAmount, mapShare, glow;

        // The held phone: plain shapes in the rider's own curved-world material, never saved with the scene.
        private void BuildHeld()
        {
            var body = rider != null ? rider.transform.Find("VisualRoot") : null;
            var basis = body != null && body.TryGetComponent<Renderer>(out var skin) ? skin.sharedMaterial : null;
            if (basis == null) return;
            Material Paint(Color color)
            {
                var material = new Material(basis) { name = "Held" };
                material.SetTexture("_BaseMap", null);
                material.SetColor(BaseColorId, color);
                material.DisableKeyword("_EMISSION");
                heldMaterials.Add(material);
                return material;
            }
            var model = rider.GetComponentInChildren<RiderModelVisual>(true);
            var grip = model != null ? model.PhoneGrip : null;
            heldPhone = Anchor("HeldPhone", grip != null ? grip : body, grip != null ? Vector3.zero : rightHand);
            if (grip != null)
            {
                heldPhone.localRotation = Quaternion.identity;
                LayInPalm(heldPhone, model.GetComponent<Animator>());
            }
            Piece(PrimitiveType.Cube, heldPhone, new Vector3(0.075f, 0.15f, 0.012f), Vector3.zero, Quaternion.identity, Paint(BodyColor));
            heldScreen = Paint(DarkScreen);
            heldScreen.EnableKeyword("_EMISSION");
            heldScreen.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            // A quad faces -z: the side turned toward the rider's face and, tipped, up toward the camera.
            Piece(PrimitiveType.Quad, heldPhone, new Vector3(0.066f, 0.138f, 1f), new Vector3(0f, 0f, -0.0065f), Quaternion.identity, heldScreen);
        }

        // The grip point is at the wrist. From the hand's own bones: the phone lies across the palm with its top toward the
        // thumb and its screen facing out, so the fingers close over its long edge. These bones keep their places on the
        // hand in every pose, so this is needed only once.
        private void LayInPalm(Transform phoneInHand, Animator animator)
        {
            if (animator == null || !animator.isHuman) return;
            var hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
            var finger = animator.GetBoneTransform(HumanBodyBones.RightIndexProximal);
            var thumb = animator.GetBoneTransform(HumanBodyBones.RightThumbProximal);
            if (hand == null || finger == null || thumb == null) return;
            var along = (finger.position - hand.position).normalized;
            var top = Vector3.ProjectOnPlane(thumb.position - hand.position, along).normalized;
            var palm = Vector3.Cross(along, top);
            if (palm.sqrMagnitude < 0.5f) return;
            // The screen is on the phone's -z side.
            phoneInHand.SetPositionAndRotation(hand.position + along * palmHold.x + palm * palmHold.y, Quaternion.LookRotation(-palm, top));
        }

        private Transform Anchor(string name, Transform body, Vector3 at)
        {
            var anchor = new GameObject(name) { hideFlags = HideFlags.DontSave }.transform;
            anchor.SetParent(body, false);
            anchor.localPosition = at;
            anchor.localRotation = Quaternion.Euler(heldTilt);
            anchor.localScale = Vector3.one * heldSize;
            return anchor;
        }

        private static void Piece(PrimitiveType shape, Transform parent, Vector3 size, Vector3 at, Quaternion turn, Material material)
        {
            var piece = GameObject.CreatePrimitive(shape);
            piece.hideFlags = HideFlags.DontSave;
            // Only to be seen: no collider to bump the rider or the traffic.
            Object.DestroyImmediate(piece.GetComponent<Collider>());
            piece.transform.SetParent(parent, false);
            piece.transform.localPosition = at;
            piece.transform.localRotation = turn;
            piece.transform.localScale = size;
            var renderer = piece.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void DestroyHeld()
        {
            if (heldPhone != null) Object.DestroyImmediate(heldPhone.gameObject);
            foreach (var material in heldMaterials) if (material != null) Object.DestroyImmediate(material);
            heldMaterials.Clear();
        }

        // Where the hand is on the phone canvas, from its bottom left corner; false when it is behind the camera or well
        // off the screen.
        private bool HandOnCanvas(Transform hand, out Vector2 point)
        {
            point = default;
            if (hand == null || worldCamera == null || canvasArea == null) return false;
            var screen = worldCamera.WorldToScreenPoint(hand.position);
            if (screen.z <= 0f) return false;
            float k = canvasArea.rect.height / Mathf.Max(1f, worldCamera.pixelHeight);
            point = new Vector2(screen.x * k, screen.y * k);
            return point.x > -100f && point.x < canvasArea.rect.width + 100f && point.y > -100f && point.y < canvasArea.rect.height + 100f;
        }

        // The phone's resting spot is the right hand on screen, measured from the bottom right as the phone is placed;
        // with the hand out of sight, the old corner spot.
        private Vector2 PhoneHandPosition => HandOnCanvas(heldPhone, out var at) ? new Vector2(at.x - canvasArea.rect.width, at.y) : restPosition;
        private Vector3 PhoneHandTilt => HandOnCanvas(heldPhone, out _) ? handTilt : restTilt;

        // Called from Move once the springs have stepped: what shows where, and the held phone's notice glow.
        private void ShowHeld(float dt)
        {
            bool bodyOut = outAmount > 0.01f;
            foreach (var part in phoneBody) if (part.activeSelf != bodyOut) part.SetActive(bodyOut);
            bool inHand = outAmount < 0.05f;
            if (heldPhone != null && heldPhone.gameObject.activeSelf != inHand) heldPhone.gameObject.SetActive(inHand);
            if (heldScreen == null) return;
            glow = Mathf.MoveTowards(glow, 0f, dt / glowSeconds);
            heldScreen.SetColor(BaseColorId, Color.Lerp(DarkScreen, Mint, glow));
            heldScreen.SetColor(EmissionId, Mint * (glow * 2f));
        }
    }
}
