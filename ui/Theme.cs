using UnityEngine;

namespace DooDesch.UI
{
    /// <summary>
    /// Shared design tokens for the DooDesch Schedule I mods (in-game uGUI overlays). One dark, violet/indigo
    /// "design-tool" palette with layered elevation surfaces, a single accent ramp, semantic colors, a 4/8 spacing
    /// rhythm, a small radius scale and a typed Arial scale. Built as linked source (see Workspace/build/DooDeschUI.props)
    /// so every mod compiles the same tokens in - no extra DLL. Replaces the per-mod ad-hoc Color constants.
    /// All values are tuned for Schedule I's dark aesthetic; colors are plain RGBA so they read identically everywhere.
    /// </summary>
    public static class Theme
    {
        // --- elevation surfaces (back to front) ---
        public static readonly Color BgDeep = new Color(0.043f, 0.047f, 0.063f, 1f);   // #0B0C10 deepest well
        public static readonly Color BgBase = new Color(0.063f, 0.071f, 0.094f, 1f);   // #101218 opaque screen background
        public static readonly Color BgPanel = new Color(0.086f, 0.098f, 0.133f, 1f); // #161922 docked regions (opaque so busy backgrounds don't bleed through)
        public static readonly Color BgElevated = new Color(0.114f, 0.129f, 0.173f, 1f); // #1D212C cards, popovers, toasts
        public static readonly Color SurfaceInput = new Color(0.051f, 0.059f, 0.082f, 1f); // #0D0F15 deliberately darker than panels -> input contrast
        public static readonly Color Clear = new Color(0f, 0f, 0f, 0f);

        // --- borders (white at low alpha so they read in any surface) ---
        public static readonly Color Hairline = new Color(1f, 1f, 1f, 0.08f);
        public static readonly Color HairlineStrong = new Color(1f, 1f, 1f, 0.14f);

        // --- scrims (semi-opaque backings so text over a busy 3D scene stays legible without going fully opaque,
        //     which would break the "seamless native menu" look). Drop a Panel tinted with these behind a reading
        //     area / row. ---
        public static readonly Color ScrimPanel = new Color(0.063f, 0.071f, 0.094f, 0.82f); // BgBase @ 82%
        public static readonly Color ScrimRow = new Color(0.114f, 0.129f, 0.173f, 0.72f);   // BgElevated @ 72%

        // --- foreground ---
        public static readonly Color TextPrimary = new Color(0.925f, 0.929f, 0.945f, 1f); // #ECEDF1
        public static readonly Color TextMuted = new Color(0.541f, 0.561f, 0.620f, 1f);    // #8A8F9E
        public static readonly Color TextDisabled = new Color(0.337f, 0.357f, 0.408f, 1f); // #565B68

        // --- accent ramp (violet / indigo) ---
        public static readonly Color Accent = new Color(0.369f, 0.416f, 0.824f, 1f);       // #5E6AD2
        public static readonly Color AccentHover = new Color(0.431f, 0.475f, 0.859f, 1f);  // #6E79DB
        public static readonly Color AccentPressed = new Color(0.298f, 0.341f, 0.737f, 1f);// #4C57BC
        public static readonly Color AccentSubtle = new Color(0.125f, 0.133f, 0.227f, 1f); // #20223A selected-row fill
        public static readonly Color AccentBorder = new Color(0.486f, 0.525f, 0.910f, 1f); // #7C86E8 focus / selection ring

        // --- neutral interactive surface (secondary buttons) ---
        public static readonly Color Button = new Color(0.200f, 0.212f, 0.263f, 1f);       // a touch lighter than panels -> affordance

