using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace DooDesch.UI
{
    /// <summary>
    /// Opt-in smooth mouse-wheel scrolling for uGUI <see cref="ScrollRect"/>s. Unity's native wheel handling is an
    /// instant per-notch jump (small steps feel slow, big steps jumpy); this disables it and eases the content toward
    /// a target each frame instead, so lists glide. Polling-based (no injected MonoBehaviour, IL2CPP-safe).
    ///
    /// Usage: call <see cref="Attach"/> on each ScrollRect you want smoothed, pump <see cref="Tick"/> every frame
    /// (e.g. from your mod's OnUpdate while the surface is visible), and <see cref="Clear"/> when tearing a screen
    /// down. It is OPT-IN so it never changes the wheel behaviour of lists that don't ask for it; destroyed scrollers
    /// are pruned automatically. Ported from the Inkubator editor's proven scroller.
    /// </summary>
    public static class SmoothScroll
    {
        private sealed class Entry { public ScrollRect sr; public float target; public bool animating; }
        private static readonly List<Entry> _entries = new List<Entry>();
        private const float StepPx = 72f;   // target advance per wheel notch
        private const float Ease = 16f;      // glide rate (higher = snappier)

        /// <summary>Register a ScrollRect for smooth wheel scrolling (disables its native wheel + clamps movement).</summary>
        public static void Attach(ScrollRect s)
        {
            if (s == null) return;
            for (int i = 0; i < _entries.Count; i++) if (_entries[i].sr == s) return;   // already attached
            s.scrollSensitivity = 0f;                              // native wheel off; Tick drives the glide
            s.movementType = ScrollRect.MovementType.Clamped;
            _entries.Add(new Entry { sr = s });
        }

        /// <summary>Forget all attached scrollers (call on screen teardown).</summary>
        public static void Clear() => _entries.Clear();

        /// <summary>Pump once per frame: reads the wheel and eases each attached ScrollRect's content toward its target.
        /// <paramref name="worldFallback"/> is the camera to use for the hover test on a WorldSpace canvas whose own
        /// <c>worldCamera</c> is unset (overlay canvases pass null and ignore it). The hover test needs the rendering
        /// camera or it fails for worldspace - which is why an in-game phone list wouldn't scroll.</summary>
        public static void Tick(Camera worldFallback = null)
        {
            if (_entries.Count == 0) return;
            float wheel = Input.mouseScrollDelta.y;
            Vector2 mouse = Input.mousePosition;
            float dt = Time.unscaledDeltaTime; if (dt <= 0f) dt = 0.016f;
            bool wheeled = Mathf.Abs(wheel) > 0.01f;
            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                var e = _entries[i];
                if (e.sr == null || e.sr.content == null || e.sr.viewport == null) { _entries.RemoveAt(i); continue; }
                // Resolve the camera for the hover test: overlay canvas -> null; worldspace -> its worldCamera (or the
                // caller's fallback). Without this, RectangleContainsScreenPoint fails for the worldspace phone canvas.
                Camera hoverCam = null;
                var canvas = e.sr.viewport.GetComponentInParent<Canvas>();
                if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
                    hoverCam = canvas.worldCamera != null ? canvas.worldCamera : worldFallback;
                float maxY = Mathf.Max(0f, e.sr.content.rect.height - e.sr.viewport.rect.height);
                if (wheeled && RectTransformUtility.RectangleContainsScreenPoint(e.sr.viewport, mouse, hoverCam))
                {
                    if (!e.animating) e.target = e.sr.content.anchoredPosition.y;   // start from where it is (drag-safe)
                    e.target = Mathf.Clamp(e.target - wheel * StepPx, 0f, maxY);
                    e.animating = true;
                }
                if (e.animating)
                {
                    var pos = e.sr.content.anchoredPosition;
                    float ny = Mathf.Lerp(pos.y, Mathf.Clamp(e.target, 0f, maxY), 1f - Mathf.Exp(-Ease * dt));
                    if (Mathf.Abs(ny - e.target) < 0.5f) { ny = e.target; e.animating = false; }
                    pos.y = ny; e.sr.content.anchoredPosition = pos;
                }
            }
        }
    }
}
