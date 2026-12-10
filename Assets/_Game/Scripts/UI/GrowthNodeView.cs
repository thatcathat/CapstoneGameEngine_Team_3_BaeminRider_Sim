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

        private static readonly Color LockedCard = new Color32(214, 214, 205, 255), LockedPart = new Color32(194, 195, 186, 255);
        private static readonly Color FadedInk = new Color32(38, 53, 49, 110);
        private const float ShakeSeconds = 0.32f, ShakeDistance = 7f, ShakeTurns = 2.5f;
        private Image card, plate, icon, badge;
        private TMP_Text label, rank;
        private Outline outline;
        private Shadow shadow;
        private Vector2 rest;
        private Coroutine shaking;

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

        public void Bind(GrowthNode node, Image plateImage, Image iconImage, Image badgeImage, TMP_Text name, TMP_Text rankText)
        {
            Node = node;
            card = GetComponent<Image>();
            plate = plateImage;
            icon = iconImage;
            badge = badgeImage;
            label = name;
            rank = rankText;
            outline = GetComponent<Outline>();
            foreach (var effect in GetComponents<Shadow>()) if (effect.GetType() == typeof(Shadow)) shadow = effect;
            rest = ((RectTransform)transform).anchoredPosition;
        }

        // Locked: grey and faded. Open (can be taken): paper card, colour plate. Taken: colour card. Full: colour card,
        // ink rank badge and a thicker border.
        public void Show(State state, int rankValue, int maxRank)
        {
            Current = state;
            var theme = ThemeColor(GrowthTree.Info(Node).Theme);
            bool locked = state == State.Locked, taken = state >= State.Taken;
            card.color = locked ? LockedCard : taken ? theme : CartoonUiStyle.Paper;
            plate.color = locked ? LockedPart : taken ? CartoonUiStyle.Paper : theme;
            badge.color = locked ? LockedPart : state == State.Full ? CartoonUiStyle.Ink : state == State.Taken ? CartoonUiStyle.Paper : CartoonUiStyle.SoftPaper;
            icon.color = new Color(1f, 1f, 1f, locked ? 0.35f : 1f);
            label.color = locked ? CartoonUiStyle.Muted : CartoonUiStyle.Ink;
            rank.color = state == State.Full ? CartoonUiStyle.Paper : locked ? CartoonUiStyle.Muted : CartoonUiStyle.Ink;
            string text = $"{rankValue}/{maxRank}";
            if (rank.text != text) rank.text = text;
            if (outline != null)
            {
                outline.effectColor = locked ? FadedInk : CartoonUiStyle.Ink;
                outline.effectDistance = Vector2.one * (state == State.Full ? 3.2f : 2f);
            }
            if (shadow != null) shadow.enabled = !locked;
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
            if (shaking == null) return;
            ((RectTransform)transform).anchoredPosition = rest;
            shaking = null;
        }

        public void OnPointerEnter(PointerEventData eventData) => HoverStarted?.Invoke(this);
        public void OnPointerExit(PointerEventData eventData) => HoverEnded?.Invoke(this);

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Right) RightClicked?.Invoke(this);
        }
    }
}
