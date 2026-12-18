using Overdrive.Core;
using UnityEngine;

namespace Overdrive.UI
{
    /// <summary>Vocabulario visual compartido por el combate y la persecución.</summary>
    public static class NeonHudGraphics
    {
        public static readonly Color Cyan = new Color32(35, 216, 239, 255);
        public static readonly Color Pink = new Color32(255, 38, 127, 255);
        public static readonly Color Gold = new Color32(255, 224, 72, 255);
        public static readonly Color Violet = new Color32(176, 86, 255, 255);
        public static readonly Color Ink = new Color(.025f, .018f, .065f, .9f);
        public const string CombatControls = "WASD Mover  ·  Clic Izq Atacar  ·  Clic Der Lanzar  ·  E Arma  ·  Espacio Rematar  ·  V Cámara  ·  Esc Pausa";
        public const string CombatControlsLine1 = "WASD Mover  ·  Clic Izq Atacar  ·  Clic Der Lanzar  ·  E Arma";
        public const string CombatControlsLine2 = "Espacio Rematar  ·  Ctrl Sigilo  ·  V Cámara  ·  Esc Pausa / Controles";
        public const string DriveControls = "A / D Conducir  ·  Ratón Apuntar  ·  Clic Izq Disparar  ·  Esc Pausa / Controles";

        private const string CombatControlsEn = "WASD Move  ·  LMB Attack  ·  RMB Throw  ·  E Weapon  ·  Space Finish  ·  V Camera  ·  Esc Pause";
        private const string CombatControlsLine1En = "WASD Move  ·  LMB Attack  ·  RMB Throw  ·  E Weapon";
        private const string CombatControlsLine2En = "Space Finish  ·  Ctrl Sneak  ·  V Camera  ·  Esc Pause / Controls";
        private const string DriveControlsEn = "A / D Steer  ·  Mouse Aim  ·  LMB Shoot  ·  Esc Pause / Controls";

        public static float Scale => Mathf.Min(Screen.width / 1280f, Screen.height / 720f) * (2f / 3f);

        public static Rect DialogueRect(float height, bool driving)
        {
            float width = Mathf.Min(Screen.width - 40f, 900f);
            float bottom = Mathf.Max(40f, (driving ? 74f : 146f) * Scale);
            return new Rect((Screen.width - width) * .5f, Screen.height - height - bottom, width, height);
        }

        public static void Fill(Rect rect, Color color)
        {
            Color previous = GUI.color; GUI.color = color;
            GUI.DrawTexture(rect, Texture2D.whiteTexture); GUI.color = previous;
        }

        public static void Panel(Rect rect, Color accent, float scale, bool stripes = true)
        {
            // Sombra sutil + vidrio oscuro + borde superior/izquierdo neón + rayas inclinadas estilo menú.
            Fill(new Rect(rect.x + 3f * scale, rect.y + 3f * scale, rect.width, rect.height), new Color(0f, 0f, 0f, .35f));
            Fill(rect, Ink);
            Fill(new Rect(rect.x, rect.y, rect.width, 2.5f * scale), accent);
            Fill(new Rect(rect.x, rect.y, 3.5f * scale, rect.height), accent);
            Fill(new Rect(rect.x, rect.yMax - 1f * scale, rect.width, 1f * scale), new Color(accent.r, accent.g, accent.b, .32f));
            Fill(new Rect(rect.xMax - 1f * scale, rect.y, 1f * scale, rect.height), new Color(accent.r, accent.g, accent.b, .22f));

            if (!stripes || rect.width < 190f * scale) return;

            Matrix4x4 before = GUI.matrix;
            for (int i = 0; i < 3; i++)
            {
                var stripe = new Rect(rect.xMax - (18f + i * 11f) * scale, rect.y + 8f * scale, 5f * scale, 16f * scale);
                GUI.matrix = before;
                GUIUtility.RotateAroundPivot(18f, stripe.center);
                Fill(stripe, new Color(accent.r, accent.g, accent.b, .22f + i * .12f));
            }
            GUI.matrix = before;
        }

