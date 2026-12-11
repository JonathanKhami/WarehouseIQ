using UnityEngine;
using WarehouseIQ.Core;

namespace WarehouseIQ.Runtime
{
    /// <summary>
    /// Colors, textures and GUIStyles for the operations-console look: dark navy panels,
    /// warehouse-yellow accents, and green / yellow / red status indicators.
    /// Styles are created once, lazily, inside OnGUI (Unity requires that for GUIStyle).
    /// </summary>
    public static class UITheme
    {
        // ---- Palette ----
        public static readonly Color Background = new Color(0.035f, 0.055f, 0.10f, 1f);
        public static readonly Color Panel = new Color(0.055f, 0.085f, 0.15f, 0.94f);
        public static readonly Color PanelHeader = new Color(0.085f, 0.13f, 0.23f, 1f);
        public static readonly Color PanelInset = new Color(0.04f, 0.065f, 0.12f, 1f);
        public static readonly Color Line = new Color(0.16f, 0.23f, 0.36f, 1f);
        public static readonly Color Accent = new Color(0.20f, 0.50f, 0.96f, 1f);
        public static readonly Color AccentDark = new Color(0.12f, 0.28f, 0.58f, 1f);
        public static readonly Color Yellow = new Color(1.00f, 0.78f, 0.10f, 1f);
        public static readonly Color Success = new Color(0.22f, 0.80f, 0.42f, 1f);
        public static readonly Color Warning = new Color(0.98f, 0.74f, 0.16f, 1f);
        public static readonly Color Danger = new Color(0.94f, 0.28f, 0.28f, 1f);
        public static readonly Color ChargingBlue = new Color(0.30f, 0.62f, 1.00f, 1f);
        public static readonly Color Text = new Color(0.90f, 0.93f, 0.97f, 1f);
        public static readonly Color TextMuted = new Color(0.56f, 0.63f, 0.74f, 1f);
        public static readonly Color Idle = new Color(0.70f, 0.74f, 0.80f, 1f);

        public static Texture2D White { get; private set; }
        public static GUIStyle Title, Subtitle, Header, Body, BodyBold, Small, SmallMuted, KpiValue, KpiLabel,
            Button, ButtonActive, ButtonPrimary, ButtonPrimarySmall, ButtonSmall, Pill, Centered, CenteredBig, Mono, WorldLabel, RightAligned;

        private static bool initialized;

        public static Color StateColor(RobotState state, float battery)
        {
            switch (state)
            {
                case RobotState.TravelingToInventory:
                case RobotState.CollectingPackage:
                case RobotState.DeliveringPackage:
                    return Success;
                case RobotState.Waiting: return Warning;
                case RobotState.ReturningToCharger: return new Color(1f, 0.55f, 0.15f, 1f);
                case RobotState.Charging: return ChargingBlue;
                default: return Idle;
            }
        }

        /// <summary>
        /// IMGUI draws colors without gamma correction. The project renders in Linear color space,
        /// so interface colors are converted here to look the same as the sRGB values written above.
        /// (3D materials are converted by Unity automatically and must NOT go through this.)
        /// </summary>
        public static Color G(Color c) => QualitySettings.activeColorSpace == ColorSpace.Linear ? c.linear : c;

        /// <summary>Short state names for the fleet card badges.</summary>
        public static string ShortState(RobotState state)
        {
            switch (state)
            {
                case RobotState.TravelingToInventory: return "TO SHELF";
                case RobotState.CollectingPackage: return "PICKING";
                case RobotState.DeliveringPackage: return "DELIVERING";
                case RobotState.ReturningToCharger: return "TO CHARGER";
                case RobotState.Charging: return "CHARGING";
                case RobotState.Waiting: return "WAITING";
                case RobotState.Parking: return "PARKING";
                default: return "IDLE";
            }
        }

        public static string StrategyLabel(string strategy)
        {
            switch (strategy)
            {
                case "FirstInFirstOut": return "FIFO";
                case "PriorityDistance": return "Priority + Distance";
                default: return strategy;
            }
        }

        public static Color BatteryColor(float battery)
        {
            if (battery <= 25f) return Danger;
            if (battery <= 50f) return Warning;
            return Success;
        }

