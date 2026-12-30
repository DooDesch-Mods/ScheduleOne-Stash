using System.Collections.Generic;
using S1API.UI;
using UnityEngine;
using UnityEngine.UI;

namespace DooDesch.UI
{
    /// <summary>Severity used by <see cref="Banner"/> and <see cref="Toast"/> to pick semantic colors.</summary>
    public enum Severity { Info, Success, Warning, Danger }

    /// <summary>
    /// Shared, reusable UI components built on S1API's <see cref="UIFactory"/>. Phase 1 ships the two that remove the
    /// worst "unfinished" tells of the old UI: semantic <see cref="Banner"/> rows (replacing ASCII [x]/[!]/[i]) and a
    /// transient <see cref="Toast"/> stack (replacing the tiny, easily-missed status line). More components graduate
    /// here as the mods adopt them.
    /// </summary>
    public static class Components
    {
        public static void SeverityColors(Severity s, out Color bar, out Color text, out Color bg)
        {
            switch (s)
            {
                case Severity.Success: bar = Theme.Success; text = Theme.SuccessText; bg = Theme.SuccessSubtle; break;
                case Severity.Warning: bar = Theme.Warning; text = Theme.WarningText; bg = Theme.WarningSubtle; break;
                case Severity.Danger: bar = Theme.Danger; text = Theme.DangerText; bg = Theme.DangerSubtle; break;
                default: bar = Theme.Info; text = Theme.InfoText; bg = Theme.InfoSubtle; break;
            }
        }

        /// <summary>A thin hairline divider (1px) - use inside layouts to separate clusters.</summary>
        public static GameObject Divider(Transform parent)
        {
            var go = UIFactory.Panel("Divider", parent, Theme.Hairline);
            var img = go.GetComponent<Image>(); if (img != null) img.raycastTarget = false;
            return go;
        }

        /// <summary>
        /// A semantic banner row: rounded subtle fill, a colored left bar and colored text. Anchored top-stretch at
        /// <paramref name="y"/> within its parent; returns the next y to stack below it. Replaces the old ASCII chips.
        /// </summary>
        public static float Banner(Transform parent, Severity sev, string text, float y, float height = 30f, float gap = 6f, float inset = 16f)
        {
            SeverityColors(sev, out Color bar, out Color txt, out Color bg);

            var panel = UIFactory.Panel("banner", parent, bg);
            var img = panel.GetComponent<Image>();
            if (img != null) { img.sprite = Theme.RoundedSprite(); img.type = Image.Type.Sliced; img.raycastTarget = false; }
            var rt = panel.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
            rt.offsetMin = new Vector2(inset, y - height); rt.offsetMax = new Vector2(-inset, y);   // offsets only - keeps the inset

            var barGO = UIFactory.Panel("bar", panel.transform, bar);
            var bimg = barGO.GetComponent<Image>(); if (bimg != null) bimg.raycastTarget = false;
            var brt = barGO.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0, 0); brt.anchorMax = new Vector2(0, 1); brt.pivot = new Vector2(0, 0.5f);
            brt.offsetMin = new Vector2(0, 4); brt.offsetMax = new Vector2(3, -4);

            var label = UIFactory.Text("t", text, panel.transform, Theme.Body, TextAnchor.MiddleLeft);
            label.color = txt; label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
            var lrt = label.rectTransform;
            lrt.anchorMin = new Vector2(0, 0); lrt.anchorMax = new Vector2(1, 1);
            lrt.offsetMin = new Vector2(12, 0); lrt.offsetMax = new Vector2(-8, 0);

            return y - (height + gap);
        }

