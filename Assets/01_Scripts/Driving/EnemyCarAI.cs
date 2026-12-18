using Overdrive.CameraRig;
using Overdrive.Core;
using UnityEngine;

namespace Overdrive.Driving
{
    /// <summary>
    /// Camioneta de los dealers sobre la carretera: llega rápido por detrás hasta ponerse a la par del jugador
    /// en su carril lateral, dispara ráfagas cortas esquivables con A/D y da volantazos para embestirlo.
    /// Las camionetas blindadas aguantan más, embisten con más fuerza y disparan ráfagas más peligrosas.
    /// </summary>
    [RequireComponent(typeof(Car))]
    public class EnemyCarAI : MonoBehaviour
    {
        [SerializeField] private Car car;
        [SerializeField] private Car target;
        [SerializeField] private RoadPath road;
        [SerializeField] private float catchUp = 26f;
        [SerializeField] private float hitDamage = 18f;
        [SerializeField] private float push = 8.5f;
        [SerializeField] private float attackTime = 1.65f;
        [SerializeField] private Vector2 cooldownRange = new Vector2(1.45f, 2.85f);

        private int side = 1;
        private float slot;
        private bool armored;
        private int waveIndex;
        private float cooldown;
        private float attackLeft;
        private float touchCooldown;

        // Ráfagas de disparo desde las camionetas (esquivables cambiando de carril).
        private float shootCooldown = 3f;
        private int burstRemaining;
        private float burstTimer;
        private Vector3 lockedAimPoint;
        private static Material enemyTracerMat;

        public Car Car => car;
        public Car Target => target;
        public int Side => side;
        public float Slot => slot;
        public bool Attacking => attackLeft > 0f;
        public float HitDamage => EffectiveHitDamage;
        public float LaneOffset => road != null ? DrivingLogic.LaneOffset(side, road.Width) : 0f;
        public int Hits { get; private set; }

        private float EffectiveHitDamage => Mathf.Max(hitDamage, armored ? 16f : 13f);
        private float EffectivePush => Mathf.Max(push, armored ? 8.5f : 7.5f);
        private float EffectiveCatchUp => Mathf.Max(catchUp, armored ? 22f : 24f);

        /// <summary>Carril (-1 izquierdo, +1 derecho) y sitio respecto al jugador (m por delante, negativo = detrás).</summary>
        public void Setup(Car self, Car player, RoadPath path, int laneSide = 1, float slotAlong = 0f,
            bool isArmored = false, int wave = 0)
        {
            car = self;
            target = player;
            road = path;
            side = laneSide == 0 ? 1 : (int)Mathf.Sign(laneSide);
            slot = slotAlong;
            armored = isArmored;
            waveIndex = Mathf.Max(0, wave);

            // Primera oleada deja un breve respiro inicial; las siguientes embisten y disparan antes.
            float waveFactor = Mathf.Clamp(1f - waveIndex * 0.12f, 0.65f, 1f);
            cooldown = (waveIndex == 0 ? Random.Range(2.4f, 3.6f) : Random.Range(1.4f, 2.5f)) * waveFactor;
            shootCooldown = (armored ? Random.Range(2.0f, 3.0f) : Random.Range(2.6f, 3.8f)) * waveFactor;
            burstRemaining = 0;
            burstTimer = 0f;
        }

        /// <summary>Para las pruebas: embestir ya.</summary>
        public void ForceAttack()
        {
            attackLeft = attackTime;
            cooldown = 0f;
        }

        private void FixedUpdate() => Think(Time.fixedDeltaTime);

        /// <summary>Decide velocidad, lado, disparos y choques con el jugador. Público para simularlo en el editor.</summary>
        public void Think(float dt)
        {
            RailCar me = car != null ? car.Rail : null;
            RailCar player = target != null ? target.Rail : null;
            if (me == null || player == null || car.Destroyed) return;

            float alongGap = me.Along - player.Along;
            float lateralGap = player.Lateral - me.Lateral;
            cooldown -= dt;
            touchCooldown -= dt;

            float waveFactor = Mathf.Clamp(1f - waveIndex * 0.08f, 0.78f, 1f);
            float minCd = Mathf.Min(cooldownRange.x, 1.9f) * waveFactor;
            float maxCd = Mathf.Min(cooldownRange.y, 3.4f) * waveFactor;

            if (attackLeft > 0f)
            {
                attackLeft -= dt;
                if (attackLeft <= 0f) cooldown = Random.Range(minCd, maxCd);
            }
            else if (!target.Destroyed && DrivingLogic.ShouldAttack(alongGap, lateralGap, cooldown))
            {
                attackLeft = attackTime;
            }

            // Velocidad: alcanzar su sitio junto al jugador y quedarse a su ritmo.
            float alongError = player.Along + slot - me.Along;
            if (Attacking) alongError = player.Along - me.Along; // al embestir se pone justo a su altura
            me.Speed = RailLogic.ChaserSpeed(player.Speed, alongError, EffectiveCatchUp);

            // De lado: a su carril, o contra el jugador con un cierre más decidido si embiste.
            float wanted = Attacking ? player.Lateral : LaneOffset;
            float diff = wanted - me.Lateral;
            me.LateralInput = Mathf.Clamp(diff / (Attacking ? 0.85f : 1.1f), -1f, 1f);

            // Ráfagas de disparo desde el carril lateral (solo en Play Mode y a distancia razonable).
            if (Application.isPlaying && !target.Destroyed)
                TickDriveByShooting(dt, alongGap, lateralGap, waveFactor);

            // Choque con el jugador: lo desplaza de lado y, si embestía, hace daño considerable.
            if (touchCooldown <= 0f && RailLogic.Touching(alongGap, lateralGap, me.Length, player.Length, me.Width, player.Width))
            {
                touchCooldown = 0.5f;
                float away = Mathf.Sign(lateralGap == 0f ? -side : lateralGap);
                float shove = EffectivePush;
                player.Nudge(away, shove);
                me.Nudge(-away, shove * 0.85f);
                if (Attacking && !target.Destroyed)
                {
                    target.TakeDamage(EffectiveHitDamage);
                    Hits++;
                    GameSounds.Play(Sound.ThrownHit, 1.1f);
                    CameraShake.Shake(armored ? 0.5f : 0.4f);
                    attackLeft = 0f; // golpe dado: de vuelta a su carril
                    cooldown = Random.Range(minCd, maxCd);
                }
            }
        }

