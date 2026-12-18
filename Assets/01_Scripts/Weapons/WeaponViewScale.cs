using UnityEngine;

namespace Overdrive.Weapons
{
    /// <summary>
    /// Cómo se lleva cada arma en la mano, por separado para cada vista (jugador y enemigos, en todos los niveles):
    /// tamaño, inclinación y, en primera persona, dónde va en la pantalla.
    /// Tercera persona (cenital): los personajes están a escala 1,3, así que las armas crecen un poco con ellos;
    /// el bate se lleva levantado y el cuchillo hacia delante, no como una lanza.
    /// Primera persona: el arma va pegada a la cámara y se reduce para no tapar la pantalla; las de fuego
    /// apuntan a la mira, las de cuerpo a cuerpo tienen su propia pose.
    /// En el suelo y en vuelo el arma tiene su tamaño normal (1).
    /// </summary>
    public static class WeaponViewScale
    {
        public static float ThirdPerson(WeaponType type)
        {
            switch (type)
            {
                case WeaponType.Bat: return 0.9f;
                case WeaponType.Knife: return 1.0f;
                case WeaponType.Shotgun: return 1.0f;
                case WeaponType.Smg: return 1.15f;
                case WeaponType.Revolver: return 1.25f;
                default: return 1f;
            }
        }

        public static float FirstPerson(WeaponType type)
        {
            switch (type)
            {
                case WeaponType.Bat: return 0.6f;
                case WeaponType.Knife: return 0.62f;
                case WeaponType.Shotgun: return 0.5f;
                case WeaponType.Smg: return 0.55f;
                case WeaponType.Revolver: return 0.7f;
                default: return 0.6f;
            }
        }

        /// <summary>Inclinación del arma en la mano en tercera persona (respecto a hacia donde mira el personaje).</summary>
        public static Quaternion ThirdPersonHold(WeaponType type)
        {
            switch (type)
            {
                case WeaponType.Bat: return Quaternion.Euler(-62f, 0f, 0f);  // levantado, punta hacia arriba
                case WeaponType.Knife: return Quaternion.Euler(12f, 0f, 0f); // hacia delante, punta algo baja
                default: return Quaternion.identity;                         // armas de fuego: al frente
            }
        }

        /// <summary>
        /// Pose en primera persona de las armas cuerpo a cuerpo, respecto a la cámara: posición (derecha, abajo,
        /// delante) y giro. Las armas de fuego no la usan: apuntan a la mira.
        /// </summary>
        public static bool FirstPersonMeleePose(WeaponType type, out Vector3 offset, out Quaternion rotation)
        {
            switch (type)
            {
                case WeaponType.Bat:
                    offset = new Vector3(0.3f, -0.34f, 0.42f);
                    rotation = Quaternion.Euler(-58f, -18f, -22f); // por encima del hombro derecho
                    return true;
                case WeaponType.Knife:
                    // Cuchillo alzado en el cuadrante inferior derecho, apuntando hacia arriba y hacia el centro,
                    // ligeramente ladeado para mostrar el perfil completo de la hoja sin tapar la mira.
                    offset = new Vector3(0.30f, -0.22f, 0.46f);
                    rotation = Quaternion.Euler(-24f, -26f, 22f);
                    return true;
                default:
                    offset = Vector3.zero;
                    rotation = Quaternion.identity;
                    return false;
            }
        }

        /// <summary>
        /// Movimiento de tajo/golpe en primera persona (en espacio de la cámara) para armas cuerpo a cuerpo.
        /// Incluye preparación breve, barrido diagonal hacia delante y retroceso táctil si el golpe conectó.
        /// </summary>
        public static void FirstPersonMeleeSwing(WeaponType type, float progress, bool hit,
            out Vector3 deltaOffset, out Quaternion deltaRotation)
        {
            if (progress < 0f || progress >= 1f)
            {
                deltaOffset = Vector3.zero;
                deltaRotation = Quaternion.identity;
                return;
            }

            if (type == WeaponType.Knife)
            {
                Vector3 windPos = new Vector3(0.06f, 0.04f, -0.06f);
                Quaternion windRot = Quaternion.Euler(-12f, 16f, -14f);
                Vector3 strikePos = new Vector3(-0.24f, 0.05f, 0.18f);
                Quaternion strikeRot = Quaternion.Euler(26f, -58f, 52f);

                EvaluateSwingCurve(progress, 0.16f, 0.52f, windPos, windRot, strikePos, strikeRot, hit,
                    out deltaOffset, out deltaRotation);
                return;
            }

            if (type == WeaponType.Bat)
            {
                Vector3 windPos = new Vector3(0.09f, 0.08f, -0.07f);
                Quaternion windRot = Quaternion.Euler(-18f, 28f, -16f);
                Vector3 strikePos = new Vector3(-0.30f, -0.02f, 0.16f);
                Quaternion strikeRot = Quaternion.Euler(42f, -78f, 38f);

                EvaluateSwingCurve(progress, 0.20f, 0.55f, windPos, windRot, strikePos, strikeRot, hit,
                    out deltaOffset, out deltaRotation);
                return;
            }

            deltaOffset = Vector3.zero;
            deltaRotation = Quaternion.identity;
        }

        private static void EvaluateSwingCurve(float progress, float windEnd, float strikeEnd,
            Vector3 windPos, Quaternion windRot, Vector3 strikePos, Quaternion strikeRot, bool hit,
            out Vector3 deltaOffset, out Quaternion deltaRotation)
        {
            if (progress < windEnd)
            {
                float u = SmoothStep(progress / windEnd);
                deltaOffset = Vector3.Lerp(Vector3.zero, windPos, u);
                deltaRotation = Quaternion.Slerp(Quaternion.identity, windRot, u);
            }
            else if (progress < strikeEnd)
            {
                float u = EaseOutCubic((progress - windEnd) / (strikeEnd - windEnd));
                deltaOffset = Vector3.Lerp(windPos, strikePos, u);
                deltaRotation = Quaternion.Slerp(windRot, strikeRot, u);
            }
            else
            {
                float u = SmoothStep((progress - strikeEnd) / (1f - strikeEnd));
                deltaOffset = Vector3.Lerp(strikePos, Vector3.zero, u);
                deltaRotation = Quaternion.Slerp(strikeRot, Quaternion.identity, u);
            }

            // Rebote seco al conectar contra un enemigo para sentir el peso del impacto en la mano.
            if (hit && progress > windEnd && progress < strikeEnd + 0.15f)
            {
                float impactPhase = (progress - windEnd) / (strikeEnd + 0.15f - windEnd);
                float kick = Mathf.Sin(Mathf.Clamp01(impactPhase) * Mathf.PI);
                deltaOffset += new Vector3(0.04f, 0.02f, -0.07f) * kick;
                deltaRotation *= Quaternion.Euler(-10f * kick, 12f * kick, -8f * kick);
            }
        }

        private static float SmoothStep(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        private static float EaseOutCubic(float x)
        {
            x = Mathf.Clamp01(x);
            float inv = 1f - x;
            return 1f - inv * inv * inv;
        }
    }
}
