using UnityEngine;
using UnityEngine.Rendering;

namespace DeliveryRider
{
    // The phone and the pocket watch held in the rider's hands (user decision 2026-12-01). Normally neither is on the
    // screen: the rider holds a small 3D phone in the right hand and the watch in the left. Tab or M brings them up out
    // of the hands onto the screen (the phone grows from where the right hand is on screen into the call, order or map
    // screen; the watch from the left hand into its raised pose, or only its top for the map) and puts them back after.
    // Notices come up as speech bubbles around the rider while it holds the phone (RiderPhone.Bubbles.cs), and the
    // phone's screen lights up. This is the base for
    // dropping the phone in a crash later (next step), when none of this information would come. The rider is a capsule
    // without arms for now, so the hands are points at its front sides, at chest height.
    public sealed partial class RiderPhone
    {
        [Header("In the hands (test values)")]
        [Tooltip("Where the right hand holds the phone and the left hand the watch, on the rider's visual root, in metres.")]
        [SerializeField] private Vector3 rightHand = new Vector3(0.62f, 0f, 0.08f);
        [SerializeField] private Vector3 leftHand = new Vector3(-0.62f, 0f, 0.08f);
        [Tooltip("The held phone and watch are drawn this much larger than life, so they read next to the 1 m wide capsule.")]
        [SerializeField, Range(0.5f, 4f)] private float heldSize = 2f;
        [Tooltip("Held tipped toward the rider's face, which also turns their screens up toward the camera behind.")]
        [SerializeField] private Vector3 heldTilt = new Vector3(45f, 0f, 0f);
        [Tooltip("Size at the hand, as a share of the full screen phone and watch: they grow from there when brought up.")]
        [SerializeField, Range(0.005f, 0.3f)] private float handScale = 0.03f;
        [Tooltip("Screen tilt at the hand (the watch mirrors it); also the tilt of the notices beside the hand.")]
        [SerializeField] private Vector3 handTilt = new Vector3(5f, 20f, 0f);
        [Tooltip("Seconds the held phone's screen glows after a notice.")]
        [SerializeField, Min(0.1f)] private float glowSeconds = 1.5f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly Color DarkScreen = new Color32(30, 34, 38, 255);
        private Transform heldPhone, heldWatch;
        private Material heldScreen;
        private readonly System.Collections.Generic.List<Material> heldMaterials = new System.Collections.Generic.List<Material>();
        // 0 in the hands, 1 out on the screen; and of being out, the share that is the map (the rest Tab).
        private float outAmount, mapShare, glow;

        // The held phone and watch: plain shapes in the rider's own curved-world material, never saved with the scene.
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
            heldPhone = Anchor("HeldPhone", body, rightHand);
            Piece(PrimitiveType.Cube, heldPhone, new Vector3(0.075f, 0.15f, 0.012f), Vector3.zero, Quaternion.identity, Paint(BodyColor));
            heldScreen = Paint(DarkScreen);
            heldScreen.EnableKeyword("_EMISSION");
            heldScreen.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            // A quad faces -z: the side turned toward the rider's face and, tipped, up toward the camera.
            Piece(PrimitiveType.Quad, heldPhone, new Vector3(0.066f, 0.138f, 1f), new Vector3(0f, 0f, -0.0065f), Quaternion.identity, heldScreen);

            heldWatch = Anchor("HeldWatch", body, leftHand);
            var round = Quaternion.Euler(90f, 0f, 0f);
            Piece(PrimitiveType.Cylinder, heldWatch, new Vector3(0.066f, 0.006f, 0.066f), Vector3.zero, round, Paint(Brass));
            Piece(PrimitiveType.Cylinder, heldWatch, new Vector3(0.054f, 0.001f, 0.054f), new Vector3(0f, 0f, -0.0062f), round, Paint(FaceCream));
            Piece(PrimitiveType.Sphere, heldWatch, Vector3.one * 0.014f, new Vector3(0f, 0.038f, 0f), Quaternion.identity, Paint(Brass));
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
            if (heldWatch != null) Object.DestroyImmediate(heldWatch.gameObject);
            foreach (var material in heldMaterials) if (material != null) Object.DestroyImmediate(material);
            heldMaterials.Clear();
        }

        // Where a hand is on the phone canvas, from its bottom left corner; false when it is behind the camera or well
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
        private Vector2 WatchHandPosition => HandOnCanvas(heldWatch, out var at) ? at : watchRestPosition;
        private Vector3 PhoneHandTilt => HandOnCanvas(heldPhone, out _) ? handTilt : restTilt;
        private Vector3 WatchHandTilt => HandOnCanvas(heldWatch, out _) ? new Vector3(handTilt.x, -handTilt.y, -handTilt.z) : watchRestTilt;

        // Called from Move once the springs have stepped: what shows where, and the held phone's notice glow.
        private void ShowHeld(float dt)
        {
            bool bodyOut = outAmount > 0.01f;
            foreach (var part in phoneBody) if (part.activeSelf != bodyOut) part.SetActive(bodyOut);
            if (watch != null && showWatch && watch.gameObject.activeSelf != bodyOut) watch.gameObject.SetActive(bodyOut);
            bool inHand = outAmount < 0.05f;
            if (heldPhone != null && heldPhone.gameObject.activeSelf != inHand) heldPhone.gameObject.SetActive(inHand);
            if (heldWatch != null && heldWatch.gameObject.activeSelf != inHand) heldWatch.gameObject.SetActive(inHand && showWatch);
            if (heldScreen == null) return;
            glow = Mathf.MoveTowards(glow, 0f, dt / glowSeconds);
            heldScreen.SetColor(BaseColorId, Color.Lerp(DarkScreen, Mint, glow));
            heldScreen.SetColor(EmissionId, Mint * (glow * 2f));
        }
    }
}
