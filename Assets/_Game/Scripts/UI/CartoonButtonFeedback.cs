using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeliveryRider
{
    // Button still owns navigation, click and gameplay callbacks. Paper and link feedback leave its hit rect alone.
    [RequireComponent(typeof(Button))]
    public sealed class CartoonButtonFeedback : BaseMeshEffect, IPointerEnterHandler, IPointerDownHandler,
        IPointerUpHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        internal enum Style { Legacy, Paper, Link }
        private static readonly Color HoverInk = new Color32(32, 117, 92, 255);
        private const float Lift = 2f, Press = -3f, MotionSeconds = .1f;
        private RectTransform rect, mark;
        private Button button;
        private Shadow shadow;
        private LabelMotion[] labels;
        private PaperButtonDecoration[] decorations;
        private Vector2 rest, shadowRest;
        private float paperOffset, shadowOffset;
        private bool pressed, pointerOver, focused;
        private int pointerReleaseFrame = -1;
        private Style style;
        // A link's arrow that leans left while the link is hot.
        internal RectTransform Nudge { get; set; }
        private float nudge;

        internal static void Configure(Button button, Style style)
        {
            if (button == null || button.GetComponent<Graphic>() == null) return;
            var feedback = button.GetComponent<CartoonButtonFeedback>();
            if (feedback == null) feedback = button.gameObject.AddComponent<CartoonButtonFeedback>();
            feedback.style = style;
        }

        // The UI input module sends PointerUp before the Button invokes its click callback.
        internal static bool WasPointerClick(Button source)
            => source != null && source.TryGetComponent<CartoonButtonFeedback>(out var feedback)
                && feedback.pointerReleaseFrame == Time.frameCount;

        protected override void Awake() { base.Awake(); rect = (RectTransform)transform; button = GetComponent<Button>(); }

        public void OnPointerEnter(PointerEventData data) => pointerOver = true;
        public void OnSelect(BaseEventData data) => focused = data is not PointerEventData;
        public void OnDeselect(BaseEventData data) => focused = false;

        public void OnPointerDown(PointerEventData data)
        {
            if (pressed || !button.IsInteractable() || data.button != PointerEventData.InputButton.Left) return;
            pressed = true;
            if (style != Style.Legacy) return;
            rest = rect.anchoredPosition;
            rect.anchoredPosition = rest + Vector2.up * Press;
        }

        public void OnPointerUp(PointerEventData data)
        {
            if (data.button != PointerEventData.InputButton.Left) return;
            if (pressed) pointerReleaseFrame = Time.frameCount;
            ReleasePress();
        }

        public void OnPointerExit(PointerEventData data)
        {
            pointerOver = false;
            ReleasePress();
        }

        private void LateUpdate()
        {
            if (style == Style.Legacy) return;
            bool available = button.IsInteractable();
            if (!available) pressed = false;
            bool hot = available && (pointerOver || focused);
            if (style == Style.Paper)
            {
                float goal = !available ? 0f : pressed ? Press : hot ? Lift : 0f;
                SetPaper(available ? Mathf.MoveTowards(paperOffset, goal, (pressed || paperOffset < 0f ? Lift - Press : Lift) * Time.unscaledDeltaTime / MotionSeconds) : 0f);
                return;
            }
            if (Nudge != null)
            {
                float lean = Mathf.MoveTowards(nudge, hot ? -Lift : 0f, Lift * Time.unscaledDeltaTime / MotionSeconds);
                Nudge.anchoredPosition += Vector2.right * (lean - nudge);
                nudge = lean;
            }
            if (hot && mark == null) BuildMark();
            if (mark != null && mark.gameObject.activeSelf != hot) mark.gameObject.SetActive(hot);
        }

        private void SetPaper(float offset)
        {
            if (Mathf.Approximately(paperOffset, offset)) return;
            if (graphic is not Image || graphic != button.targetGraphic) return;
            if (shadow == null)
                foreach (var effect in GetComponents<Shadow>())
                    if (effect.GetType() == typeof(Shadow)) { shadow = effect; shadowRest = effect.effectDistance; break; }
            paperOffset = offset;
            graphic.SetVerticesDirty();
            if (labels == null)
            {
                var texts = GetComponentsInChildren<TMP_Text>(true);
                labels = new LabelMotion[texts.Length];
                for (int i = 0; i < texts.Length; i++)
                    if (texts[i].GetComponentInParent<Button>(true) == button)
                        labels[i] = new LabelMotion(this, texts[i]);
            }
            foreach (var label in labels) label?.Refresh();
            if (decorations == null)
            {
                var parts = GetComponentsInChildren<Graphic>(true);
                decorations = new PaperButtonDecoration[parts.Length];
                for (int i = 0; i < parts.Length; i++)
                {
                    var part = parts[i];
                    if (part.transform == transform || part is TMP_Text || part is TMP_SubMeshUI
                        || part.GetComponentInParent<Button>(true) != button) continue;
                    var decoration = part.GetComponent<PaperButtonDecoration>();
                    if (decoration == null) decoration = part.gameObject.AddComponent<PaperButtonDecoration>();
                    decoration.Owner = this;
                    decorations[i] = decoration;
                }
            }
            foreach (var decoration in decorations)
                if (decoration != null) decoration.Refresh();
            if (shadow == null || !shadow.enabled) return;
            // Some screens recolor their button and reset the shadow when its action changes.
            if (shadow.effectDistance != shadowRest + Vector2.up * shadowOffset) shadowRest = shadow.effectDistance;
            shadowOffset = -offset;
            shadow.effectDistance = shadowRest + Vector2.up * shadowOffset;
        }

        private void BuildMark()
        {
            mark = new GameObject("Button hover", typeof(RectTransform)).GetComponent<RectTransform>();
            mark.gameObject.layer = gameObject.layer;
            mark.SetParent(rect, false);
            mark.anchorMin = Vector2.zero;
            mark.anchorMax = Vector2.one;
            mark.offsetMin = mark.offsetMax = Vector2.zero;
            Stroke(new Vector2(.14f, 0f), new Vector2(.86f, 0f), new Vector2(0f, 1f), new Vector2(0f, 3f));
        }

        private void Stroke(Vector2 min, Vector2 max, Vector2 left, Vector2 right)
        {
            var image = new GameObject("Ink", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.gameObject.layer = gameObject.layer;
            image.transform.SetParent(mark, false);
            image.raycastTarget = false;
            image.color = HoverInk;
            var stroke = image.rectTransform;
            stroke.anchorMin = min; stroke.anchorMax = max;
            stroke.offsetMin = left; stroke.offsetMax = right;
        }

        protected override void OnDisable()
        {
            base.OnDisable();
            pointerOver = focused = false;
            pointerReleaseFrame = -1;
            ReleasePress();
            SetPaper(0f);
            if (mark != null) mark.gameObject.SetActive(false);
        }

        protected override void OnDestroy()
        {
            if (labels != null)
                foreach (var label in labels) label?.Release();
            base.OnDestroy();
        }

        // TMP draws its own mesh, so use the same face offset just before it uploads the glyphs.
        private sealed class LabelMotion
        {
            private readonly CartoonButtonFeedback owner;
            private readonly TMP_Text text;

            public LabelMotion(CartoonButtonFeedback owner, TMP_Text text)
            {
                this.owner = owner;
                this.text = text;
                text.OnPreRenderText += OffsetGlyphs;
            }

            public void Refresh()
            {
                if (text != null && text.isActiveAndEnabled) text.ForceMeshUpdate();
            }

            public void Release()
            {
                if (text != null) text.OnPreRenderText -= OffsetGlyphs;
            }

            private void OffsetGlyphs(TMP_TextInfo info)
            {
                if (Mathf.Approximately(owner.paperOffset, 0f)) return;
                var delta = owner.PaperOffsetAt(text.transform);
                for (int m = 0; m < info.materialCount; m++)
                {
                    var mesh = info.meshInfo[m];
                    for (int i = 0; i < mesh.vertexCount; i++) mesh.vertices[i] += delta;
                }
            }
        }

        private void ReleasePress()
        {
            if (!pressed) return;
            pressed = false;
            if (style == Style.Legacy && rect != null) rect.anchoredPosition = rest;
        }

        internal Vector3 PaperOffsetAt(Transform graphicTransform)
            => graphicTransform == rect ? Vector3.up * paperOffset
                : graphicTransform.InverseTransformVector(rect.TransformVector(Vector3.up * paperOffset));

        public override void ModifyMesh(VertexHelper vertices)
        {
            if (IsActive()) OffsetMesh(vertices, transform);
        }

        // The raycaster checks the Graphic's RectTransform, not these shifted vertices.
        internal void OffsetMesh(VertexHelper vertices, Transform graphicTransform)
        {
            if (Mathf.Approximately(paperOffset, 0f)) return;
            var delta = PaperOffsetAt(graphicTransform);
            var vertex = new UIVertex();
            for (int i = 0; i < vertices.currentVertCount; i++)
            {
                vertices.PopulateUIVertex(ref vertex, i);
                vertex.position += delta;
                vertices.SetUIVertex(vertex, i);
            }
        }
    }

    // Runtime-only companion for icon meshes and drawn ticket details; no transform or hitbox changes.
    internal sealed class PaperButtonDecoration : BaseMeshEffect
    {
        public CartoonButtonFeedback Owner { get; set; }

        internal void Refresh() { if (graphic != null) graphic.SetVerticesDirty(); }

        public override void ModifyMesh(VertexHelper vertices)
        {
            if (IsActive() && Owner != null) Owner.OffsetMesh(vertices, transform);
        }
    }
}
