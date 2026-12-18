using UnityEngine;

namespace Overdrive.CameraRig
{
    /// <summary>Aplica el temblor de cámara moviendo este transform (hijo del rig, padre de la cámara).</summary>
    public class CameraShake : MonoBehaviour
    {
        [SerializeField] private float maxOffset = 0.5f;
        [SerializeField] private float decayPerSecond = 2.5f;
        [SerializeField] private float frequency = 25f;

        private readonly ShakeState state = new ShakeState();
        private static CameraShake active;

        public ShakeState State => state;

        /// <summary>Intensidad actual del temblor (0..1) para que la cámara en primera persona también lo aplique.</summary>
        public static float ActiveIntensity => active != null ? active.state.Intensity : 0f;

        /// <summary>Desplazamiento actual del temblor en espacio local.</summary>
        public static Vector3 ActiveOffset => active != null ? active.currentOffset : Vector3.zero;

        private Vector3 currentOffset;

        /// <summary>Añade temblor a la cámara activa, si existe. Valores típicos: 0.2 golpe, 0.35 disparo.</summary>
        public static void Shake(float amount)
        {
            if (active != null) active.state.Add(amount);
        }

        private void OnEnable() => active = this;

        private void OnDisable()
        {
            if (active == this) active = null;
        }

        private void LateUpdate()
        {
            state.Tick(Time.deltaTime, decayPerSecond);
            float intensity = state.Intensity;
            if (intensity <= 0f)
            {
                currentOffset = Vector3.zero;
                transform.localPosition = Vector3.zero;
                return;
            }
            float t = Time.time * frequency;
            currentOffset = new Vector3(
                (Mathf.PerlinNoise(t, 0f) * 2f - 1f) * maxOffset * intensity,
                (Mathf.PerlinNoise(t + 17f, t) * 2f - 1f) * maxOffset * intensity * 0.45f,
                (Mathf.PerlinNoise(0f, t) * 2f - 1f) * maxOffset * intensity);
            transform.localPosition = new Vector3(currentOffset.x, 0f, currentOffset.z);
        }
    }
}
