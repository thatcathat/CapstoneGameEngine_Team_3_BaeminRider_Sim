using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DeliveryRider
{
    // One node card of the growth tree window. It draws the node's state (locked, open, taken, full) in its colour group
    // and tells the window about the pointer: hover in and out, and right clicks. Left clicks stay with the card's Button.
    [RequireComponent(typeof(Button))]
    public sealed class GrowthNodeView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        public enum State { Locked, Open, Taken, Full }

        internal static readonly Color FocusMint = new Color32(94, 245, 180, 255);
        private static readonly Color LockedCard = new Color32(230, 229, 219, 255), LockedPart = new Color32(212, 215, 202, 255);
        private static readonly Color FadedInk = new Color32(65, 79, 72, 180), LockedInk = new Color32(61, 75, 66, 255);
        private const float ShakeSeconds = 0.32f, ShakeDistance = 7f, ShakeTurns = 2.5f;
        private Image card, plate, icon, badge, readyMark;
        private TMP_Text label, rank;
        private Outline outline;
        private Shadow shadow;
        private Vector2 rest;
        private Coroutine shaking;
        private bool layered, pointerOver, inspectFocused;

        public GrowthNode Node { get; private set; }
        public State Current { get; private set; }
        public event Action<GrowthNodeView> HoverStarted, HoverEnded, RightClicked;

        // The five colour groups from the HUD palette: 맞기 mint, 싸우기 coral, 이용하기 sky, 공통 sand, skills yellow.
        public static Color ThemeColor(GrowthTheme theme) => theme switch
        {
            GrowthTheme.Fall => CartoonUiStyle.Mint,
            GrowthTheme.Fight => CartoonUiStyle.Coral,
            GrowthTheme.Use => new Color32(146, 200, 238, 255),
            GrowthTheme.Common => new Color32(226, 211, 168, 255),
            _ => CartoonUiStyle.Yellow,
        };

        public void Bind(GrowthNode node, Image plateImage, Image iconImage, Image badgeImage, TMP_Text name, TMP_Text rankText, bool layeredVisual = false)
        {
            Node = node;
            layered = layeredVisual;
            card = GetComponent<Image>();
            plate = plateImage;
            icon = iconImage;
            badge = badgeImage;
            readyMark = transform.Find("InvestableMark").GetComponent<Image>();
            label = name;
            rank = rankText;
            outline = GetComponent<Outline>();
            foreach (var effect in GetComponents<Shadow>()) if (effect.GetType() == typeof(Shadow)) shadow = effect;
            rest = ((RectTransform)transform).anchoredPosition;
        }

        // Locked: grey and faded. Open (can be taken): paper card, colour plate. Taken: colour card. Full: colour card,
        // ink rank badge and a thicker border.
        public void Show(State state, int rankValue, int maxRank, bool canInvest = false)
        {
            Current = state;
            readyMark.enabled = canInvest;
            var theme = ThemeColor(GrowthTree.Info(Node).Theme);
            bool locked = state == State.Locked, taken = state >= State.Taken;
            card.color = locked ? LockedCard : taken ? theme : CartoonUiStyle.Paper;
            plate.color = locked ? LockedPart : taken ? CartoonUiStyle.Paper : theme;
            badge.color = locked ? LockedPart : state == State.Full ? CartoonUiStyle.Ink : state == State.Taken ? CartoonUiStyle.Paper : CartoonUiStyle.SoftPaper;
            if (layered)
            {
                card.color = locked ? LockedCard : Color.Lerp(theme, CartoonUiStyle.Paper, taken ? 0.26f : 0.62f);
                plate.color = locked ? LockedPart : theme;
                badge.color = locked ? LockedPart : ThemeStroke(theme, false);
            }
            icon.color = new Color(1f, 1f, 1f, locked ? 0.84f : 1f);
            label.color = locked ? LockedInk : CartoonUiStyle.Ink;
            rank.color = !locked && (layered || state == State.Full) ? CartoonUiStyle.Paper : locked ? LockedInk : CartoonUiStyle.Ink;
            string text = $"{rankValue}/{maxRank}";
            if (rank.text != text) rank.text = text;
            if (shadow != null) shadow.enabled = !locked;
        }

        public void SetInspectFocus(bool selected)
        {
            inspectFocused = selected;
            if (outline == null) return;
            if (layered)
            {
                Color theme = ThemeColor(GrowthTree.Info(Node).Theme);
                outline.effectColor = pointerOver ? FocusMint : ThemeStroke(theme, Current == State.Locked);
                outline.effectDistance = Vector2.one * (pointerOver ? 3.6f : selected || Current == State.Full ? 2.8f : 2f);
                return;
            }
            outline.effectColor = selected ? new Color32(26, 125, 99, 255)
                : Current == State.Locked ? FadedInk : CartoonUiStyle.Ink;
            outline.effectDistance = Vector2.one * (selected ? 3.8f : Current == State.Full ? 2.9f : 1.75f);
        }

        private static Color ThemeStroke(Color theme, bool locked)
        {
            if (locked) theme = Color.Lerp(theme, LockedPart, 0.62f);
            return theme * new Color(0.41f, 0.48f, 0.45f, 1f);
        }

        // A short side-to-side shake for a refused click.
        public void Shake()
        {
            if (shaking != null) StopCoroutine(shaking);
            if (isActiveAndEnabled) shaking = StartCoroutine(Shaking());
        }

        private IEnumerator Shaking()
        {
            var rect = (RectTransform)transform;
            for (float t = 0f; t < ShakeSeconds; t += Time.unscaledDeltaTime)
            {
                float share = t / ShakeSeconds;
                rect.anchoredPosition = rest + Vector2.right * (Mathf.Sin(share * ShakeTurns * 2f * Mathf.PI) * ShakeDistance * (1f - share));
                yield return null;
            }
            rect.anchoredPosition = rest;
            shaking = null;
        }

        private void OnDisable()
        {
            pointerOver = false;
            if (layered) SetInspectFocus(inspectFocused);
            if (shaking == null) return;
            ((RectTransform)transform).anchoredPosition = rest;
            shaking = null;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            pointerOver = true;
            if (layered) SetInspectFocus(inspectFocused);
            HoverStarted?.Invoke(this);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            pointerOver = false;
            if (layered) SetInspectFocus(inspectFocused);
            HoverEnded?.Invoke(this);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Right) RightClicked?.Invoke(this);
        }
    }
}
