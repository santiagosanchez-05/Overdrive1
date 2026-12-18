using System;
using System.Collections.Generic;
using UnityEngine;

namespace Overdrive.Core
{
    public enum GameLanguage
    {
        Spanish = 0,
        English = 1,
    }

    /// <summary>
    /// Sistema central de idioma (Español / English), guardado en PlayerPrefs.
    /// Traduce en tiempo de ejecución menús, subtítulos, misiones, armas, HUD y epílogo
    /// sin modificar los assets ni romper las comprobaciones del editor.
    /// </summary>
    public static class Loc
    {
        private const string PrefKey = "Overdrive.Language";

        public static event Action Changed;

        public static GameLanguage Language
        {
            get => (GameLanguage)Mathf.Clamp(PlayerPrefs.GetInt(PrefKey, 0), 0, 1);
            set
            {
                if (value == Language) return;
                PlayerPrefs.SetInt(PrefKey, (int)value);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
        }

        public static bool IsEnglish => Language == GameLanguage.English;

        /// <summary>Devuelve <paramref name="en"/> si el juego está en inglés o <paramref name="es"/> si está en español.</summary>
        public static string Pick(string es, string en) => IsEnglish ? en : es;

        /// <summary>Traduce un texto conocido del español al inglés; si está en español o no tiene entrada, lo devuelve igual.</summary>
        public static string Translate(string text)
        {
            if (!IsEnglish || string.IsNullOrEmpty(text)) return text;
            if (SpanishToEnglish.TryGetValue(text, out string translated)) return translated;
            string normalized = text.Replace("\r\n", "\n");
            if (SpanishToEnglish.TryGetValue(normalized, out translated)) return translated;
            return text;
        }

        /// <summary>Nombre localizado de un nivel según su escena.</summary>
        public static string LevelTitle(string scene, string fallbackSpanish)
        {
            if (!IsEnglish) return fallbackSpanish;
            switch (scene)
            {
                case "Level01": return "LEVEL 01 · THE HOUSE";
                case "Level02": return "LEVEL 02 · ELYSIUM";
                case "Level03": return "LEVEL 03 · THE LOFT";
                case "Level04": return "LEVEL 04 · THE GETAWAY";
                default: return Translate(fallbackSpanish);
            }
        }

        private static readonly Dictionary<string, string> SpanishToEnglish = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            // --- Armas ---
            { "Bate", "Bat" },
            { "Cuchillo", "Knife" },
            { "Escopeta", "Shotgun" },
            { "Subfusil", "SMG" },
            { "Revólver", "Revolver" },
            { "Puños", "Fists" },

            // --- Jefes y misiones serializadas en escenas ---
            { "EL JEFE", "THE BOSS" },
            { "RECUPERA EL MALETÍN DEL PISO DE ARRIBA", "RETRIEVE THE BRIEFCASE UPSTAIRS" },
            { "RECUPERA EL MALETÍN EN LOS CAMERINOS", "RETRIEVE THE BRIEFCASE IN THE BACKSTAGE ROOMS" },
            { "LLEGA AL ÁTICO Y ENFRENTA AL JEFE", "REACH THE PENTHOUSE AND FACE THE BOSS" },
            { "DESPEJA LA ZONA Y ALCANZA LA SALIDA", "CLEAR THE AREA AND REACH THE EXIT" },

            // --- Menú principal ---
            { "JUGAR", "PLAY" },
            { "CONTINUAR", "CONTINUE" },
            { "AJUSTES", "SETTINGS" },
            { "SELECCIÓN DE NIVELES", "LEVEL SELECT" },
            { "SALIR DEL JUEGO", "QUIT GAME" },
            { "VOLUMEN", "MASTER VOLUME" },
            { "MÚSICA", "MUSIC" },
            { "EFECTOS", "SFX" },
            { "PANTALLA COMPLETA", "FULLSCREEN" },
            { "VOLVER", "BACK" },
            { "NIVEL 01 · LA CASA", "LEVEL 01 · THE HOUSE" },
            { "NIVEL 02 · ELYSIUM", "LEVEL 02 · ELYSIUM" },
            { "NIVEL 03 · EL LOFT", "LEVEL 03 · THE LOFT" },
            { "NIVEL 04 · LA HUIDA", "LEVEL 04 · THE GETAWAY" },

            // --- Historia: Nina Nivel 01 ---
            {
                "Así que tú eres el que anda vaciando las casas de los dealers... Llegas tarde, guapo. Esta la vigilo yo desde hace dos semanas.",
                "So you're the one cleaning out the dealers' stash houses... You're late, handsome. I've been casing this place for two weeks."
            },
            {
                "Seis abajo, cuatro arriba. El maletín está en el piso de arriba, al fondo del ala este.",
                "Six downstairs, four upstairs. The briefcase is on the second floor, at the far end of the east wing."
            },
            {
                "Cuando lo cojas avisarán a los de fuera y entrarán por la puerta del pasillo. No te quedes a mirar.",
                "The second you grab it, they'll alert the guys outside and storm in through the hallway door. Don't stick around."
            },
            {
                "Yo no robo a cualquiera: solo a los que venden veneno en mi barrio. Parece que tú tampoco.",
                "I don't rob just anyone—only the ones pushing poison in my neighborhood. Looks like you're the same."
            },
            {
                "Tú pones los golpes, yo pongo las rutas. Lo que saquemos, a medias. Te espero fuera.",
                "You bring the muscle, I bring the intel. We split the take fifty-fifty. I'll wait outside."
            },

            // --- Historia: Nina Nivel 02 (Elysium) ---
            {
                "Elysium. Aquí cuenta el dinero el que da las órdenes en el barrio.",
                "Elysium. This is where the guy running the neighborhood counts his cash."
            },
            {
                "Ya entré una vez a robarles y salí por la ventana del baño con las manos vacías. Esta vez no.",
                "I tried hitting them once before and had to bail out the bathroom window empty-handed. Not this time."
            },
            {
                "Los de la entrada llevan escopeta; dentro hay bates y navajas. Si te ven, corre hacia las esquinas.",
                "The guys at the entrance carry shotguns; inside it's bats and knives. If they spot you, break for the corners."
            },
            {
                "Encuentra la caja y sal. Yo te cubro desde aquí... y esta vez la mitad es mía.",
                "Grab the case and get out. I'll watch the exit from here... and this time, half is mine."
            },

            // --- Historia: Nivel 04 (Persecución) ---
            {
                "¡Arranca, arranca! Los del Elysium ya tienen nuestras matrículas.",
                "Hit the gas! The Elysium crew already has our plates!"
            },
            {
                "Tú conduce y dispara, yo te voy diciendo por dónde vienen. Apunta con el ratón y aprieta el gatillo.",
                "You drive and shoot, I'll call them out. Aim with the mouse and pull the trigger."
            },
            {
                "Se van a poner a los lados, por los carriles de fuera, y se te echarán encima. No les dejes acercarse.",
                "They'll pull up on the outer lanes and try to ram you. Don't let them box you in."
            },
            {
                "El piso franco está al final de la autopista. No pares por nada.",
                "The safe house is at the end of the highway. Don't stop for anything."
            },
            {
                "Ahí vienen las primeras. Dos camionetas, por detrás.",
                "Here come the first ones. Two trucks, right behind us."
            },
            {
                "Más luces en el retrovisor... tres esta vez.",
                "More headlights in the mirror... three this time."
            },
            {
                "Esos son los de la nave del puerto. Se pegan mucho, ojo con los volantazos.",
                "Those are the guys from the harbor warehouse. They hug tight—watch for their swerves."
            },
            {
                "Cuatro. Una a cada lado y otra detrás. Dispara a la que se acerque.",
                "Four of them. One on each side and another on our tail. Shoot whoever closes in."
            },
            {
                "Han avisado a todo el barrio. No dejes que te encierren contra el quitamiedos.",
                "They called in the whole neighborhood. Don't let them pin you against the guardrail."
            },
            {
                "Cinco. Cinco camionetas. Esto ya es personal.",
                "Five. Five trucks. Now it's personal."
            },
            {
                "Esa blindada es la del jefe. Aguanta muchas balas: no dejes de dispararle.",
                "That armored truck belongs to the boss. It takes a beating—don't let off the trigger!"
            },
            {
                "¡Ja! Así se hace. Sigue, sigue.",
                "Ha! That's how it's done. Keep pushing!"
            },
            {
                "Limpio. Respira, que esto no ha acabado.",
                "Clear. Catch your breath—this isn't over yet."
            },
            {
                "Buena puntería. Por cosas así te dejo conducir a ti.",
                "Nice shooting. This is why I let you drive."
            },
            {
                "Esos no vuelven a vender nada en mi esquina.",
                "They won't be dealing on my corner ever again."
            },
            {
                "Vale, vale... me estás asustando un poco. Pero sigue.",
                "Okay, okay... you're starting to scare me a little. Keep going."
            },
            {
                "Ya casi no les quedan camionetas. Ni ganas.",
                "They're almost out of trucks. And out of nerve."
            },
            {
                "Se acabó. Sin el jefe no hay quien pague a nadie. Al piso franco.",
                "It's over. Without the boss, nobody's getting paid. Straight to the safe house."
            },
            {
                "¡El coche no aguanta mucho más! Deja de recibir golpes.",
                "The car can't take much more! Stop taking hits!"
            },
            {
                "Ya está. Aparca ahí detrás, que no nos vean desde la calle.",
                "We made it. Park around back so nobody spots us from the street."
            },
            {
                "La mitad es mía, como quedamos. La otra mitad... úsala para que no tengan con qué volver.",
                "Half is mine, just like we agreed. The other half... use it to make sure they never come back."
            },
            {
                "¡No! El motor... ¡sal del coche, sal!",
                "No! The engine... get out of the car, now!"
            },

            // --- Epílogo (los créditos se mantienen en español) ---
            {
                "El motor se apaga.\nLa ciudad queda al otro lado de la puerta.",
                "The engine dies down.\nThe city waits on the other side of the door."
            },
            {
                "<color=#27D8EB><size=28>NINA</size></color>\n\nHasta la próxima.",
                "<color=#27D8EB><size=28>NINA</size></color>\n\nSee you around."
            },
            {
                "Afuera empieza a amanecer.\nEsta noche termina aquí.",
                "Dawn is breaking outside.\nTonight ends here."
            },
        };
    }
}
