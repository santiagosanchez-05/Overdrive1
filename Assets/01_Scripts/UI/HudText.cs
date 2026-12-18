using System.Text;
using Overdrive.Combat;
using Overdrive.Core;
using Overdrive.Enemies;
using Overdrive.Weapons;
using UnityEngine;

namespace Overdrive.UI
{
    /// <summary>Textos del HUD. Lógica pura para probarla sin dibujar nada.</summary>
    public static class HudText
    {
        public const string Unarmed = "Puños";
        public const string Dead = "Presiona R para reiniciar";
        public const string Complete = "Nivel completado";
        public const string CompleteHint = "Presiona R para jugar otra vez";
        public const string GoToExit = "¡Ve a la salida!";
        public const string FindBriefcase = "Objetivo: el maletín del piso de arriba";
        public const string CarryingBriefcase = "Maletín: lo tienes";

        /// <summary>Instrucción al completar el nivel según si hay siguiente escena configurada.</summary>
        public static string CompleteActionHint(string nextScene)
        {
            if (string.IsNullOrEmpty(nextScene)) return Loc.Pick(CompleteHint, "Press R to play again");
            if (string.Equals(nextScene, "Menu", System.StringComparison.OrdinalIgnoreCase))
                return Loc.Pick("ESPACIO · Volver al menú  |  R · Reiniciar", "SPACE · Main Menu  |  R · Restart");
            return Loc.Pick("ESPACIO · Siguiente nivel  |  R · Reiniciar", "SPACE · Next Level  |  R · Restart");
        }

        /// <summary>Arma actual y munición: "Escopeta  4/6", "Bate", "Subfusil  0/30 (vacía)".</summary>
        /// <param name="capacity">Cargador de esta arma concreta si no es el de su tipo (0 = el de su tipo).</param>
        public static string Weapon(WeaponDefinition definition, int ammo, int capacity = 0)
        {
            if (definition == null) return Loc.Pick(Unarmed, "Fists");
            string name = Loc.Translate(definition.DisplayName);
            if (definition.IsMelee) return name;
            int max = capacity > 0 ? capacity : definition.MaxAmmo;
            string text = $"{name}  {ammo}/{max}";
            return ammo <= 0 ? text + Loc.Pick(" (vacía)", " (empty)") : text;
        }

        public static string Enemies(int remaining) => Loc.Pick($"Enemigos: {remaining}", $"Enemies: {remaining}");

        /// <summary>Mensaje grande del centro de la pantalla, o null si no hay.</summary>
        public static string CenterMessage(LevelState state)
        {
            switch (state)
            {
                case LevelState.Failed: return Loc.Pick(Dead, "Press R to restart");
                case LevelState.Complete: return Loc.Pick(Complete, "Level Complete");
                default: return null;
            }
        }

        public const string Sneaking = "Sigilo";
        public const string NoRewindsLeft = "No quedan rebobinados";

        /// <summary>Al morir: cuántos rebobinados quedan y con qué tecla se usa.</summary>
        public static string RewindHint(int usesLeft) =>
            usesLeft > 0 ? $"T: rebobinar 5 s (quedan {usesLeft})" : NoRewindsLeft;

        /// <summary>Esquina del HUD: rebobinados disponibles.</summary>
        public static string Rewinds(int usesLeft) => $"Rebobinados: {usesLeft}";

        public const string RestartHint = "R o ESPACIO · Reiniciar al instante";
        public static string RestartHintText => Loc.Pick(RestartHint, "R or SPACE · Instant restart");

        public static string Health(float hp) => Loc.Pick($"VIDA {Mathf.CeilToInt(Mathf.Max(0f, hp))}", $"HEALTH {Mathf.CeilToInt(Mathf.Max(0f, hp))}");

        /// <summary>Indicador sobre la cabeza de un enemigo: "?" si sospecha, "!" si te ha detectado.</summary>
        public static string AwarenessMark(Awareness awareness)
        {
            switch (awareness)
            {
                case Awareness.Suspicious: return "?";
                case Awareness.Alerted: return "!";
                default: return null;
            }
        }

        /// <summary>Línea del maletín en la esquina, o null si todavía no lo lleva.</summary>
        public static string Briefcase(bool carrying) => carrying ? Loc.Pick(CarryingBriefcase, "Briefcase: secured") : null;

        // ---------- Puntuación ----------

        public const string NewRecord = "¡Nuevo récord!";
        public static string NewRecordText => Loc.Pick(NewRecord, "New Record!");

        /// <summary>Puntos con separador de miles: 12400 → "12.400".</summary>
        public static string Points(int points)
        {
            string digits = System.Math.Abs(points).ToString();
            var sb = new StringBuilder();
            if (points < 0) sb.Append('-');
            for (int i = 0; i < digits.Length; i++)
            {
                if (i > 0 && (digits.Length - i) % 3 == 0) sb.Append('.');
                sb.Append(digits[i]);
            }
            return sb.ToString();
        }

        /// <summary>Indicador de combo, o null si no hay combo que mostrar (menos de 2 muertes seguidas).</summary>
        public static string Combo(int combo, int multiplier) => combo >= 2 ? $"x{multiplier} COMBO" : null;

        /// <summary>Texto flotante de unos puntos ganados: "+800" o "+1.600 x2".</summary>
        public static string Gain(int points, int multiplier) =>
            multiplier > 1 ? $"+{Points(points)} x{multiplier}" : $"+{Points(points)}";

        /// <summary>Etiqueta de las muertes especiales, o null para las normales.</summary>
        public static string KillLabel(KillCause cause)
        {
            switch (cause)
            {
                case KillCause.Finisher: return Loc.Pick("REMATE", "FINISHER");
                case KillCause.Backstab: return Loc.Pick("POR LA ESPALDA", "BACKSTAB");
                default: return null;
            }
        }

        /// <summary>Etiqueta del texto flotante: la de la muerte especial y/o "SIGILO", o null para las normales.</summary>
        public static string PopupLabel(KillCause? cause, bool stealth)
        {
            string kill = cause.HasValue ? KillLabel(cause.Value) : null;
            string stealthTag = Loc.Pick("SIGILO", "STEALTH");
            if (!stealth) return kill;
            return kill != null ? $"{kill} + {stealthTag}" : stealthTag;
        }

        /// <summary>Segundos como minutos:segundos: 95 → "1:35".</summary>
        public static string Time(float seconds)
        {
            int total = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return $"{total / 60}:{total % 60:00}";
        }

        public static string Record(int best) => Loc.Pick($"Récord: {Points(best)}", $"Best: {Points(best)}");

        /// <summary>Mensaje pequeño bajo el central, o null si no hay.</summary>
        /// <param name="needsObjective">Todavía falta recoger el maletín.</param>
        public static string SubMessage(LevelState state, bool needsObjective = false)
        {
            switch (state)
            {
                case LevelState.Playing: return needsObjective ? Loc.Pick(FindBriefcase, "Objective: retrieve the briefcase upstairs") : null;
                case LevelState.ExitOpen: return Loc.Pick(GoToExit, "Head to the exit!");
                case LevelState.Complete: return Loc.Pick(CompleteHint, "Press R to play again");
                default: return null;
            }
        }
    }
}