        private void TickDriveByShooting(float dt, float alongGap, float lateralGap, float waveFactor)
        {
            // Nunca dispara si la camioneta no está claramente visible dentro de la pantalla.
            if (!IsVisibleOnScreen())
            {
                burstRemaining = 0;
                return;
            }

            if (burstRemaining > 0)
            {
                burstTimer -= dt;
                if (burstTimer <= 0f)
                {
                    FireDriveByShot();
                    burstRemaining--;
                    burstTimer = 0.18f;
                }
                return;
            }

            shootCooldown -= dt;
            if (shootCooldown > 0f) return;
            if (Mathf.Abs(alongGap) > 24f || Mathf.Abs(lateralGap) > 20f) return;

            // Fija el punto al empezar la ráfaga: lo bastante ajustado para exigir esquivar con A/D.
            float spread = armored ? 1.6f : 2.2f;
            lockedAimPoint = target.transform.position + Vector3.up * 1.2f
                + target.transform.right * Random.Range(-spread, spread);
            burstRemaining = armored ? 3 : 2;
            burstTimer = 0.14f;
            shootCooldown = (armored ? Random.Range(2.1f, 3.1f) : Random.Range(2.6f, 3.8f)) * waveFactor;
        }

        private bool IsVisibleOnScreen()
        {
            Camera cam = Camera.main;
            if (cam == null) return false;
            Vector3 vp = cam.WorldToViewportPoint(transform.position + Vector3.up * 1.2f);
            return vp.z > 0f && vp.x >= 0.06f && vp.x <= 0.94f && vp.y >= 0.06f && vp.y <= 0.94f;
        }

        private void FireDriveByShot()
        {
            Vector3 from = transform.position + Vector3.up * 1.75f;
            // Ligero ajuste (18%) hacia la posición actual: si no te mueves te castiga, si cambias de carril la esquivas.
            float jitter = armored ? 1.1f : 1.5f;
            Vector3 aim = Vector3.Lerp(lockedAimPoint, target.transform.position + Vector3.up * 1.2f, 0.18f)
                + target.transform.right * Random.Range(-jitter, jitter);

            Vector3 dir = aim - from;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) return;
            dir.Normalize();

            float range = 42f;
            Vector3 end = from + dir * range;
            bool hitPlayer = false;

            RaycastHit[] hits = Physics.SphereCastAll(from, 0.22f, dir, range, ~0, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.transform.IsChildOf(transform)) continue;
                end = hit.point;
                Car struck = hit.collider.GetComponentInParent<Car>();
                if (struck != null && struck.IsPlayer && !struck.Destroyed)
                {
                    hitPlayer = true;
                    struck.TakeDamage(armored ? 5f : 4f);
                    CameraShake.Shake(0.14f);
                }
                break;
            }

            GameSounds.Play(Sound.Smg, 0.45f);
            SpawnEnemyTracer(from, end, hitPlayer);
        }

        private static void SpawnEnemyTracer(Vector3 from, Vector3 to, bool hit)
        {
            var go = new GameObject("EnemyCarTracer");
            var line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.widthMultiplier = hit ? 0.19f : 0.13f;
            line.alignment = LineAlignment.View;
            line.sharedMaterial = GetTracerMaterial();
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (hit)
            {
                var spark = new GameObject("HitSpark").AddComponent<Light>();
                spark.transform.SetParent(go.transform, false);
                spark.transform.position = to;
                spark.color = new Color(1f, 0.25f, 0.15f);
                spark.range = 6f;
                spark.intensity = 5f;
            }
            Destroy(go, 0.08f);
        }

        private static Material GetTracerMaterial()
        {
            if (enemyTracerMat != null) return enemyTracerMat;
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit")
                ?? Shader.Find("Sprites/Default");
            enemyTracerMat = new Material(shader);
            enemyTracerMat.name = "M_EnemyCarTracer";
            Color c = new Color(1f, 0.22f, 0.12f, 1f);
            if (enemyTracerMat.HasProperty("_BaseColor")) enemyTracerMat.SetColor("_BaseColor", c);
            if (enemyTracerMat.HasProperty("_Color")) enemyTracerMat.SetColor("_Color", c);
            return enemyTracerMat;
        }
    }
}