        // --- semantic (each: solid / bright text / subtle fill) ---
        public static readonly Color Danger = new Color(0.784f, 0.290f, 0.329f, 1f);       // #C84A54
        public static readonly Color DangerText = new Color(0.945f, 0.439f, 0.478f, 1f);   // #F1707A
        public static readonly Color DangerSubtle = new Color(0.165f, 0.082f, 0.094f, 1f); // #2A1518
        public static readonly Color Warning = new Color(0.788f, 0.569f, 0.180f, 1f);      // #C9912E
        public static readonly Color WarningText = new Color(0.902f, 0.706f, 0.314f, 1f);  // #E6B450
        public static readonly Color WarningSubtle = new Color(0.165f, 0.133f, 0.071f, 1f);// #2A2212
        public static readonly Color Success = new Color(0.184f, 0.659f, 0.467f, 1f);      // #2FA877
        public static readonly Color SuccessText = new Color(0.373f, 0.816f, 0.604f, 1f);  // #5FD09A
        public static readonly Color SuccessSubtle = new Color(0.071f, 0.165f, 0.125f, 1f);// #122A20
        public static readonly Color Info = new Color(0.239f, 0.498f, 0.753f, 1f);         // #3D7FC0
        public static readonly Color InfoText = new Color(0.435f, 0.659f, 0.902f, 1f);     // #6FA8E6
        public static readonly Color InfoSubtle = new Color(0.071f, 0.125f, 0.192f, 1f);   // #122031

        // --- radius / spacing / motion ---
        public const int RadiusMd = 6;       // matches the generated rounded sprite below
        public const float Fade = 0.12f;     // ColorBlock fade duration (the 150-300ms interaction-state guidance)

        // --- type scale (Arial points) ---
        public const int Caption = 11;
        public const int Body = 13;
        public const int Label = 14;
        public const int H3 = 16;
        public const int H2 = 20;
        public const int H1 = 28;

        // --- color helpers ---
        public static Color Lighten(Color c, float amount) =>
            new Color(Mathf.Clamp01(c.r + amount), Mathf.Clamp01(c.g + amount), Mathf.Clamp01(c.b + amount), c.a);

        public static Color Darken(Color c, float amount) => Lighten(c, -amount);

        public static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);

        // --- rounded sprite (cached) -------------------------------------------------------------------
        // A 6px-radius rounded rectangle for sliced backgrounds, mirroring S1API's UIFactory rounded sprite so
        // panels / buttons / inputs share one corner radius. Generated once, reused everywhere (DontUnloadUnusedAsset).
        private static Sprite _rounded;

        public static Sprite RoundedSprite()
        {
            if (_rounded != null) return _rounded;
            const int size = 32;
            const float radius = RadiusMd;
            var tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var transparent = new Color32(0, 0, 0, 0);
            var white = new Color32(255, 255, 255, 255);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool corner =
                        (x < radius && y < radius && Vector2.Distance(new Vector2(x, y), new Vector2(radius, radius)) > radius) ||
                        (x > size - radius - 1 && y < radius && Vector2.Distance(new Vector2(x, y), new Vector2(size - radius - 1, radius)) > radius) ||
                        (x < radius && y > size - radius - 1 && Vector2.Distance(new Vector2(x, y), new Vector2(radius, size - radius - 1)) > radius) ||
                        (x > size - radius - 1 && y > size - radius - 1 && Vector2.Distance(new Vector2(x, y), new Vector2(size - radius - 1, size - radius - 1)) > radius);
                    tex.SetPixel(x, y, corner ? transparent : white);
                }
            }
            tex.Apply();
            _rounded = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(8, 8, 8, 8));
            return _rounded;
        }

        // --- hollow frame sprite (cached) ------------------------------------------------------------------
        // An opaque border with a TRANSPARENT centre, 9-sliced - for selection outlines that frame content
        // instead of covering it. Tint it with the Image color (e.g. AccentBorder).
        private static Sprite _frame;

        public static Sprite FrameSprite()
        {
            if (_frame != null) return _frame;
            const int size = 32;
            const int border = 3;   // opaque edge thickness (px)
            var tex = new Texture2D(size, size, TextureFormat.ARGB32, false);
            tex.hideFlags = HideFlags.DontUnloadUnusedAsset;
            var transparent = new Color32(0, 0, 0, 0);
            var white = new Color32(255, 255, 255, 255);
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    bool edge = x < border || x >= size - border || y < border || y >= size - border;
                    tex.SetPixel(x, y, edge ? white : transparent);
                }
            tex.Apply();
            _frame = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(border + 1, border + 1, border + 1, border + 1));
            return _frame;
        }
    }
}
