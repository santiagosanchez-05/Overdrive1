using System;
using System.Collections.Generic;
using Overdrive.CameraRig;
using Overdrive.Core;
using Overdrive.Enemies;
using UnityEngine;

namespace Overdrive.Combat
{
    /// <summary>
    /// Puñetazo: derriba al enemigo de pie más cercano frente al jugador.
    /// La entrada la decide PlayerWeapons (solo se pega puñetazos sin arma).
    /// </summary>
    public class PlayerMelee : MonoBehaviour
    {
        [SerializeField] private Transform fist;
        [SerializeField] private float range = 2.15f;
        [SerializeField] private float halfAngle = 70f;
        [SerializeField] private float cooldown = 0.35f;
        [SerializeField] private float punchVisualTime = 0.12f;

        /// <summary>Alcance y apertura mínimos garantizados en todas las escenas aunque el prefab conserve el valor antiguo.</summary>
        private const float MinEffectiveRange = 2.15f;
        private const float MinEffectiveHalfAngle = 70f;

        public float EffectiveRange => Mathf.Max(range, MinEffectiveRange);
        public float EffectiveHalfAngle => Mathf.Max(halfAngle, MinEffectiveHalfAngle);

        private float cooldownLeft;
        private float punchVisualLeft;
        private Vector3 fistRestPosition;
        private bool fistRestCaptured;

        public Transform Fist => fist;

        /// <summary>Se lanzó un puñetazo (golpee o no a alguien).</summary>
        public event Action Punched;
        public bool CanPunch => cooldownLeft <= 0f;

        private void Update()
        {
            Tick(Time.deltaTime);
            UpdateFistVisual(Time.deltaTime);
        }

        public void ResetForRewind()
        {
            cooldownLeft = 0f;
            punchVisualLeft = 0f;
        }

        /// <summary>Avanza el enfriamiento. Público para simularlo en el editor.</summary>
        public void Tick(float deltaTime)
        {
            cooldownLeft = Mathf.Max(0f, cooldownLeft - deltaTime);
        }

        /// <summary>
        /// Lanza un puñetazo. Devuelve el enemigo golpeado o null si no golpeó a nadie.
        /// Normalmente lo derriba; por la espalda y sin que te haya detectado, lo mata en silencio.
        /// </summary>
        public Enemy TryPunch(IReadOnlyList<Enemy> candidates)
        {
            if (!CanPunch) return null;
            cooldownLeft = cooldown;
            Punched?.Invoke();
            punchVisualLeft = punchVisualTime;

            Enemy enemy = FindBestTarget(candidates);
            if (enemy == null)
            {
                CameraShake.Shake(0.05f);
                GameSounds.Play(Sound.Swing);
                return null;
            }

            GameSounds.Play(Sound.Punch, 1.35f);
            CameraShake.Shake(0.22f);

            var ai = enemy.GetComponent<EnemyAI>();
            if (ai != null && ai.IsUnawareOf(transform.position))
            {
                bool killed = enemy.ReceiveLethalHit(KillCause.Backstab);
                if (killed) Crosshair.ShowHit(true);
                return killed ? enemy : null;
            }
            bool knocked = enemy.ReceiveKnockdown();
            if (knocked) Crosshair.ShowHit(false);
            return knocked ? enemy : null;
        }

        /// <summary>Enemigo de pie más cercano al alcance del puñetazo (sin paredes en medio).</summary>
        public Enemy FindBestTarget(IReadOnlyList<Enemy> candidates)
        {
            if (candidates == null || candidates.Count == 0) return null;
            Vector3 origin = transform.position;
            Vector3 eye = origin + Vector3.up * 1.35f;
            float effRange = EffectiveRange;
            float effAngle = EffectiveHalfAngle;
            Enemy best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < candidates.Count; i++)
            {
                Enemy candidate = candidates[i];
                if (candidate == null || !candidate.isActiveAndEnabled || candidate.Posture != Posture.Standing) continue;
                Vector3 pos = candidate.transform.position;
                if (!MeleeTargeting.InArc(origin, transform.forward, pos, effRange, effAngle)) continue;
                if (!LineOfSight.IsClearFrom(transform, eye, pos + Vector3.up * 1.35f, candidate.transform)) continue;
                float d = MeleeTargeting.FlatDistance(origin, pos);
                if (d < bestDist)
                {
                    best = candidate;
                    bestDist = d;
                }
            }
            return best;
        }

        private void UpdateFistVisual(float deltaTime)
        {
            if (fist == null) return;
            if (!fistRestCaptured)
            {
                fistRestPosition = fist.localPosition;
                fistRestCaptured = true;
            }
            punchVisualLeft = Mathf.Max(0f, punchVisualLeft - deltaTime);
            float push = punchVisualLeft > 0f ? 0.6f : 0f;
            fist.localPosition = fistRestPosition + new Vector3(0f, 0f, push);
        }
    }
}