        /// <summary>Resplandor exterior neón suave en capas (ideal para combos activos y alertas).</summary>
        public static void Glow(Rect rect, Color accent, float scale, float alpha = 1f)
        {
            for (int g = 1; g <= 3; g++)
            {
                float pad = g * 4.5f * scale;
                Fill(new Rect(rect.x - pad, rect.y - pad, rect.width + pad * 2f, rect.height + pad * 2f),
                    new Color(accent.r, accent.g, accent.b, (.12f - g * .028f) * alpha));
            }
        }

        public static void Meter(Rect rect, float value, Color accent, int segments = 16)
        {
            value = Mathf.Clamp01(value);
            float cell = rect.width / segments;
            for (int i = 0; i < segments; i++)
            {
                var segment = new Rect(rect.x + cell * i, rect.y, cell * .82f, rect.height);
                Fill(segment, new Color(accent.r, accent.g, accent.b, .16f));
                float fill = Mathf.Clamp01(value * segments - i);
                if (fill > 0f) Fill(new Rect(segment.x, segment.y, segment.width * fill, segment.height), accent);
            }
        }

        /// <summary>
        /// Barra inferior de controles con ajuste automático de tamaño y salto a 2 líneas en pantallas estrechas
        /// (4:3 o ventanas pequeñas), evitando cualquier recorte de letras.
        /// </summary>
        public static void Controls(float scale, GUIStyle style, bool driving)
        {
            float maxWidth = Mathf.Max(260f, Screen.width - 32f * scale);
            float padX = 20f * scale;
            float avail = maxWidth - padX * 2f;

            string single = driving ? Loc.Pick(DriveControls, DriveControlsEn) : Loc.Pick(CombatControls, CombatControlsEn);
            string line1 = Loc.Pick(CombatControlsLine1, CombatControlsLine1En);
            string line2 = Loc.Pick(CombatControlsLine2, CombatControlsLine2En);
            int savedSize = style.fontSize;
            float singleW = style.CalcSize(new GUIContent(single)).x;

            bool twoLines = !driving && singleW > avail;
            if (twoLines)
            {
                float w1 = style.CalcSize(new GUIContent(line1)).x;
                float w2 = style.CalcSize(new GUIContent(line2)).x;
                float needed = Mathf.Max(w1, w2);
                if (needed > avail && needed > 1f)
                    style.fontSize = Mathf.Max(10, Mathf.FloorToInt(savedSize * (avail / needed) * 0.96f));

                float boxW = Mathf.Min(maxWidth, Mathf.Max(
                    style.CalcSize(new GUIContent(line1)).x,
                    style.CalcSize(new GUIContent(line2)).x) + padX * 2f);
                float lineH = Mathf.Max(20f * scale, style.lineHeight + 3f * scale);
                float height = lineH * 2f + 10f * scale;
                var rect = new Rect((Screen.width - boxW) * .5f, Screen.height - height - 10f * scale, boxW, height);
                Fill(rect, new Color(.02f, .015f, .055f, .82f));
                Fill(new Rect(rect.x, rect.y, rect.width, 1.5f * scale), new Color(Cyan.r, Cyan.g, Cyan.b, .65f));
                GUI.Label(new Rect(rect.x + padX, rect.y + 4f * scale, boxW - padX * 2f, lineH), line1, style);
                GUI.Label(new Rect(rect.x + padX, rect.y + 4f * scale + lineH, boxW - padX * 2f, lineH), line2, style);
            }
            else
            {
                if (singleW > avail && singleW > 1f)
                    style.fontSize = Mathf.Max(10, Mathf.FloorToInt(savedSize * (avail / singleW) * 0.96f));
                float measured = style.CalcSize(new GUIContent(single)).x;
                float boxW = Mathf.Min(maxWidth, measured + padX * 2f);
                float height = Mathf.Max(34f * scale, style.lineHeight + 12f * scale);
                var rect = new Rect((Screen.width - boxW) * .5f, Screen.height - height - 12f * scale, boxW, height);
                Fill(rect, new Color(.02f, .015f, .055f, .80f));
                Fill(new Rect(rect.x, rect.y, rect.width, 1.5f * scale), new Color(Cyan.r, Cyan.g, Cyan.b, .65f));
                GUI.Label(new Rect(rect.x + padX, rect.y + 3f * scale, boxW - padX * 2f, height - 6f * scale), single, style);
            }

            style.fontSize = savedSize;
        }
    }
}
