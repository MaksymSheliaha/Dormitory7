using Dormitory7.Core;
using Dormitory7.NPC;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Dormitory7.Interaction
{
    public class BedInteractable : MonoBehaviour, IInteractable
    {
        private KomendantAI _komendant;
        private bool _isConfirmOpen;
        private PlayerContext _ctx;
        private GameObject _dialogCanvasGo;
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _bodyText;
        private TextMeshProUGUI _confirmBtnLabel;

        private static readonly Color BackdropColor = new Color(0.02f, 0.03f, 0.04f, 0.62f);
        private static readonly Color CardBg = new Color(0.08f, 0.10f, 0.11f, 0.96f);
        private static readonly Color AccentWarm = new Color(0.92f, 0.68f, 0.28f, 1f);
        private static readonly Color ConfirmNormal = new Color(0.20f, 0.48f, 0.30f, 0.96f);
        private static readonly Color ConfirmHover = new Color(0.26f, 0.60f, 0.38f, 1f);
        private static readonly Color CancelNormal = new Color(0.22f, 0.22f, 0.24f, 0.96f);
        private static readonly Color CancelHover = new Color(0.32f, 0.32f, 0.36f, 1f);

        private void Start()
        {
            _komendant = FindAnyObjectByType<KomendantAI>();
        }

        private void OnDestroy()
        {
            if (_isConfirmOpen)
                CloseConfirm();
            if (_dialogCanvasGo != null)
                Destroy(_dialogCanvasGo);
        }

        private void Update()
        {
            if (!_isConfirmOpen) return;

            if (GameStateManager.Instance != null && GameStateManager.Instance.CurrentState != GameState.Playing)
            {
                CloseConfirm();
                return;
            }

            if (IsBeingChasedByKomendant())
            {
                CloseConfirm();
                return;
            }

            var kb = Keyboard.current;
            if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
            {
                ConfirmSleep();
            }
        }

        private bool IsBeingChasedByKomendant()
        {
            if (_komendant == null)
                _komendant = FindAnyObjectByType<KomendantAI>();
            return _komendant != null &&
                   (_komendant.State == KomendantState.Chasing || _komendant.State == KomendantState.BribeWindow);
        }

        public string GetPrompt(PlayerContext context)
        {
            if (_isConfirmOpen)
                return string.Empty;

            if (context.DayTime == null)
                return "[E] Лягти спати";

            if (IsBeingChasedByKomendant())
                return "Не можна спати, поки за вами женеться комендантша!";

            if (context.DayTime.CurrentDay >= 5)
                return "[E] Лягти спати — Завершити тиждень (П'ятниця!)";

            int restore = context.Stats?.Config != null ? Mathf.RoundToInt(context.Stats.Config.sleepEnergyRestore) : 25;
            return $"[E] Лягти спати (+{restore}% Енергії, наступний день)";
        }

        public bool CanInteract(PlayerContext context)
        {
            return !_isConfirmOpen && context.DayTime != null && !context.DayTime.IsWeekCompleted && !IsBeingChasedByKomendant();
        }

        public void Interact(PlayerContext context)
        {
            if (!CanInteract(context)) return;
            OpenConfirm(context);
        }

        private void OpenConfirm(PlayerContext context)
        {
            _ctx = context;
            _isConfirmOpen = true;

            _ctx.Controller?.SetMovementLocked(true);
            _ctx.Controller?.SetLookLocked(true);
            _ctx.Inventory?.SetInputLocked(true);
            GameStateManager.Instance?.RegisterActiveQte(CloseConfirm);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            EnsureDialogUi();
            PopulateDialogContent();
            _dialogCanvasGo.SetActive(true);
        }

        private void CloseConfirm()
        {
            if (!_isConfirmOpen) return;
            _isConfirmOpen = false;
            GameStateManager.Instance?.UnregisterActiveQte(CloseConfirm);

            _ctx.Controller?.SetMovementLocked(false);
            _ctx.Controller?.SetLookLocked(false);
            _ctx.Inventory?.SetInputLocked(false);

            bool isPlaying = GameStateManager.Instance == null || GameStateManager.Instance.CurrentState == GameState.Playing;
            Cursor.lockState = isPlaying ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !isPlaying;

            if (_dialogCanvasGo != null)
                _dialogCanvasGo.SetActive(false);
        }

        private void ConfirmSleep()
        {
            var dayTime = _ctx.DayTime;
            CloseConfirm();
            if (dayTime != null && !dayTime.IsWeekCompleted && !IsBeingChasedByKomendant())
                dayTime.SleepAndAdvanceDay();
        }

        private void PopulateDialogContent()
        {
            var dayTime = _ctx.DayTime;
            var stats = _ctx.Stats;
            bool isFriday = dayTime != null && dayTime.CurrentDay >= 5;
            int restore = stats?.Config != null ? Mathf.RoundToInt(stats.Config.sleepEnergyRestore) : 25;
            float trash = stats != null ? stats.Trash : 0f;
            float threshold = stats?.Config != null ? stats.Config.komendantTrashThreshold : 50f;

            if (_titleText != null)
                _titleText.text = isFriday ? "ЗАВЕРШИТИ ТИЖДЕНЬ?" : "ЛЯГТИ СПАТИ?";

            if (_confirmBtnLabel != null)
                _confirmBtnLabel.text = isFriday ? "Завершити тиждень" : "Так, лягти спати";

            if (_bodyText != null)
            {
                string timeLine = dayTime != null ? $"Зараз: <b>{dayTime.FormattedDayAndTime}</b>" : "";
                string sleepLine = isFriday
                    ? "Сон завершить п'ятницю та підіб'є підсумки всього тижня."
                    : $"Сон відновить <b>+{restore}% Енергії</b> та переведе до наступного дня.";

                string trashLine = trash > threshold
                    ? $"\n\n<color=#FF6B57><b>УВАГА!</b> Треш на поверсі {Mathf.RoundToInt(trash)}% (&gt; {Mathf.RoundToInt(threshold)}%) — ви отримаєте заочну ДОГАНУ!</color>"
                    : "\n\n<color=#8ED09A>Треш у нормі — обхід комендантші буде пройдено спокійно.</color>";

                _bodyText.text = $"{timeLine}\n{sleepLine}{trashLine}";
                string roomViolation = _komendant?.GetPendingRoom104Violation();
                if (roomViolation != null)
                    _bodyText.text += $"\n\n<color=#FF6B57>{roomViolation}. Приберіть кімнату перед сном або дочекайтеся огляду.</color>";
            }
        }

        private void EnsureDialogUi()
        {
            if (_dialogCanvasGo != null) return;

            TMP_FontAsset font = FindProjectFont();

            _dialogCanvasGo = new GameObject("BedSleepConfirmCanvas");
            var canvas = _dialogCanvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 125;

            var scaler = _dialogCanvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            _dialogCanvasGo.AddComponent<GraphicRaycaster>();

            // Dimmed backdrop
            var backdrop = new GameObject("Backdrop");
            backdrop.transform.SetParent(_dialogCanvasGo.transform, false);
            var bdRect = backdrop.AddComponent<RectTransform>();
            bdRect.anchorMin = Vector2.zero;
            bdRect.anchorMax = Vector2.one;
            bdRect.offsetMin = Vector2.zero;
            bdRect.offsetMax = Vector2.zero;
            var bdImg = backdrop.AddComponent<Image>();
            bdImg.color = BackdropColor;

            // Card container
            var card = new GameObject("Card");
            card.transform.SetParent(backdrop.transform, false);
            var cardRect = card.AddComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(0.5f, 0.5f);
            cardRect.anchorMax = new Vector2(0.5f, 0.5f);
            cardRect.sizeDelta = new Vector2(620f, 340f);
            cardRect.anchoredPosition = Vector2.zero;
            var cardImg = card.AddComponent<Image>();
            cardImg.color = CardBg;

            var outline = card.AddComponent<Outline>();
            outline.effectColor = new Color(AccentWarm.r, AccentWarm.g, AccentWarm.b, 0.65f);
            outline.effectDistance = new Vector2(2f, -2f);

            // Top accent strip
            var topBar = new GameObject("TopAccent");
            topBar.transform.SetParent(card.transform, false);
            var tbRect = topBar.AddComponent<RectTransform>();
            tbRect.anchorMin = new Vector2(0f, 1f);
            tbRect.anchorMax = new Vector2(1f, 1f);
            tbRect.pivot = new Vector2(0.5f, 1f);
            tbRect.sizeDelta = new Vector2(0f, 6f);
            tbRect.anchoredPosition = Vector2.zero;
            topBar.AddComponent<Image>().color = AccentWarm;

            // Layout inside card
            var content = new GameObject("Content");
            content.transform.SetParent(card.transform, false);
            var cRect = content.AddComponent<RectTransform>();
            cRect.anchorMin = Vector2.zero;
            cRect.anchorMax = Vector2.one;
            cRect.offsetMin = new Vector2(32f, 24f);
            cRect.offsetMax = new Vector2(-32f, -28f);

            var vlg = content.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 16f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            // Title
            _titleText = CreateLabel(content.transform, "Title", "ЛЯГТИ СПАТИ?", 30f, FontStyles.Bold, AccentWarm, TextAlignmentOptions.Center, font);
            _titleText.gameObject.AddComponent<LayoutElement>().preferredHeight = 40f;

            // Body
            _bodyText = CreateLabel(content.transform, "Body", "", 20f, FontStyles.Normal, new Color(0.92f, 0.94f, 0.92f, 1f), TextAlignmentOptions.Center, font);
            _bodyText.textWrappingMode = TextWrappingModes.Normal;
            var bodyLe = _bodyText.gameObject.AddComponent<LayoutElement>();
            bodyLe.flexibleHeight = 1f;
            bodyLe.minHeight = 110f;

            // Hint line
            var hint = CreateLabel(content.transform, "Hint", "[Enter] Підтвердити  •  [Esc] Скасувати", 15f, FontStyles.Normal, new Color(0.66f, 0.70f, 0.68f, 1f), TextAlignmentOptions.Center, font);
            hint.gameObject.AddComponent<LayoutElement>().preferredHeight = 22f;

            // Button row
            var btnRow = new GameObject("Buttons");
            btnRow.transform.SetParent(content.transform, false);
            var hlg = btnRow.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 18f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;
            btnRow.AddComponent<LayoutElement>().preferredHeight = 56f;

            _confirmBtnLabel = CreateActionButton(btnRow.transform, "ConfirmBtn", "Так, лягти спати", ConfirmNormal, ConfirmHover, font, ConfirmSleep);
            CreateActionButton(btnRow.transform, "CancelBtn", "Скасувати", CancelNormal, CancelHover, font, CloseConfirm);
        }

        private static TextMeshProUGUI CreateLabel(
            Transform parent, string name, string text, float size, FontStyles style,
            Color color, TextAlignmentOptions align, TMP_FontAsset font)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tmp = go.AddComponent<TextMeshProUGUI>();
            if (font != null) tmp.font = font;
            tmp.text = text;
            tmp.fontSize = size;
            tmp.fontStyle = style;
            tmp.color = color;
            tmp.alignment = align;
            return tmp;
        }

        private static TextMeshProUGUI CreateActionButton(
            Transform parent, string name, string label, Color normal, Color hover,
            TMP_FontAsset font, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var img = go.AddComponent<Image>();
            img.color = normal;

            var btn = go.AddComponent<Button>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(
                hover.r / Mathf.Max(0.01f, normal.r),
                hover.g / Mathf.Max(0.01f, normal.g),
                hover.b / Mathf.Max(0.01f, normal.b),
                1f);
            colors.pressedColor = new Color(0.85f, 0.85f, 0.85f, 1f);
            colors.selectedColor = colors.highlightedColor;
            btn.colors = colors;
            btn.onClick.AddListener(onClick);

            var lbl = CreateLabel(go.transform, "Label", label, 21f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center, font);
            var r = lbl.rectTransform;
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = Vector2.zero;
            r.offsetMax = Vector2.zero;
            return lbl;
        }

        private static TMP_FontAsset FindProjectFont()
        {
            var existing = FindObjectsByType<TextMeshProUGUI>();
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] != null && existing[i].font != null)
                    return existing[i].font;
            }
            return TMP_Settings.defaultFontAsset;
        }
    }
}
