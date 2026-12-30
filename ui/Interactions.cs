using UnityEngine;
using UnityEngine.UI;

namespace DooDesch.UI
{
    /// <summary>
    /// Interaction states for legacy uGUI buttons - the piece the hand-built mod UIs were missing. Every
    /// <see cref="Button"/> is a <see cref="Selectable"/>, so hover / pressed / disabled feedback comes from
    /// <see cref="Selectable.colors"/> with the engine's built-in cross-fade (no MonoBehaviour, no IL2CPP injection).
    ///
    /// uGUI's ColorTint multiplies the graphic color by the per-state tint, so a dark button can only DARKEN toward
    /// white-normal - imperceptible. To get a real lighten-on-hover we paint the graphic with the brightest (hover)
    /// color and tint it DOWN to the resting color at rest, full bright on hover, darker on press. The result is a
    /// modern, clearly-stated button without touching any individual call site: <see cref="PolishButtons"/> sweeps a
    /// freshly-built screen and styles every button at once, also giving them the shared rounded corners.
    /// </summary>
    public static class Interactions
    {
        /// <summary>Round + state every Button under <paramref name="root"/> (call once after building a screen).</summary>
        public static void PolishButtons(Transform root, bool round = true)
        {
            if (root == null) return;
            var buttons = root.GetComponentsInChildren<Button>(true);
            if (buttons == null) return;
            for (int i = 0; i < buttons.Length; i++)
            {
                var btn = buttons[i];
                if (btn == null) continue;
                var img = (btn.targetGraphic as Image) ?? btn.GetComponent<Image>();
                if (img == null) continue;
                if (img.color.a < 0.02f) continue;   // skip invisible click-catchers (e.g. dropdown scrim)
                if (round)
                {
                    img.sprite = Theme.RoundedSprite();
                    img.type = Image.Type.Sliced;
                }
                ApplyStates(btn);
            }
        }

        /// <summary>Give one button modern hover / pressed / disabled feedback derived from its current color.</summary>
        public static void ApplyStates(Button btn)
        {
            var img = (btn.targetGraphic as Image) ?? btn.GetComponent<Image>();
            if (img == null) return;
            Color rest = img.color;
            if (rest.a < 0.02f) return;

            Color hover = Theme.Lighten(rest, 0.06f);                 // brightest state = the painted color
            Color press = Theme.Darken(rest, 0.06f);
            Color disabled = Color.Lerp(rest, Theme.BgPanel, 0.55f);  // muted toward the panel
            disabled.a = rest.a * 0.6f;

            img.color = hover;

            var cb = btn.colors;
            cb.normalColor = Ratio(rest, hover);
            cb.highlightedColor = Color.white;          // show the painted (hover) color fully
            cb.pressedColor = Ratio(press, hover);
            cb.selectedColor = Ratio(rest, hover);      // selection handled by fill color, not by tint
            cb.disabledColor = Ratio(disabled, hover);
            cb.colorMultiplier = 1f;
            cb.fadeDuration = Theme.Fade;
            btn.colors = cb;
            btn.transition = Selectable.Transition.ColorTint;
        }

        // Per-channel tint that turns the painted (base) color into the target color. base is the brightest state,
        // so every ratio lands in [0,1]; guard against divide-by-zero on a black channel.
        private static Color Ratio(Color target, Color baseC)
        {
            return new Color(
                baseC.r <= 0.0001f ? 0f : Mathf.Clamp01(target.r / baseC.r),
                baseC.g <= 0.0001f ? 0f : Mathf.Clamp01(target.g / baseC.g),
                baseC.b <= 0.0001f ? 0f : Mathf.Clamp01(target.b / baseC.b),
                baseC.a <= 0.0001f ? 0f : Mathf.Clamp01(target.a / baseC.a));
        }
    }
}
