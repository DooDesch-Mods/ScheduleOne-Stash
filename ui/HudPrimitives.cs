using UnityEngine;
using UnityEngine.UI;
using S1API.UI;

namespace DooDesch.UI
{
    /// <summary>
    /// Gamemode-agnostic building blocks for an in-world HUD canvas (ScreenSpaceOverlay), shared across mods. These
    /// are the primitives DooDesch.UI's menu <see cref="Components"/> layer does not cover: a font-safe label, a
    /// rounded pill panel, a hairline outline, and two anchoring helpers. Everything is DISPLAY-ONLY - raycastTarget
    /// is always off so a HUD can never intercept a click or a worldspace phone. Labels go through
    /// <see cref="UIFactory.Text"/> so the Arial font is always assigned (a bare Text renders invisible in IL2CPP).
    /// </summary>
    public static class HudPrimitives
    {
        /// <summary>A HUD label (Arial font, raycast off, overflow both axes). Caller anchors the rect via Place/Stretch.</summary>
        public static Text Label(Transform parent, string name, int size, Color color,
            TextAnchor anchor = TextAnchor.MiddleCenter, FontStyle style = FontStyle.Normal)
        {
            var t = UIFactory.Text(name, "", parent, size, anchor, style);
            t.color = color;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        /// <summary>A rounded, opaque panel (raycast off). Returns the GameObject; caller sets its RectTransform.</summary>
        public static GameObject Pill(Transform parent, string name, Color color)
        {
            var go = UIFactory.Panel(name, parent, color);
            var img = go.GetComponent<Image>();
            img.sprite = Theme.RoundedSprite();
            img.type = Image.Type.Sliced;
            img.raycastTarget = false;
            return go;
        }

        /// <summary>A hairline outline on a panel (reads on any surface), like the phone header's border.</summary>
        public static void Outline(GameObject go, Color color)
        {
            var o = go.AddComponent<UnityEngine.UI.Outline>();
            o.effectColor = color;
            o.effectDistance = new Vector2(1f, -1f);
            o.useGraphicAlpha = false;
        }

        /// <summary>Anchor + pivot a rect to a single screen point (ax,ay in 0..1) at pixel offset (x,y) and size (w,h).</summary>
        public static void Place(Component c, float ax, float ay, float x, float y, float w, float h)
        {
            var rt = c is RectTransform r ? r : c.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(ax, ay); rt.anchorMax = new Vector2(ax, ay); rt.pivot = new Vector2(ax, ay);
            rt.anchoredPosition = new Vector2(x, y); rt.sizeDelta = new Vector2(w, h);
        }

        /// <summary>GameObject overload of <see cref="Place(Component,float,float,float,float,float,float)"/>.</summary>
        public static void Place(GameObject go, float ax, float ay, float x, float y, float w, float h)
            => Place(go.GetComponent<RectTransform>(), ax, ay, x, y, w, h);

        /// <summary>Stretch a rect to fill its parent with the given inset (left,top,right,bottom).</summary>
        public static void Stretch(RectTransform rt, float l, float t, float r, float b)
        {
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = new Vector2(l, b); rt.offsetMax = new Vector2(-r, -t);
        }
    }

    /// <summary>A centered, punchy feedback flash (e.g. CATCH!/HIT!/STUN!): scales in then fades out. Generic HUD
    /// feedback with no gamemode semantics - the caller drives it via Trigger/Tick. Animation runs on unscaled time
    /// so a time-frozen scene still plays it.</summary>
    public sealed class FlashLabel
    {
        private const float Dur = 1.2f;
        private const float ScaleIn = 0.18f;
        private const float FadeOut = 0.4f;

        private readonly GameObject _root;
        private readonly Text _text;
        private readonly CanvasGroup _cg;
        private float _start;
        private string _lastText;
        private Color _lastColor;

        public GameObject Root => _root;

        public FlashLabel(Transform parent, int size)
        {
            _text = HudPrimitives.Label(parent, "hud_flash", size, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            _root = _text.gameObject;
            _cg = _root.AddComponent<CanvasGroup>();
            _cg.blocksRaycasts = false; _cg.interactable = false;
            _root.SetActive(false);
        }

        /// <summary>(Re)start the flash with this text+color, now = Time.unscaledTime.</summary>
        public void Trigger(string text, Color color, float now)
        {
            if (text != _lastText) { _lastText = text; _text.text = text; }
            if (color != _lastColor) { _lastColor = color; _text.color = color; }
            _start = now;
            if (!_root.activeSelf) _root.SetActive(true);
        }

        /// <summary>Advance the animation; auto-hides when the window elapses.</summary>
        public void Tick(float now)
        {
            if (!_root.activeSelf) return;
            float age = now - _start;
            if (age >= Dur) { _root.SetActive(false); return; }
            float scale = age < ScaleIn ? Mathf.Lerp(1.4f, 1f, age / ScaleIn) : 1f;
            _root.transform.localScale = new Vector3(scale, scale, 1f);
            float remain = Dur - age;
            _cg.alpha = remain < FadeOut ? Mathf.Clamp01(remain / FadeOut) : 1f;
        }
    }
}
