using System.Collections.Generic;
using Overdrive.Core;
using Overdrive.UI;
using UnityEngine;

namespace Overdrive.Level
{
    /// <summary>
    /// Vista cenital en un modelo con techo (el loft del nivel 3): oculta las mallas que empiezan por encima de la cabeza
    /// del jugador (techo, piso de arriba), así la cámara ve dónde está. En primera persona se ve todo.
    /// Incluye histéresis para evitar parpadeos en las escaleras y un micro-pulso oscuro al cambiar de altura.
    /// </summary>
    public class LoftCutaway : MonoBehaviour
    {
        [SerializeField] private Transform player;
        [SerializeField] private Transform model;
        [Tooltip("Metros sobre los pies del jugador a partir de los cuales una malla se oculta.")]
        [SerializeField] private float headroom = 1.6f;

        private readonly List<Renderer> renderers = new List<Renderer>();
        private bool initialized;
        private float veilAlpha;
        private float veilTarget;

        private const float Margin = 0.22f;
        private const float MaxVeilAlpha = 0.18f;

        private void Start()
        {
            if (model != null) model.GetComponentsInChildren(true, renderers);
        }

        private void LateUpdate()
        {
            if (player == null) return;
            bool showAll = ViewMode.FirstPerson;
            float cut = player.position.y + headroom;
            int changed = 0;

            foreach (Renderer r in renderers)
            {
                if (r == null) continue;
                bool before = r.forceRenderingOff;
                if (showAll)
                {
                    r.forceRenderingOff = false;
                }
                else
                {
                    // Histéresis para evitar que techos o entreplantas parpadeen al subir/bajar rampas.
                    float minY = r.bounds.min.y;
                    if (!initialized) r.forceRenderingOff = minY > cut;
                    else if (before && minY < cut - Margin) r.forceRenderingOff = false;
                    else if (!before && minY > cut + Margin) r.forceRenderingOff = true;
                }
                if (r.forceRenderingOff != before) changed++;
            }

            if (initialized && !showAll && changed >= 3) veilTarget = MaxVeilAlpha;
            initialized = true;

            float dt = Time.unscaledDeltaTime;
            if (veilTarget > 0f)
            {
                veilAlpha = Mathf.MoveTowards(veilAlpha, veilTarget, dt * 3.8f);
                if (veilAlpha >= veilTarget - 0.001f) veilTarget = 0f;
            }
            else if (veilAlpha > 0f)
            {
                veilAlpha = Mathf.MoveTowards(veilAlpha, 0f, dt * 0.9f);
            }
        }

        private void OnGUI()
        {
            if (GameInput.Blocked || veilAlpha <= 0.002f) return;
            NeonHudGraphics.Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0.01f, 0.008f, 0.03f, veilAlpha));
        }

        private void OnDisable()
        {
            veilAlpha = 0f;
            veilTarget = 0f;
            foreach (Renderer r in renderers)
                if (r != null) r.forceRenderingOff = false;
        }
    }
}