        /// <summary>
        /// A segmented control: a row (or column) of equal-size buttons where one is "active" (accent). The caller
        /// positions the returned container; <paramref name="buttons"/> is handed back so a host can recolor the
        /// active segment in place via <see cref="SetSegmentedActive"/> without a full rebuild.
        /// </summary>
        public static GameObject Segmented(Transform parent, string[] labels, int active, System.Action<int> onSelect, out Button[] buttons, bool vertical = false, float spacing = 6f, Texture2D[] icons = null)
        {
            var go = new GameObject("segmented"); go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            if (vertical)
            {
                var v = go.AddComponent<VerticalLayoutGroup>();
                v.spacing = spacing; v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = true;
            }
            else
            {
                var h = go.AddComponent<HorizontalLayoutGroup>();
                h.spacing = spacing; h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandWidth = true; h.childForceExpandHeight = true;
            }
            var btns = new Button[labels.Length];   // local copy: an out param cannot be captured in the click lambda
            for (int i = 0; i < labels.Length; i++)
            {
                int idx = i;
                Texture2D icon = icons != null && i < icons.Length ? icons[i] : null;
                var (b, btn, txt) = UIFactory.ButtonWithLabel("seg_" + i, icon != null ? "" : labels[i], go.transform, i == active ? Theme.Accent : Theme.Button, 0, 0);
                var le = b.AddComponent<LayoutElement>(); le.flexibleWidth = 1; le.flexibleHeight = 1; le.minHeight = 28;
                if (txt != null) txt.fontSize = Theme.Label;
                if (icon != null) AddCenterIcon(b.transform, icon, 20f);
                // Recolor the active segment in place on click, then notify - without this the highlight never moves.
                btn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => { SetSegmentedActive(btns, idx); onSelect?.Invoke(idx); }));
                btns[i] = btn;
            }
            buttons = btns;
            return go;
        }

        /// <summary>Add a centered icon Image (on top of a button graphic). Not raycast/tinted, so it stays crisp.</summary>
        public static void AddCenterIcon(Transform parent, Texture2D tex, float size)
        {
            if (tex == null) return;
            var ic = new GameObject("icon"); ic.transform.SetParent(parent, false);
            var rt = ic.AddComponent<RectTransform>(); rt.anchorMin = new Vector2(0.5f, 0.5f); rt.anchorMax = new Vector2(0.5f, 0.5f); rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(size, size); rt.anchoredPosition = Vector2.zero;
            var img = ic.AddComponent<Image>(); img.sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
            img.preserveAspect = true; img.raycastTarget = false;
        }

        /// <summary>
        /// A modal confirm dialog (dimmed scrim + centered card, Cancel / destructive Confirm). Lives on the given
        /// canvas root so it floats above the current screen. Replaces hidden two-step "click again to confirm" deletes.
        /// </summary>
        public static void ConfirmDialog(Transform canvasRoot, string title, string message, string confirmLabel, System.Action onConfirm)
        {
            if (canvasRoot == null) return;
            var scrim = UIFactory.Panel("DD_ConfirmScrim", canvasRoot, new Color(0f, 0f, 0f, 0.6f), fullAnchor: true);
            scrim.transform.SetAsLastSibling();

            void Close() { UnityEngine.Object.Destroy(scrim); }

            // A transparent catcher BEHIND the card closes on outside-click; clicks on the card don't bubble to it
            // (the card is a sibling above the catcher, not a child of it), so the dialog only closes outside the card.
            var catcher = UIFactory.Panel("catcher", scrim.transform, new Color(0f, 0f, 0f, 0.01f), fullAnchor: true);
            var cbtn = catcher.AddComponent<Button>(); cbtn.targetGraphic = catcher.GetComponent<Image>();
            cbtn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => Close()));

            var card = UIFactory.Panel("card", scrim.transform, Theme.BgElevated);
            var cimg = card.GetComponent<Image>(); if (cimg != null) { cimg.sprite = Theme.RoundedSprite(); cimg.type = Image.Type.Sliced; }
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 0.5f); crt.anchorMax = new Vector2(0.5f, 0.5f); crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(440, 190);
            var ol = card.AddComponent<Outline>(); ol.effectColor = Theme.HairlineStrong; ol.effectDistance = new Vector2(1, -1);

            var t = UIFactory.Text("title", title, card.transform, Theme.H3, TextAnchor.UpperLeft, FontStyle.Bold);
            t.color = Theme.TextPrimary; t.raycastTarget = false;
            var trt = t.rectTransform; trt.anchorMin = new Vector2(0, 1); trt.anchorMax = new Vector2(1, 1); trt.pivot = new Vector2(0.5f, 1);
            trt.offsetMin = new Vector2(20, -52); trt.offsetMax = new Vector2(-20, -18);

            var m = UIFactory.Text("msg", message, card.transform, Theme.Body, TextAnchor.UpperLeft);
            m.color = Theme.TextMuted; m.raycastTarget = false;
            var mrt = m.rectTransform; mrt.anchorMin = new Vector2(0, 1); mrt.anchorMax = new Vector2(1, 1); mrt.pivot = new Vector2(0.5f, 1);
            mrt.offsetMin = new Vector2(20, -120); mrt.offsetMax = new Vector2(-20, -58);

            var (cancelGO, cancelBtn, _) = UIFactory.ButtonWithLabel("Cancel", "Cancel", card.transform, Theme.Button, 140, 40);
            var cart = cancelGO.GetComponent<RectTransform>();
            cart.anchorMin = new Vector2(0, 0); cart.anchorMax = new Vector2(0, 0); cart.pivot = new Vector2(0, 0);
            cart.anchoredPosition = new Vector2(20, 18); cart.sizeDelta = new Vector2(140, 40);
            cancelBtn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => Close()));

            var (okGO, okBtn, _2) = UIFactory.ButtonWithLabel("Confirm", confirmLabel, card.transform, Theme.Danger, 180, 40);
            var okrt = okGO.GetComponent<RectTransform>();
            okrt.anchorMin = new Vector2(1, 0); okrt.anchorMax = new Vector2(1, 0); okrt.pivot = new Vector2(1, 0);
            okrt.anchoredPosition = new Vector2(-20, 18); okrt.sizeDelta = new Vector2(180, 40);
            okBtn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => { Close(); onConfirm?.Invoke(); }));

            Interactions.PolishButtons(card.transform);
        }

        /// <summary>
        /// A modal message the reader acknowledges: dimmed scrim + centered card + a single button. No Cancel,
        /// because there is nothing to cancel - the thing being reported has already happened, and offering a
        /// second option invites the reader to look for a difference between the two that does not exist.
        ///
        /// Use it to report an outcome. For a decision, use <see cref="ConfirmDialog"/> or <see cref="ChoiceDialog"/>.
        /// </summary>
        public static void AlertDialog(Transform canvasRoot, string title, string message,
            string buttonLabel = "OK", System.Action onDismiss = null)
        {
            if (canvasRoot == null) return;
            var scrim = UIFactory.Panel("DD_AlertScrim", canvasRoot, new Color(0f, 0f, 0f, 0.6f), fullAnchor: true);
            scrim.transform.SetAsLastSibling();

            void Close() { UnityEngine.Object.Destroy(scrim); onDismiss?.Invoke(); }

            // Outside-click dismisses too - the message is read, not decided on, so every way out is the same way.
            var catcher = UIFactory.Panel("catcher", scrim.transform, new Color(0f, 0f, 0f, 0.01f), fullAnchor: true);
            var cbtn = catcher.AddComponent<Button>(); cbtn.targetGraphic = catcher.GetComponent<Image>();
            cbtn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => Close()));

            var card = UIFactory.Panel("card", scrim.transform, Theme.BgElevated);
            var cimg = card.GetComponent<Image>(); if (cimg != null) { cimg.sprite = Theme.RoundedSprite(); cimg.type = Image.Type.Sliced; }
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 0.5f); crt.anchorMax = new Vector2(0.5f, 0.5f); crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(460, 210);
            var ol = card.AddComponent<Outline>(); ol.effectColor = Theme.HairlineStrong; ol.effectDistance = new Vector2(1, -1);

            var t = UIFactory.Text("title", title, card.transform, Theme.H3, TextAnchor.UpperLeft, FontStyle.Bold);
            t.color = Theme.TextPrimary; t.raycastTarget = false;
            var trt = t.rectTransform; trt.anchorMin = new Vector2(0, 1); trt.anchorMax = new Vector2(1, 1); trt.pivot = new Vector2(0.5f, 1);
            trt.offsetMin = new Vector2(20, -52); trt.offsetMax = new Vector2(-20, -18);

            var m = UIFactory.Text("msg", message, card.transform, Theme.Body, TextAnchor.UpperLeft);
            m.color = Theme.TextMuted; m.raycastTarget = false;
            var mrt = m.rectTransform; mrt.anchorMin = new Vector2(0, 1); mrt.anchorMax = new Vector2(1, 1); mrt.pivot = new Vector2(0.5f, 1);
            mrt.offsetMin = new Vector2(20, -150); mrt.offsetMax = new Vector2(-20, -58);

            // Centred, because it is the only thing to press - a lone button hugging one corner reads as if its
            // partner failed to draw.
            var (okGO, okBtn, _) = UIFactory.ButtonWithLabel("Dismiss", buttonLabel, card.transform, Theme.Button, 180, 40);
            var okrt = okGO.GetComponent<RectTransform>();
            okrt.anchorMin = new Vector2(0.5f, 0); okrt.anchorMax = new Vector2(0.5f, 0); okrt.pivot = new Vector2(0.5f, 0);
            okrt.anchoredPosition = new Vector2(0, 18); okrt.sizeDelta = new Vector2(180, 40);
            okBtn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => Close()));

            Interactions.PolishButtons(card.transform);
        }

        /// <summary>
        /// A modal decision dialog for choices that need MORE than one confirm action (e.g. "remove all dependents"
        /// vs "remove only this one"): dimmed scrim + centered card with a title, a message, an optional item list
        /// (scrolls beyond 7 entries) and one stacked full-width button per choice, then Cancel. Any choice closes
        /// the dialog before its action runs; Cancel and outside-click just close.
        /// </summary>
        public static void ChoiceDialog(Transform canvasRoot, string title, string message,
            System.Collections.Generic.IReadOnlyList<string> items,
            params (string Label, Color Color, System.Action OnClick)[] choices)
        {
            if (canvasRoot == null) return;
            var scrim = UIFactory.Panel("DD_ChoiceScrim", canvasRoot, new Color(0f, 0f, 0f, 0.6f), fullAnchor: true);
            scrim.transform.SetAsLastSibling();

            void Close() { UnityEngine.Object.Destroy(scrim); }

            var catcher = UIFactory.Panel("catcher", scrim.transform, new Color(0f, 0f, 0f, 0.01f), fullAnchor: true);
            var cbtn = catcher.AddComponent<Button>(); cbtn.targetGraphic = catcher.GetComponent<Image>();
            cbtn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => Close()));

            int itemCount = items != null ? items.Count : 0;
            float listH = itemCount > 0 ? Mathf.Min(itemCount, 7) * 24f + 12f : 0f;
            int buttonCount = (choices != null ? choices.Length : 0) + 1;   // + Cancel
            float buttonsTop = 108f + (listH > 0f ? listH + 10f : 0f);
            float cardH = buttonsTop + buttonCount * 46f + 12f;

            var card = UIFactory.Panel("card", scrim.transform, Theme.BgElevated);
            var cimg = card.GetComponent<Image>(); if (cimg != null) { cimg.sprite = Theme.RoundedSprite(); cimg.type = Image.Type.Sliced; }
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 0.5f); crt.anchorMax = new Vector2(0.5f, 0.5f); crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(480, cardH);
            var ol = card.AddComponent<Outline>(); ol.effectColor = Theme.HairlineStrong; ol.effectDistance = new Vector2(1, -1);

            var t = UIFactory.Text("title", title, card.transform, Theme.H3, TextAnchor.UpperLeft, FontStyle.Bold);
            t.color = Theme.TextPrimary; t.raycastTarget = false;
            var trt = t.rectTransform; trt.anchorMin = new Vector2(0, 1); trt.anchorMax = new Vector2(1, 1); trt.pivot = new Vector2(0.5f, 1);
            trt.offsetMin = new Vector2(20, -52); trt.offsetMax = new Vector2(-20, -18);

            var m = UIFactory.Text("msg", message, card.transform, Theme.Body, TextAnchor.UpperLeft);
            m.color = Theme.TextMuted; m.raycastTarget = false;
            var mrt = m.rectTransform; mrt.anchorMin = new Vector2(0, 1); mrt.anchorMax = new Vector2(1, 1); mrt.pivot = new Vector2(0.5f, 1);
            mrt.offsetMin = new Vector2(20, -100); mrt.offsetMax = new Vector2(-20, -56);

            if (listH > 0f)
            {
                var listArea = UIFactory.Panel("items", card.transform, Theme.SurfaceInput);
                var limg = listArea.GetComponent<Image>(); if (limg != null) { limg.sprite = Theme.RoundedSprite(); limg.type = Image.Type.Sliced; }
                var lrt = listArea.GetComponent<RectTransform>();
                lrt.anchorMin = new Vector2(0, 1); lrt.anchorMax = new Vector2(1, 1); lrt.pivot = new Vector2(0.5f, 1);
                lrt.offsetMin = new Vector2(20, -(108f + listH)); lrt.offsetMax = new Vector2(-20, -108);

                var content = ScrollList(listArea.transform, out _, 0f);
                for (int i = 0; i < itemCount; i++)
                {
                    var row = UIFactory.Panel("item", content, Theme.Clear);
                    var rle = row.AddComponent<LayoutElement>(); rle.minHeight = 24f; rle.preferredHeight = 24f; rle.flexibleWidth = 1;
                    var it = UIFactory.Text("text", items[i], row.transform, Theme.Body, TextAnchor.MiddleLeft);
                    it.color = Theme.TextPrimary; it.raycastTarget = false;
                    var irt = it.rectTransform; irt.anchorMin = Vector2.zero; irt.anchorMax = Vector2.one;
                    irt.offsetMin = new Vector2(10, 0); irt.offsetMax = new Vector2(-10, 0);
                }
            }

            float y = buttonsTop;
            if (choices != null)
                foreach (var choice in choices)
                {
                    var c = choice;
                    var (go, btn, _) = UIFactory.ButtonWithLabel(c.Label, c.Label, card.transform, c.Color, 440, 40);
                    var rt = go.GetComponent<RectTransform>();
                    rt.anchorMin = new Vector2(0, 1); rt.anchorMax = new Vector2(1, 1); rt.pivot = new Vector2(0.5f, 1);
                    rt.offsetMin = new Vector2(20, -(y + 40f)); rt.offsetMax = new Vector2(-20, -y);
                    btn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => { Close(); c.OnClick?.Invoke(); }));
                    y += 46f;
                }

            var (cGO, cancelBtn, _c) = UIFactory.ButtonWithLabel("Cancel", "Cancel", card.transform, Theme.Button, 440, 40);
            var cancelRt = cGO.GetComponent<RectTransform>();
            cancelRt.anchorMin = new Vector2(0, 1); cancelRt.anchorMax = new Vector2(1, 1); cancelRt.pivot = new Vector2(0.5f, 1);
            cancelRt.offsetMin = new Vector2(20, -(y + 40f)); cancelRt.offsetMax = new Vector2(-20, -y);
            cancelBtn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => Close()));

            Interactions.PolishButtons(card.transform);
        }

        /// <summary>
        /// A determinate progress bar: a rounded track with an accent fill whose width is set via
        /// <see cref="SetProgressBar"/> (0..1). The caller positions/sizes the returned GameObject; recolor the
        /// fill (e.g. Success/Danger) through the out parameter for terminal states.
        /// </summary>
        public static GameObject ProgressBar(Transform parent, out Image fill, float height = 8f)
        {
            var track = UIFactory.Panel("DD_Progress", parent, Theme.AccentSubtle);
            var timg = track.GetComponent<Image>(); if (timg != null) { timg.sprite = Theme.RoundedSprite(); timg.type = Image.Type.Sliced; }
            var trt = track.GetComponent<RectTransform>(); trt.sizeDelta = new Vector2(trt.sizeDelta.x, height);

            var f = UIFactory.Panel("fill", track.transform, Theme.Accent);
            fill = f.GetComponent<Image>();
            if (fill != null) { fill.sprite = Theme.RoundedSprite(); fill.type = Image.Type.Sliced; }
            var frt = f.GetComponent<RectTransform>();
            frt.anchorMin = Vector2.zero; frt.anchorMax = new Vector2(0f, 1f);
            frt.offsetMin = Vector2.zero; frt.offsetMax = Vector2.zero;
            return track;
        }

        /// <summary>Set a <see cref="ProgressBar"/>'s fill to a 0..1 fraction.</summary>
        public static void SetProgressBar(Image fill, float fraction01)
        {
            if (fill == null) return;
            var rt = fill.rectTransform;
            rt.anchorMax = new Vector2(Mathf.Clamp01(fraction01), 1f);
        }

        /// <summary>
        /// A modal countdown dialog: dimmed scrim + centered card with a title, a message, a live countdown line
        /// (the caller updates <paramref name="countdownLabel"/> from its own tick), and Cancel / Confirm buttons
        /// wired to the given actions. It does NOT close itself - the caller owns the returned scrim so it can tick
        /// the countdown and destroy the scrim on Confirm / Cancel / timeout. There is no outside-click catcher (a
        /// deliberate prompt; use Cancel). Returns the scrim GameObject, or null if there is no canvas root.
        /// </summary>
        public static GameObject CountdownDialog(Transform canvasRoot, string title, string message, string confirmLabel,
            string cancelLabel, System.Action onConfirm, System.Action onCancel, out Text countdownLabel,
            System.Action onDismiss = null)
        {
            countdownLabel = null;
            if (canvasRoot == null) return null;
            var scrim = UIFactory.Panel("DD_CountdownScrim", canvasRoot, new Color(0f, 0f, 0f, 0.6f), fullAnchor: true);
            scrim.transform.SetAsLastSibling();

            // Being the last sibling stopped meaning "in front" in game 0.4.6f11: menu screens are
            // detached from their parent and re-attached when they open (MenuScreen.Close ->
            // State.RemoveFromDefaultParent) rather than toggled in place, so a screen that opens
            // after this dialog lands on top of it. Sorting explicitly survives that.
            //
            // This settles the order WITHIN the parent canvas only. It cannot help if the dialog was
            // handed the wrong canvas to begin with - picking that is the caller's job, and a caller
            // that needs a guaranteed-visible modal should own a canvas rather than borrow one.
            //
            // The raycaster has to come along: a nested Canvas does not inherit the parent's, and
            // without one the buttons would draw on top and still take no clicks.
            var sortingCanvas = scrim.AddComponent<Canvas>();
            sortingCanvas.overrideSorting = true;
            sortingCanvas.sortingOrder = 30000;
            scrim.AddComponent<GraphicRaycaster>();

            // Opt-in dismiss: a click-outside catcher UNDER the card (so card clicks never dismiss). Off by default,
            // so a forced-decision caller (e.g. the restart countdown) stays a strict two-button modal.
            if (onDismiss != null)
            {
                var catcher = UIFactory.Panel("catcher", scrim.transform, new Color(0f, 0f, 0f, 0.01f), fullAnchor: true);
                var cbtn = catcher.AddComponent<Button>(); cbtn.targetGraphic = catcher.GetComponent<Image>();
                cbtn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => { try { onDismiss(); } catch { } }));
            }

            var card = UIFactory.Panel("card", scrim.transform, Theme.BgElevated);
            var cimg = card.GetComponent<Image>(); if (cimg != null) { cimg.sprite = Theme.RoundedSprite(); cimg.type = Image.Type.Sliced; }
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 0.5f); crt.anchorMax = new Vector2(0.5f, 0.5f); crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(460, 220);
            var ol = card.AddComponent<Outline>(); ol.effectColor = Theme.HairlineStrong; ol.effectDistance = new Vector2(1, -1);

            var t = UIFactory.Text("title", title, card.transform, Theme.H3, TextAnchor.UpperLeft, FontStyle.Bold);
            t.color = Theme.TextPrimary; t.raycastTarget = false;
            var trt = t.rectTransform; trt.anchorMin = new Vector2(0, 1); trt.anchorMax = new Vector2(1, 1); trt.pivot = new Vector2(0.5f, 1);
            trt.offsetMin = new Vector2(20, -52); trt.offsetMax = new Vector2(-20, -18);

            var m = UIFactory.Text("msg", message, card.transform, Theme.Body, TextAnchor.UpperLeft);
            m.color = Theme.TextMuted; m.raycastTarget = false;
            var mrt = m.rectTransform; mrt.anchorMin = new Vector2(0, 1); mrt.anchorMax = new Vector2(1, 1); mrt.pivot = new Vector2(0.5f, 1);
            mrt.offsetMin = new Vector2(20, -116); mrt.offsetMax = new Vector2(-20, -56);

            var cd = UIFactory.Text("countdown", "", card.transform, Theme.Body, TextAnchor.UpperLeft, FontStyle.Bold);
            cd.color = Theme.TextPrimary; cd.raycastTarget = false;
            var cdrt = cd.rectTransform; cdrt.anchorMin = new Vector2(0, 1); cdrt.anchorMax = new Vector2(1, 1); cdrt.pivot = new Vector2(0.5f, 1);
            cdrt.offsetMin = new Vector2(20, -148); cdrt.offsetMax = new Vector2(-20, -118);
            countdownLabel = cd;

            var (cancelGO, cancelBtn, _) = UIFactory.ButtonWithLabel("Cancel", cancelLabel, card.transform, Theme.Button, 140, 40);
            var cart = cancelGO.GetComponent<RectTransform>();
            cart.anchorMin = new Vector2(0, 0); cart.anchorMax = new Vector2(0, 0); cart.pivot = new Vector2(0, 0);
            cart.anchoredPosition = new Vector2(20, 18); cart.sizeDelta = new Vector2(140, 40);
            cancelBtn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => { try { onCancel?.Invoke(); } catch { } }));

            var (okGO, okBtn, _2) = UIFactory.ButtonWithLabel("Confirm", confirmLabel, card.transform, Theme.Accent, 180, 40);
            var okrt = okGO.GetComponent<RectTransform>();
            okrt.anchorMin = new Vector2(1, 0); okrt.anchorMax = new Vector2(1, 0); okrt.pivot = new Vector2(1, 0);
            okrt.anchoredPosition = new Vector2(-20, 18); okrt.sizeDelta = new Vector2(180, 40);
            okBtn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => { try { onConfirm?.Invoke(); } catch { } }));

            if (onDismiss != null)
            {
                var (xGO, xBtn, xTxt) = UIFactory.ButtonWithLabel("Dismiss", "X", card.transform, Theme.Button, 30, 30);
                if (xTxt != null) xTxt.fontSize = 18;
                var xrt = xGO.GetComponent<RectTransform>();
                xrt.anchorMin = xrt.anchorMax = new Vector2(1, 1); xrt.pivot = new Vector2(1, 1);
                xrt.anchoredPosition = new Vector2(-10, -10); xrt.sizeDelta = new Vector2(30, 30);
                xBtn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => { try { onDismiss(); } catch { } }));
                trt.offsetMax = new Vector2(-44, -18);   // keep the (left-aligned) title clear of the X
            }

            Interactions.PolishButtons(card.transform);
            return scrim;
        }

        /// <summary>
        /// A modal text-prompt dialog (dimmed scrim + centered card, a single text field, Cancel / Confirm). The
        /// <paramref name="onConfirm"/> callback receives the entered text and returns null to accept + close, or an
        /// error message to show under the field and keep the dialog open (e.g. a wrong password). Lives on the given
        /// canvas root so it floats above the current screen.
        /// </summary>
        public static void PromptDialog(Transform canvasRoot, string title, string message, string placeholder, string confirmLabel, System.Func<string, string> onConfirm)
        {
            if (canvasRoot == null) return;
            var scrim = UIFactory.Panel("DD_PromptScrim", canvasRoot, new Color(0f, 0f, 0f, 0.6f), fullAnchor: true);
            scrim.transform.SetAsLastSibling();
            void Close() { UnityEngine.Object.Destroy(scrim); }

            var catcher = UIFactory.Panel("catcher", scrim.transform, new Color(0f, 0f, 0f, 0.01f), fullAnchor: true);
            var cbtn = catcher.AddComponent<Button>(); cbtn.targetGraphic = catcher.GetComponent<Image>();
            cbtn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => Close()));

            var card = UIFactory.Panel("card", scrim.transform, Theme.BgElevated);
            var cimg = card.GetComponent<Image>(); if (cimg != null) { cimg.sprite = Theme.RoundedSprite(); cimg.type = Image.Type.Sliced; }
            var crt = card.GetComponent<RectTransform>();
            crt.anchorMin = new Vector2(0.5f, 0.5f); crt.anchorMax = new Vector2(0.5f, 0.5f); crt.pivot = new Vector2(0.5f, 0.5f);
            crt.sizeDelta = new Vector2(460, 250);
            var ol = card.AddComponent<Outline>(); ol.effectColor = Theme.HairlineStrong; ol.effectDistance = new Vector2(1, -1);

            var t = UIFactory.Text("title", title, card.transform, Theme.H3, TextAnchor.UpperLeft, FontStyle.Bold);
            t.color = Theme.TextPrimary; t.raycastTarget = false;
            var trt = t.rectTransform; trt.anchorMin = new Vector2(0, 1); trt.anchorMax = new Vector2(1, 1); trt.pivot = new Vector2(0.5f, 1);
            trt.offsetMin = new Vector2(20, -52); trt.offsetMax = new Vector2(-20, -18);

            var m = UIFactory.Text("msg", message, card.transform, Theme.Body, TextAnchor.UpperLeft);
            m.color = Theme.TextMuted; m.raycastTarget = false;
            m.horizontalOverflow = HorizontalWrapMode.Wrap; m.verticalOverflow = VerticalWrapMode.Truncate;
            var mrt = m.rectTransform; mrt.anchorMin = new Vector2(0, 1); mrt.anchorMax = new Vector2(1, 1); mrt.pivot = new Vector2(0.5f, 1);
            mrt.offsetMin = new Vector2(20, -98); mrt.offsetMax = new Vector2(-20, -58);

            var input = TextInput(card.transform, "", null, placeholder, 64);
            var irt = input.GetComponent<RectTransform>();
            irt.anchorMin = new Vector2(0, 1); irt.anchorMax = new Vector2(1, 1); irt.pivot = new Vector2(0.5f, 1);
            irt.offsetMin = new Vector2(20, -150); irt.offsetMax = new Vector2(-20, -110);

            var err = UIFactory.Text("err", "", card.transform, Theme.Caption, TextAnchor.UpperLeft);
            err.color = Theme.DangerText; err.raycastTarget = false;
            var ert = err.rectTransform; ert.anchorMin = new Vector2(0, 1); ert.anchorMax = new Vector2(1, 1); ert.pivot = new Vector2(0.5f, 1);
            ert.offsetMin = new Vector2(20, -178); ert.offsetMax = new Vector2(-20, -152);

            void Submit()
            {
                string e = onConfirm != null ? onConfirm(input.text) : null;
                if (string.IsNullOrEmpty(e)) Close();
                else { err.text = e; input.ActivateInputField(); }   // a wrong entry is retyped, not clicked into again
            }

            // The field takes the keyboard on open and Enter confirms. Without both, a prompt costs a click into the
            // field before typing and a click on Confirm after it. onSubmit, not onEndEdit: that one also fires when
            // the field merely loses focus.
            input.onSubmit.AddListener((UnityEngine.Events.UnityAction<string>)(_ => Submit()));
            input.ActivateInputField();

            var (cancelGO, cancelBtn, _) = UIFactory.ButtonWithLabel("Cancel", "Cancel", card.transform, Theme.Button, 140, 40);
            var cart = cancelGO.GetComponent<RectTransform>();
            cart.anchorMin = new Vector2(0, 0); cart.anchorMax = new Vector2(0, 0); cart.pivot = new Vector2(0, 0);
            cart.anchoredPosition = new Vector2(20, 18); cart.sizeDelta = new Vector2(140, 40);
            cancelBtn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => Close()));

            var (okGO, okBtn, _2) = UIFactory.ButtonWithLabel("Confirm", confirmLabel, card.transform, Theme.Accent, 180, 40);
            var okrt = okGO.GetComponent<RectTransform>();
            okrt.anchorMin = new Vector2(1, 0); okrt.anchorMax = new Vector2(1, 0); okrt.pivot = new Vector2(1, 0);
            okrt.anchoredPosition = new Vector2(-20, 18); okrt.sizeDelta = new Vector2(180, 40);
            okBtn.onClick.AddListener((UnityEngine.Events.UnityAction)(() => Submit()));

            Interactions.PolishButtons(card.transform);
        }

        /// <summary>Recolor a segmented control's active segment in place (re-applies button states).</summary>
        public static void SetSegmentedActive(Button[] buttons, int active)
        {
            if (buttons == null) return;
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] == null) continue;
                var img = (buttons[i].targetGraphic as Image) ?? buttons[i].GetComponent<Image>();
                if (img == null) continue;
                img.color = i == active ? Theme.Accent : Theme.Button;
                Interactions.ApplyStates(buttons[i]);
            }
        }

        /// <summary>
        /// A code-built uGUI <see cref="UnityEngine.UI.Slider"/> (rounded track + accent fill + handle), horizontal
        /// left-to-right. The caller positions the returned slider's RectTransform and adds a value label next to it.
        /// </summary>
        public static Slider Slider(Transform parent, float min, float max, float value, System.Action<float> onChange, float step = 0f)
        {
            var go = new GameObject("slider"); go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var slider = go.AddComponent<Slider>();

            var bg = new GameObject("Background"); bg.transform.SetParent(go.transform, false);
            var bgRT = bg.AddComponent<RectTransform>();
            bgRT.anchorMin = new Vector2(0, 0.5f); bgRT.anchorMax = new Vector2(1, 0.5f); bgRT.sizeDelta = new Vector2(0, 6); bgRT.anchoredPosition = Vector2.zero;
            // Track uses AccentSubtle (not the near-black SurfaceInput, which is almost invisible on the dark panel
            // and made each slider read as a different-length accent bar). A clearly visible full-width track makes
            // every slider read as the same control with a moving handle + fill.
            var bgImg = bg.AddComponent<Image>(); bgImg.color = Theme.AccentSubtle; bgImg.sprite = Theme.RoundedSprite(); bgImg.type = Image.Type.Sliced;

            var fillArea = new GameObject("Fill Area"); fillArea.transform.SetParent(go.transform, false);
            var faRT = fillArea.AddComponent<RectTransform>();
            faRT.anchorMin = new Vector2(0, 0.5f); faRT.anchorMax = new Vector2(1, 0.5f); faRT.sizeDelta = new Vector2(-16, 6); faRT.anchoredPosition = Vector2.zero;
            var fill = new GameObject("Fill"); fill.transform.SetParent(fillArea.transform, false);
            var fillRT = fill.AddComponent<RectTransform>();
            fillRT.anchorMin = new Vector2(0, 0); fillRT.anchorMax = new Vector2(1, 1); fillRT.sizeDelta = Vector2.zero;
            var fillImg = fill.AddComponent<Image>(); fillImg.color = Theme.Accent; fillImg.sprite = Theme.RoundedSprite(); fillImg.type = Image.Type.Sliced;

            var hsa = new GameObject("Handle Slide Area"); hsa.transform.SetParent(go.transform, false);
            var hsaRT = hsa.AddComponent<RectTransform>();
            hsaRT.anchorMin = new Vector2(0, 0); hsaRT.anchorMax = new Vector2(1, 1); hsaRT.sizeDelta = new Vector2(-16, 0); hsaRT.anchoredPosition = Vector2.zero;
            var handle = new GameObject("Handle"); handle.transform.SetParent(hsa.transform, false);
            var handleRT = handle.AddComponent<RectTransform>();
            handleRT.sizeDelta = new Vector2(16, 16);
            var handleImg = handle.AddComponent<Image>(); handleImg.color = Theme.AccentBorder; handleImg.sprite = Theme.RoundedSprite(); handleImg.type = Image.Type.Sliced;

            slider.fillRect = fillRT;
            slider.handleRect = handleRT;
            slider.targetGraphic = handleImg;
            slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
            slider.minValue = min; slider.maxValue = max; slider.wholeNumbers = false;
            // Optional snapping: keep slider.value in REAL units but quantise it to `step` (e.g. 5s) as the handle
            // moves, so the control feels stepped without the caller juggling unit conversions.
            System.Func<float, float> snap = v => step > 0f ? Mathf.Clamp(Mathf.Round((v - min) / step) * step + min, min, max) : v;
            slider.value = snap(value);
            bool reentry = false;
            slider.onValueChanged.AddListener((UnityEngine.Events.UnityAction<float>)(v =>
            {
                if (reentry) return;
                float snapped = snap(v);
                if (step > 0f && !Mathf.Approximately(snapped, v)) { reentry = true; slider.value = snapped; reentry = false; }
                onChange?.Invoke(snapped);
            }));
            return slider;
        }

        /// <summary>
        /// A sliding on/off switch (pill track + knob). Backed by a uGUI <see cref="UnityEngine.UI.Toggle"/> with no
        /// built-in graphic; we recolor the track and slide the knob in <c>onValueChanged</c> so it reads in both states.
        /// </summary>
        public static UnityEngine.UI.Toggle Toggle(Transform parent, bool value, System.Action<bool> onChange)
        {
            const float w = 46f, h = 24f, knob = 18f, margin = 3f;
            float onX = (w - knob) * 0.5f - margin, offX = -onX;

            var go = new GameObject("toggle"); go.transform.SetParent(parent, false);
            var rt = go.AddComponent<RectTransform>(); rt.sizeDelta = new Vector2(w, h);
            var track = go.AddComponent<Image>(); track.sprite = Theme.RoundedSprite(); track.type = Image.Type.Sliced;

            var knobGO = new GameObject("knob"); knobGO.transform.SetParent(go.transform, false);
            var krt = knobGO.AddComponent<RectTransform>();
            krt.anchorMin = krt.anchorMax = new Vector2(0.5f, 0.5f); krt.pivot = new Vector2(0.5f, 0.5f);
            krt.sizeDelta = new Vector2(knob, knob);
            var kimg = knobGO.AddComponent<Image>(); kimg.sprite = Theme.RoundedSprite(); kimg.type = Image.Type.Sliced; kimg.color = Theme.TextPrimary; kimg.raycastTarget = false;

            var toggle = go.AddComponent<UnityEngine.UI.Toggle>();
            toggle.transition = Selectable.Transition.None;
            toggle.targetGraphic = track;
            toggle.graphic = null;
            toggle.isOn = value;

            void Render(bool on) { track.color = on ? Theme.Accent : Theme.SurfaceInput; krt.anchoredPosition = new Vector2(on ? onX : offX, 0f); }
            Render(value);
            toggle.onValueChanged.AddListener((UnityEngine.Events.UnityAction<bool>)(on => { Render(on); onChange?.Invoke(on); }));
            return toggle;
        }

        /// <summary>
        /// A single-line text field (dark input surface). Mirrors the proven IL2CPP InputField setup: never attach a
        /// null <c>onEndEdit</c> listener (it NREs at deactivate); <c>onEndEdit</c> fires on blur/Enter, so read
        /// <c>.text</c> at submit if you need the live value.
        /// </summary>
        public static InputField TextInput(Transform parent, string value, System.Action<string> onChange, string placeholder = null, int characterLimit = 0, bool numeric = false)
        {
            var go = new GameObject("input"); go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var img = go.AddComponent<Image>(); img.color = Theme.SurfaceInput; img.sprite = Theme.RoundedSprite(); img.type = Image.Type.Sliced;
            go.AddComponent<RectMask2D>();
            var input = go.AddComponent<InputField>();

            var tgo = new GameObject("Text"); tgo.transform.SetParent(go.transform, false);
            var trt = tgo.AddComponent<RectTransform>(); trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = new Vector2(8, 2); trt.offsetMax = new Vector2(-6, -2);
            var txt = tgo.AddComponent<Text>(); txt.font = Resources.GetBuiltinResource<Font>("Arial.ttf"); txt.fontSize = Theme.Label; txt.color = Theme.TextPrimary;
            txt.alignment = TextAnchor.MiddleLeft; txt.supportRichText = false; txt.horizontalOverflow = HorizontalWrapMode.Overflow;
            input.textComponent = txt;

            if (!string.IsNullOrEmpty(placeholder))
            {
                var pgo = new GameObject("Placeholder"); pgo.transform.SetParent(go.transform, false);
                var prt = pgo.AddComponent<RectTransform>(); prt.anchorMin = Vector2.zero; prt.anchorMax = Vector2.one; prt.offsetMin = new Vector2(8, 2); prt.offsetMax = new Vector2(-6, -2);
                var ptxt = pgo.AddComponent<Text>(); ptxt.font = Resources.GetBuiltinResource<Font>("Arial.ttf"); ptxt.fontSize = Theme.Label; ptxt.color = Theme.TextMuted;
                ptxt.alignment = TextAnchor.MiddleLeft; ptxt.supportRichText = false; ptxt.text = placeholder;
                input.placeholder = ptxt;
            }

            input.lineType = InputField.LineType.SingleLine;
            if (numeric) input.contentType = InputField.ContentType.IntegerNumber;
            if (characterLimit > 0) input.characterLimit = characterLimit;
            input.text = value ?? "";
            if (onChange != null) { try { input.onEndEdit.AddListener((UnityEngine.Events.UnityAction<string>)(s => onChange(s))); } catch { } }
            return input;
        }

        /// <summary>
        /// A labeled form row for a vertical settings layout: a label (+ optional muted hint) and a control slot the
        /// caller fills (Slider/Toggle/Segmented/TextInput). Horizontal (label left, control right) by default, or
        /// <paramref name="stacked"/> (label above, full-width control below) for wider controls.
        /// </summary>
        public static GameObject FormRow(Transform parent, string label, string hint, out Transform controlSlot, bool stacked = false, float height = 50f)
        {
            var row = new GameObject("formRow"); row.transform.SetParent(parent, false);
            row.AddComponent<RectTransform>();
            float rowH = stacked ? height + 42f : height;   // stacked puts the label + hint ABOVE a full-width control
            var le = row.AddComponent<LayoutElement>(); le.minHeight = rowH; le.flexibleWidth = 1;
            // A FIXED preferred height is what made long hints eat their own label: the label block wants label + three
            // wrapped hint lines, the row insisted on 50px, and the vertical group centred the overflow so the label
            // sat above the visible box. Only stacked rows keep a fixed height (their control needs the reserved space);
            // a horizontal row states a FLOOR and lets the wrapped text push it taller.
            if (stacked) le.preferredHeight = rowH;

            if (stacked)
            {
                var v = row.AddComponent<VerticalLayoutGroup>();
                v.spacing = 4; v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false;
                LabelBlock(row.transform, label, hint);
                var slot = new GameObject("control"); slot.transform.SetParent(row.transform, false); slot.AddComponent<RectTransform>();
                // Give the slot a real height (not just a min) so a filled control - e.g. a text field - is tall
                // enough to render its text + caret and be comfortably clickable.
                var sle = slot.AddComponent<LayoutElement>(); sle.minHeight = 34; sle.preferredHeight = 34; sle.flexibleWidth = 1;
                controlSlot = slot.transform;
            }
            else
            {
                var h = row.AddComponent<HorizontalLayoutGroup>();
                h.spacing = 12; h.childControlWidth = true; h.childControlHeight = true; h.childForceExpandHeight = true; h.childForceExpandWidth = false; h.childAlignment = TextAnchor.MiddleLeft;
                var block = LabelBlock(row.transform, label, hint);
                // A fixed 40 / 60 split (label+hint : control) via flexible-width RATIOS with content-independent
                // widths (min = preferred = 0): the layout group then sizes each column purely from its flexible
                // weight, NOT from the label's text length, so every control column still starts at an identical x
                // (the alignment the old fixed-width column guaranteed) while the label gets a generous 40%.
                var ble = block.GetComponent<LayoutElement>();
                ble.minWidth = 0f; ble.preferredWidth = 0f; ble.flexibleWidth = 0.4f;
                var slot = new GameObject("control"); slot.transform.SetParent(row.transform, false); slot.AddComponent<RectTransform>();
                var sle = slot.AddComponent<LayoutElement>(); sle.minWidth = 0f; sle.preferredWidth = 0f; sle.flexibleWidth = 0.6f;
                controlSlot = slot.transform;
            }
            return row;
        }

        /// <summary>A non-interactive section header for a settings list: a bold, uppercased accent title with a
        /// thin divider beneath, used to group rows under labelled categories. Sits in the same scroll content as
        /// the FormRows.</summary>
        public static void SectionHeader(Transform parent, string title)
        {
            var row = new GameObject("section"); row.transform.SetParent(parent, false); row.AddComponent<RectTransform>();
            var le = row.AddComponent<LayoutElement>(); le.minHeight = 30f; le.preferredHeight = 30f; le.flexibleWidth = 1;
            var v = row.AddComponent<VerticalLayoutGroup>();
            v.spacing = 3; v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false; v.childAlignment = TextAnchor.LowerLeft; v.padding = new RectOffset(0, 0, 8, 0);
            var t = UIFactory.Text("title", (title ?? "").ToUpperInvariant(), row.transform, Theme.Caption, TextAnchor.LowerLeft, FontStyle.Bold);
            t.color = Theme.Accent; t.raycastTarget = false;
            var tle = t.gameObject.AddComponent<LayoutElement>(); tle.minHeight = 16f; tle.preferredHeight = 16f;
            var div = new GameObject("divider"); div.transform.SetParent(row.transform, false); div.AddComponent<RectTransform>();
            var dle = div.AddComponent<LayoutElement>(); dle.minHeight = 1f; dle.preferredHeight = 1f; dle.flexibleWidth = 1;
            var dimg = div.AddComponent<Image>(); dimg.color = Theme.AccentSubtle; dimg.raycastTarget = false;
        }

        // A vertical label + optional muted hint block, used by FormRow.
        private static GameObject LabelBlock(Transform parent, string label, string hint)
        {
            var block = new GameObject("label"); block.transform.SetParent(parent, false);
            block.AddComponent<RectTransform>();
            block.AddComponent<LayoutElement>();
            var v = block.AddComponent<VerticalLayoutGroup>();
            v.spacing = 1; v.childControlWidth = true; v.childControlHeight = true; v.childForceExpandWidth = true; v.childForceExpandHeight = false; v.childAlignment = TextAnchor.MiddleLeft;
            var l = UIFactory.Text("l", label ?? "", block.transform, Theme.Label, TextAnchor.MiddleLeft); l.color = Theme.TextPrimary; l.raycastTarget = false;
            l.horizontalOverflow = HorizontalWrapMode.Wrap; l.verticalOverflow = VerticalWrapMode.Truncate;   // wrap inside the fixed label column instead of overflowing into the control
            // The label owns its line unconditionally. Without a reserved height the hint's wrapped lines win the space
            // and the setting shows up as a description with no name - which is what happened to every row whose hint
            // ran past two lines.
            // A MINIMUM only, no preferred height: a label that wraps to two lines still reports its own taller
            // preference, while the floor keeps its first line from being distributed away when space runs short.
            var lle = l.gameObject.AddComponent<LayoutElement>();
            lle.minHeight = 18f; lle.flexibleHeight = 0f;
            if (!string.IsNullOrEmpty(hint))
            {
                var ht = UIFactory.Text("h", hint, block.transform, Theme.Caption, TextAnchor.UpperLeft); ht.color = Theme.TextMuted; ht.raycastTarget = false;
                ht.horizontalOverflow = HorizontalWrapMode.Wrap; ht.verticalOverflow = VerticalWrapMode.Truncate;
                var hle = ht.gameObject.AddComponent<LayoutElement>();
                hle.minHeight = 14f; hle.flexibleHeight = 1f;   // takes whatever the row has left, and grows the row when it needs more
            }
            return block;
        }

        /// <summary>
        /// A vertical scroll list (over S1API's ScrollableVerticalList): returns the content RectTransform (a
        /// VerticalLayoutGroup + ContentSizeFitter) to drop rows into. Give the returned scroll's RectTransform an
        /// explicit size in the parent panel.
        /// </summary>
        /// <summary>Fill a control slot (e.g. a non-stacked <see cref="FormRow"/> slot, which has no child
        /// LayoutGroup): stretch the GameObject's RectTransform across its parent. Callers that only set
        /// <c>LayoutElement.flexibleWidth</c> get an un-stretched control that collapses to the centre - use this
        /// instead so the control fills its slot.</summary>
        public static void FillSlot(GameObject go, float vInset = 0f)
        {
            var rt = go != null ? go.GetComponent<RectTransform>() : null;
            if (rt == null) return;
            rt.anchorMin = new Vector2(0, 0); rt.anchorMax = new Vector2(1, 1);
            rt.offsetMin = new Vector2(0, vInset); rt.offsetMax = new Vector2(0, -vInset);
        }

        /// <summary>ScrollList with a semi-opaque backing painted behind the viewport, so a reading area stays
        /// legible over a busy 3D scene while the surrounding panel keeps its transparent native chrome. Pass e.g.
        /// <see cref="Theme.ScrimPanel"/>. This is an additive overload; the 3-arg version is unchanged.</summary>
        public static RectTransform ScrollList(Transform parent, out ScrollRect scroll, float spacing, Color backing)
        {
            var content = ScrollList(parent, out scroll, spacing);
            try
            {
                var backingGO = UIFactory.Panel("DD_ScrollBacking", parent, backing, fullAnchor: true);
                var bimg = backingGO.GetComponent<Image>();
                if (bimg != null) { bimg.sprite = Theme.RoundedSprite(); bimg.type = Image.Type.Sliced; bimg.raycastTarget = false; }
                // Draw the backing BEHIND the scroll rect (which was created just before it).
                backingGO.transform.SetSiblingIndex(Mathf.Max(0, scroll.transform.GetSiblingIndex()));
            }
            catch { /* backing is cosmetic; never fail the list over it */ }
            return content;
        }

        public static RectTransform ScrollList(Transform parent, out ScrollRect scroll, float spacing = 8f)
        {
            var content = UIFactory.ScrollableVerticalList("DD_Scroll", parent, out scroll);
            scroll.horizontal = false; scroll.movementType = ScrollRect.MovementType.Clamped; scroll.scrollSensitivity = 24f;
            // Make the viewport fill the scroll rect and the content track the viewport width exactly. The raw S1API
            // content otherwise keeps a wider rect than its viewport, so rows overflow and clip on both sides.
            if (scroll.viewport != null)
            {
                var vp = scroll.viewport;
                vp.anchorMin = Vector2.zero; vp.anchorMax = Vector2.one; vp.offsetMin = Vector2.zero; vp.offsetMax = Vector2.zero;
            }
            content.anchorMin = new Vector2(0, 1); content.anchorMax = new Vector2(1, 1); content.pivot = new Vector2(0.5f, 1);
            content.offsetMin = new Vector2(0, content.offsetMin.y); content.offsetMax = new Vector2(0, content.offsetMax.y);
            var vlg = content.GetComponent<VerticalLayoutGroup>();
            if (vlg != null) { vlg.spacing = spacing; vlg.padding = new RectOffset(6, 12, 6, 6); vlg.childForceExpandHeight = false; vlg.childControlWidth = true; vlg.childForceExpandWidth = true; }
            return content;
        }
    }

    /// <summary>
    /// A transient toast stack (bottom-center). Lives on the persistent overlay canvas so it survives screen rebuilds
    /// and stays on top. Auto-dismisses after a few seconds with a short fade; ticked once per frame from the host
    /// mod's update loop (cheap no-op when empty). Replaces the old persistent status line.
    /// </summary>
    public static class Toast
    {
        private const float Ttl = 3.4f;     // seconds visible
        private const float FadeFor = 0.45f; // fade-out tail
        private const float Width = 480f;
        private const float RowH = 40f;
        private const float Gap = 8f;
        private const float BaseY = 96f;     // above the bottom edge

        private class Entry { public GameObject go; public CanvasGroup cg; public float expire; }

        private static Transform _host;
        private static readonly List<Entry> _entries = new List<Entry>();

        /// <summary>Create the toast host under the persistent canvas. Safe to call repeatedly.</summary>
        public static void Init(Transform canvasRoot)
        {
            if (canvasRoot == null) return;
            if (_host != null) return;
            var host = UIFactory.Panel("DD_ToastHost", canvasRoot, Theme.Clear, fullAnchor: true);
            var img = host.GetComponent<Image>(); if (img != null) img.raycastTarget = false;
            host.transform.SetAsLastSibling();
            _host = host.transform;
        }

        public static void Clear()
        {
            _entries.Clear();
            if (_host != null) { UnityEngine.Object.Destroy(_host.gameObject); _host = null; }
        }

        public static void Show(string message, Severity sev = Severity.Info)
        {
            if (_host == null || string.IsNullOrEmpty(message)) return;
            Components.SeverityColors(sev, out Color bar, out Color txt, out _);

            var panel = UIFactory.Panel("toast", _host, Theme.BgElevated);
            var pimg = panel.GetComponent<Image>();
            if (pimg != null) { pimg.sprite = Theme.RoundedSprite(); pimg.type = Image.Type.Sliced; pimg.raycastTarget = false; }
            var prt = panel.GetComponent<RectTransform>();
            prt.anchorMin = new Vector2(0.5f, 0f); prt.anchorMax = new Vector2(0.5f, 0f); prt.pivot = new Vector2(0.5f, 0f);
            prt.sizeDelta = new Vector2(Width, RowH);
            var outline = panel.AddComponent<Outline>(); outline.effectColor = Theme.HairlineStrong; outline.effectDistance = new Vector2(1, -1);

            var barGO = UIFactory.Panel("bar", panel.transform, bar);
            var bimg = barGO.GetComponent<Image>(); if (bimg != null) bimg.raycastTarget = false;
            var brt = barGO.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0, 0); brt.anchorMax = new Vector2(0, 1); brt.pivot = new Vector2(0, 0.5f);
            brt.offsetMin = new Vector2(0, 6); brt.offsetMax = new Vector2(4, -6);

            var label = UIFactory.Text("t", message, panel.transform, Theme.Body, TextAnchor.MiddleLeft);
            label.color = Theme.TextPrimary; label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Wrap; label.verticalOverflow = VerticalWrapMode.Truncate;
            var lrt = label.rectTransform;
            lrt.anchorMin = new Vector2(0, 0); lrt.anchorMax = new Vector2(1, 1);
            lrt.offsetMin = new Vector2(16, 2); lrt.offsetMax = new Vector2(-12, -2);

            var cg = panel.AddComponent<CanvasGroup>();
            _entries.Add(new Entry { go = panel, cg = cg, expire = Time.time + Ttl });
            Reflow();
        }

        /// <summary>Expire and fade toasts; reposition the stack. No-op when empty.</summary>
        public static void Tick()
        {
            if (_entries.Count == 0) return;
            float now = Time.time;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (e.go == null) { _entries.RemoveAt(i); continue; }
                if (now >= e.expire) { UnityEngine.Object.Destroy(e.go); _entries.RemoveAt(i); continue; }
                float left = e.expire - now;
                if (e.cg != null) e.cg.alpha = left < FadeFor ? Mathf.Clamp01(left / FadeFor) : 1f;
            }
            Reflow();
        }

        private static void Reflow()
        {
            float y = BaseY;
            for (int i = 0; i < _entries.Count; i++)
            {
                var rt = _entries[i].go != null ? _entries[i].go.GetComponent<RectTransform>() : null;
                if (rt == null) continue;
                rt.anchoredPosition = new Vector2(0, y);
                y += RowH + Gap;
            }
        }
    }
}