        public static void EnsureInitialized()
        {
            if (initialized && White != null) return;
            initialized = true;
            White = MakeTexture(Color.white);

            Title = Style(26, FontStyle.Bold, Text);
            Subtitle = Style(14, FontStyle.Normal, TextMuted);
            Header = Style(12, FontStyle.Bold, TextMuted);
            Body = Style(13, FontStyle.Normal, Text);
            BodyBold = Style(13, FontStyle.Bold, Text);
            Small = Style(11, FontStyle.Normal, Text);
            SmallMuted = Style(11, FontStyle.Normal, TextMuted);
            KpiValue = Style(20, FontStyle.Bold, Text);
            KpiLabel = Style(10, FontStyle.Bold, TextMuted);
            Mono = Style(12, FontStyle.Normal, Text);
            Centered = Style(13, FontStyle.Normal, Text);
            Centered.alignment = TextAnchor.MiddleCenter;
            CenteredBig = Style(30, FontStyle.Bold, Text);
            CenteredBig.alignment = TextAnchor.MiddleCenter;
            RightAligned = Style(13, FontStyle.Bold, Text);
            RightAligned.alignment = TextAnchor.MiddleRight;
            Pill = Style(10, FontStyle.Bold, Color.white);
            Pill.alignment = TextAnchor.MiddleCenter;
            WorldLabel = Style(10, FontStyle.Bold, Color.white);
            WorldLabel.alignment = TextAnchor.MiddleCenter;

            ButtonPrimarySmall = ButtonStyle(Yellow, new Color(1f, 0.86f, 0.35f), new Color(0.85f, 0.64f, 0.05f), new Color(0.08f, 0.08f, 0.1f), 13);
            Button = ButtonStyle(new Color(0.11f, 0.17f, 0.29f), new Color(0.16f, 0.25f, 0.42f), new Color(0.09f, 0.14f, 0.24f), Text, 12);
            ButtonActive = ButtonStyle(Accent, new Color(0.30f, 0.58f, 1f), AccentDark, Color.white, 12);
            ButtonPrimary = ButtonStyle(Yellow, new Color(1f, 0.86f, 0.35f), new Color(0.85f, 0.64f, 0.05f), new Color(0.08f, 0.08f, 0.1f), 16);
            ButtonSmall = ButtonStyle(new Color(0.13f, 0.21f, 0.36f), new Color(0.20f, 0.32f, 0.54f), AccentDark, Text, 10);
        }

        private static GUIStyle Style(int size, FontStyle fontStyle, Color color)
        {
            var s = new GUIStyle(GUI.skin.label)
            {
                fontSize = size,
                fontStyle = fontStyle,
                wordWrap = false,
                clipping = TextClipping.Clip,
                alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0),
                richText = true
            };
            s.normal.textColor = G(color);
            return s;
        }

        private static GUIStyle ButtonStyle(Color normal, Color hover, Color active, Color textColor, int size)
        {
            var s = new GUIStyle(GUI.skin.button)
            {
                fontSize = size,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                border = new RectOffset(0, 0, 0, 0),
                padding = new RectOffset(4, 4, 2, 2),
                margin = new RectOffset(0, 0, 0, 0),
                richText = true
            };
            s.normal.background = MakeTexture(G(normal));
            s.hover.background = MakeTexture(G(hover));
            s.active.background = MakeTexture(G(active));
            s.focused.background = s.normal.background;
            s.onNormal.background = s.normal.background;
            s.onHover.background = s.hover.background;
            s.normal.textColor = s.hover.textColor = s.active.textColor = s.focused.textColor = G(textColor);
            s.onNormal.textColor = s.onHover.textColor = G(textColor);
            return s;
        }

        private static Texture2D MakeTexture(Color c)
        {
            var t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        // ---- Drawing helpers ----

        public static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = G(c);
            GUI.DrawTexture(r, White);
            GUI.color = old;
        }

        public static void Outline(Rect r, Color c, float thickness = 1f)
        {
            Fill(new Rect(r.x, r.y, r.width, thickness), c);
            Fill(new Rect(r.x, r.yMax - thickness, r.width, thickness), c);
            Fill(new Rect(r.x, r.y, thickness, r.height), c);
            Fill(new Rect(r.xMax - thickness, r.y, thickness, r.height), c);
        }

        public static void ProgressBar(Rect r, float fraction, Color fill, Color? background = null)
        {
            Fill(r, background ?? PanelInset);
            float f = Mathf.Clamp01(fraction);
            if (f > 0f) Fill(new Rect(r.x, r.y, r.width * f, r.height), fill);
        }

        public static void Label(Rect r, string text, GUIStyle style, Color? color = null)
        {
            if (color.HasValue)
            {
                var old = style.normal.textColor;
                style.normal.textColor = G(color.Value);
                GUI.Label(r, text, style);
                style.normal.textColor = old;
            }
            else GUI.Label(r, text, style);
        }

        public static void PillLabel(Rect r, string text, Color background)
        {
            Fill(r, background);
            GUI.Label(r, text, Pill);
        }

        public static void Dot(Rect r, Color c) => Fill(r, c);
    }
}
