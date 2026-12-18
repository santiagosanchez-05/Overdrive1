using Overdrive.Level;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Overdrive.Core
{
    /// <summary>
    /// Reinicio seguro del nivel:
    /// - Muerto: R al instante o ESPACIO tras un breve margen (para no saltarse la pantalla de muerte).
    /// - Nivel completado: R para volver a jugarlo.
    /// - Vivo: no reinicia con una tecla suelta (se hace desde Pausa → Reiniciar nivel con confirmación).
    /// </summary>
    public class LevelRestart : MonoBehaviour
    {
        private const float SpaceGraceAfterDeath = 0.35f;

        private LevelManager level;
        private float deadElapsed;

        private void Update()
        {
            if (level == null) level = FindAnyObjectByType<LevelManager>();
            if (level == null) return;

            LevelState state = level.Progress.State;
            if (state == LevelState.Failed)
            {
                deadElapsed += Time.unscaledDeltaTime;
                bool spacePressed = deadElapsed >= SpaceGraceAfterDeath && !GameInput.Blocked && Input.GetKeyDown(KeyCode.Space);
                if (GameInput.RestartPressed || spacePressed) Restart();
                return;
            }

            deadElapsed = 0f;
            if (state == LevelState.Complete && GameInput.RestartPressed) Restart();
        }

        public static void Restart()
        {
            Time.timeScale = 1f;
            GameInput.Blocked = false;
            Scene scene = SceneManager.GetActiveScene();
            SceneManager.LoadScene(scene.buildIndex >= 0 ? scene.buildIndex : 0);
        }
    }
}
