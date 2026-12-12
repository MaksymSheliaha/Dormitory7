using System;
using System.Collections.Generic;
using Dormitory7.Audio;
using Dormitory7.Core;
using Dormitory7.Interaction;
using Dormitory7.UI;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Dormitory7.Features.Gym
{
    [Serializable]
    public struct BoomboxTrack
    {
        public string title;
        public AudioClip clip;
    }

    public class BoomboxInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private List<BoomboxTrack> tracks = new List<BoomboxTrack>();
        [SerializeField] private int currentTrackIndex;

        private bool _isMenuOpen;
        private PlayerContext _ctx;
        private GameObject _menuCanvasGo;
        private TextMeshProUGUI _nowPlayingLabel;
        private readonly List<Image> _rowBackgrounds = new List<Image>();
        private readonly List<Image> _rowAccentBars = new List<Image>();
        private readonly List<TextMeshProUGUI> _rowLabels = new List<TextMeshProUGUI>();

        private static readonly Color BackdropColor = new Color(0.02f, 0.02f, 0.04f, 0.58f);
        private static readonly Color CardBg = new Color(0.09f, 0.08f, 0.12f, 0.96f);
        private static readonly Color AccentPink = new Color(0.92f, 0.34f, 0.62f, 1f);
        private static readonly Color AccentSoftPink = new Color(0.96f, 0.66f, 0.80f, 1f);
        private static readonly Color DividerColor = new Color(1f, 1f, 1f, 0.10f);
        private static readonly Color RowNormal = new Color(0.15f, 0.14f, 0.20f, 0.92f);
        private static readonly Color RowHover = new Color(0.24f, 0.19f, 0.30f, 0.98f);
        private static readonly Color RowActive = new Color(0.38f, 0.16f, 0.29f, 0.98f);
        private static readonly Color CloseNormal = new Color(0.20f, 0.15f, 0.19f, 0.95f);
        private static readonly Color CloseHover = new Color(0.34f, 0.18f, 0.24f, 1f);

        private void Awake()
        {
            if (tracks.Count == 0)
            {
                tracks.Add(new BoomboxTrack { title = "Стандартний фонк", clip = null });
            }
        }

        private void OnDestroy()
        {
            if (_isMenuOpen)
                CloseMenu();
            if (_menuCanvasGo != null)
                Destroy(_menuCanvasGo);
        }

        public string GetPrompt(PlayerContext context)
        {
            if (_isMenuOpen) return string.Empty;
            string currentTitle = GetTrackTitle(currentTrackIndex);
            return $"[E] Бумбокс: {currentTitle} (обрати трек)";
        }

        public bool CanInteract(PlayerContext context)
        {
            return !_isMenuOpen && tracks.Count > 0;
        }

        public void Interact(PlayerContext context)
        {
            if (!CanInteract(context)) return;
            OpenMenu(context);
        }

        private string GetTrackTitle(int index)
        {
            if (index < 0 || index >= tracks.Count) return "Стандартний фонк";
            return string.IsNullOrWhiteSpace(tracks[index].title) ? $"Трек {index + 1}" : tracks[index].title;
        }

        private void OpenMenu(PlayerContext context)
        {
            _ctx = context;
            _isMenuOpen = true;

            _ctx.Controller?.SetMovementLocked(true);
            _ctx.Controller?.SetLookLocked(true);
            _ctx.Inventory?.SetInputLocked(true);
            GameStateManager.Instance?.RegisterActiveQte(CloseMenu);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            EnsureMenuUi();
            RefreshRowHighlights();
            _menuCanvasGo.SetActive(true);
        }

        private void CloseMenu()
        {
            if (!_isMenuOpen) return;
            _isMenuOpen = false;
            GameStateManager.Instance?.UnregisterActiveQte(CloseMenu);

            _ctx.Controller?.SetMovementLocked(false);
            _ctx.Controller?.SetLookLocked(false);
            _ctx.Inventory?.SetInputLocked(false);

            bool isPlaying = GameStateManager.Instance == null || GameStateManager.Instance.CurrentState == GameState.Playing;
            Cursor.lockState = isPlaying ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !isPlaying;

            if (_menuCanvasGo != null)
                _menuCanvasGo.SetActive(false);
        }

        private void Update()
        {
            if (!_isMenuOpen) return;
            if (GameStateManager.Instance != null && GameStateManager.Instance.CurrentState != GameState.Playing)
            {
                CloseMenu();
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            for (int i = 0; i < Mathf.Min(9, tracks.Count); i++)
            {
                Key key = Key.Digit1 + i;
                if (kb[key].wasPressedThisFrame)
                {
                    SelectTrack(i);
                    return;
                }
            }
        }

        public void SelectTrack(int index)
        {
            if (index < 0 || index >= tracks.Count) return;
            currentTrackIndex = index;

            BoomboxTrack track = tracks[index];
            AudioManager.Instance?.SetGymMusicClip(track.clip);
            HudController.Instance?.ShowToast($"Бумбокс: {GetTrackTitle(index)}");
            CloseMenu();
        }

        private void RefreshRowHighlights()
        {
            if (_nowPlayingLabel != null)
                _nowPlayingLabel.text = $"Зараз грає: {GetTrackTitle(currentTrackIndex)}";

            for (int i = 0; i < _rowBackgrounds.Count; i++)
            {
                bool isActive = i == currentTrackIndex;
                if (_rowBackgrounds[i] != null)
                    _rowBackgrounds[i].color = isActive ? RowActive : RowNormal;
                if (i < _rowAccentBars.Count && _rowAccentBars[i] != null)
                    _rowAccentBars[i].enabled = isActive;
                if (i < _rowLabels.Count && _rowLabels[i] != null)
                {
                    string prefix = isActive ? $">  [{i + 1}]  " : $"    [{i + 1}]  ";
                    _rowLabels[i].text = prefix + GetTrackTitle(i);
                    _rowLabels[i].color = isActive ? Color.white : new Color(0.86f, 0.86f, 0.90f, 1f);
                }
            }
        }

        private void EnsureMenuUi()
        {
            if (_menuCanvasGo != null) return;

            TMP_FontAsset font = FindCyrillicFont();

            _menuCanvasGo = new GameObject("BoomboxTrackPickerUI");
            Canvas canvas = _menuCanvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 120;

            CanvasScaler scaler = _menuCanvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            _menuCanvasGo.AddComponent<GraphicRaycaster>();

            // Dimmed backdrop (click outside to close)
            GameObject backdrop = new GameObject("Backdrop", typeof(RectTransform), typeof(Image), typeof(Button));
            backdrop.transform.SetParent(_menuCanvasGo.transform, false);
            RectTransform bdRt = backdrop.GetComponent<RectTransform>();
            bdRt.anchorMin = Vector2.zero;
            bdRt.anchorMax = Vector2.one;
            bdRt.offsetMin = Vector2.zero;
            bdRt.offsetMax = Vector2.zero;
            backdrop.GetComponent<Image>().color = BackdropColor;
            Button bdBtn = backdrop.GetComponent<Button>();
            bdBtn.transition = Selectable.Transition.None;
            bdBtn.onClick.AddListener(CloseMenu);

            // Center card
            GameObject card = new GameObject("Card", typeof(RectTransform), typeof(Image), typeof(Outline));
            card.transform.SetParent(_menuCanvasGo.transform, false);
            card.GetComponent<Image>().color = CardBg;
            Outline cardOutline = card.GetComponent<Outline>();
            cardOutline.effectColor = new Color(AccentPink.r, AccentPink.g, AccentPink.b, 0.45f);
            cardOutline.effectDistance = new Vector2(2f, -2f);

            float cardHeight = 250f + tracks.Count * 66f;
            RectTransform cardRt = card.GetComponent<RectTransform>();
            cardRt.sizeDelta = new Vector2(620f, cardHeight);
            cardRt.anchoredPosition = Vector2.zero;

            // Top retro-pink accent stripe
            GameObject topStripe = new GameObject("TopStripe", typeof(RectTransform), typeof(Image));
            topStripe.transform.SetParent(card.transform, false);
            topStripe.GetComponent<Image>().color = AccentPink;
            RectTransform stripeRt = topStripe.GetComponent<RectTransform>();
            stripeRt.anchorMin = new Vector2(0f, 1f);
            stripeRt.anchorMax = new Vector2(1f, 1f);
            stripeRt.pivot = new Vector2(0.5f, 1f);
            stripeRt.sizeDelta = new Vector2(0f, 6f);
            stripeRt.anchoredPosition = Vector2.zero;

            // Content container
            GameObject content = new GameObject("Content", typeof(RectTransform), typeof(VerticalLayoutGroup));
            content.transform.SetParent(card.transform, false);
            RectTransform contentRt = content.GetComponent<RectTransform>();
            contentRt.anchorMin = Vector2.zero;
            contentRt.anchorMax = Vector2.one;
            contentRt.offsetMin = new Vector2(28f, 22f);
            contentRt.offsetMax = new Vector2(-28f, -26f);

            VerticalLayoutGroup layout = content.GetComponent<VerticalLayoutGroup>();
            layout.spacing = 10f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;

            CreateLabel(content.transform, "БУМБОКС  -  ПЛЕЙЛИСТ", 28, font, TextAlignmentOptions.Left, 38f, Color.white, FontStyles.Bold);
            _nowPlayingLabel = CreateLabel(content.transform, "", 18, font, TextAlignmentOptions.Left, 24f, AccentSoftPink);

            // Divider
            GameObject div = new GameObject("Divider", typeof(RectTransform), typeof(Image), typeof(LayoutElement));
            div.transform.SetParent(content.transform, false);
            div.GetComponent<Image>().color = DividerColor;
            LayoutElement divLe = div.GetComponent<LayoutElement>();
            divLe.preferredHeight = 2f;
            divLe.minHeight = 2f;

            _rowBackgrounds.Clear();
            _rowAccentBars.Clear();
            _rowLabels.Clear();

            for (int i = 0; i < tracks.Count; i++)
            {
                int capturedIndex = i;
                GameObject btnGo = new GameObject($"TrackBtn_{i}", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
                btnGo.transform.SetParent(content.transform, false);
                btnGo.GetComponent<LayoutElement>().preferredHeight = 56f;

                Image bg = btnGo.GetComponent<Image>();
                bg.color = RowNormal;
                _rowBackgrounds.Add(bg);

                Button btn = btnGo.GetComponent<Button>();
                ColorBlock cb = btn.colors;
                cb.normalColor = Color.white;
                cb.highlightedColor = new Color(1.22f, 1.15f, 1.28f, 1f);
                cb.pressedColor = new Color(0.85f, 0.80f, 0.90f, 1f);
                cb.fadeDuration = 0.08f;
                btn.colors = cb;
                btn.onClick.AddListener(() => SelectTrack(capturedIndex));

                // Left active indicator bar
                GameObject bar = new GameObject("ActiveBar", typeof(RectTransform), typeof(Image));
                bar.transform.SetParent(btnGo.transform, false);
                Image barImg = bar.GetComponent<Image>();
                barImg.color = AccentPink;
                RectTransform barRt = bar.GetComponent<RectTransform>();
                barRt.anchorMin = new Vector2(0f, 0f);
                barRt.anchorMax = new Vector2(0f, 1f);
                barRt.pivot = new Vector2(0f, 0.5f);
                barRt.sizeDelta = new Vector2(6f, 0f);
                barRt.anchoredPosition = Vector2.zero;
                _rowAccentBars.Add(barImg);

                TextMeshProUGUI lbl = CreateLabel(btnGo.transform, "", 21, font, TextAlignmentOptions.MidlineLeft, 56f, Color.white, FontStyles.Normal, 20f);
                _rowLabels.Add(lbl);
            }

            // Footer hint + Close button
            CreateLabel(content.transform, $"[1–{Mathf.Min(9, tracks.Count)}] Швидкий вибір   •   [Esc] Закрити", 16, font, TextAlignmentOptions.Center, 22f, new Color(0.65f, 0.65f, 0.72f, 1f));

            GameObject closeGo = new GameObject("CloseBtn", typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
            closeGo.transform.SetParent(content.transform, false);
            closeGo.GetComponent<LayoutElement>().preferredHeight = 44f;
            Image closeImg = closeGo.GetComponent<Image>();
            closeImg.color = CloseNormal;
            Button closeBtn = closeGo.GetComponent<Button>();
            ColorBlock ccb = closeBtn.colors;
            ccb.normalColor = Color.white;
            ccb.highlightedColor = new Color(1.3f, 1.1f, 1.15f, 1f);
            ccb.pressedColor = new Color(0.85f, 0.8f, 0.82f, 1f);
            closeBtn.colors = ccb;
            closeBtn.onClick.AddListener(CloseMenu);
            CreateLabel(closeGo.transform, "Закрити", 19, font, TextAlignmentOptions.Center, 44f, new Color(0.95f, 0.85f, 0.88f, 1f));
        }

        private static TextMeshProUGUI CreateLabel(
            Transform parent,
            string text,
            float size,
            TMP_FontAsset font,
            TextAlignmentOptions align,
            float height,
            Color color,
            FontStyles style = FontStyles.Normal,
            float leftPad = 0f)
        {
            GameObject go = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            LayoutElement le = go.AddComponent<LayoutElement>();
            le.preferredHeight = height;

            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(leftPad, 0f);
            rt.offsetMax = new Vector2(-leftPad, 0f);

            TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.alignment = align;
            tmp.color = color;
            if (font != null) tmp.font = font;
            return tmp;
        }

        private static TMP_FontAsset FindCyrillicFont()
        {
            foreach (TMP_FontAsset f in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            {
                if (f != null && f.name.Contains("Cyrillic"))
                    return f;
            }
            return null;
        }
    }
}
