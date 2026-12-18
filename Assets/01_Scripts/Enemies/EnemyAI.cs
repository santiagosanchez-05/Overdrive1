using Overdrive.CameraRig;
using Overdrive.Combat;
using Overdrive.Core;
using Overdrive.Player;
using Overdrive.Weapons;
using UnityEngine;
using UnityEngine.AI;

namespace Overdrive.Enemies
{
    /// <summary>
    /// IA del enemigo: percibe (cono de visión, paredes, ruido), decide con <see cref="EnemyBrain"/>,
    /// se mueve con NavMeshAgent y ataca. Con armas cuerpo a cuerpo persigue; con armas de fuego dispara a distancia.
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class EnemyAI : MonoBehaviour, IRewindable
    {
        [SerializeField] private Enemy enemy;
        [SerializeField] private NavMeshAgent agent;
        [SerializeField] private PlayerLife player;
        [SerializeField] private Vector3[] patrolPoints = new Vector3[0];

        [Header("Percepción")]
        [SerializeField] private float viewRange = 14f;
        [SerializeField] private float viewHalfAngle = 55f;
        [SerializeField] private float proximity = 1.5f;
        [SerializeField] private float eyeHeight = 1.6f;
        [Tooltip("A esta distancia nota que muere otro enemigo aunque no esté mirando (lo oye caer).")]
        [SerializeField] private float witnessRadius = 4f;

        [Header("Movimiento")]
        [SerializeField] private float walkSpeed = 2.2f;
        [SerializeField] private float chaseSpeed = 5f;
        [SerializeField] private float turnSpeed = 540f;
        [SerializeField] private float repathInterval = 0.2f;

        [Header("Combate")]
        [SerializeField] private float meleeWindup = 0.3f;
        [Tooltip("Puntería (0 = malo, 1 = francotirador). Negativo: se elige al azar al empezar. " +
                 "Los buenos apuntan más a la cabeza y fallan menos.")]
        [SerializeField, Range(-1f, 1f)] private float skill = -1f;
        [SerializeField] private float aimTolerance = 15f;
        [SerializeField] private float retrieveRadius = 10f;
        [SerializeField] private float pickupDistance = 1f;
        [SerializeField] private BrainSettings brainSettings = BrainSettings.Default;

        [Header("Detección gradual")]
        [Tooltip("Segundos para detectarte de cerca (2 m o menos).")]
        [SerializeField] private float detectNearTime = 0.3f;
        [Tooltip("Segundos para detectarte en el límite de su vista.")]
        [SerializeField] private float detectFarTime = 1.8f;
        [SerializeField] private float suspicionDecay = 0.3f;

        private EnemyBrain brain;
        private WeaponItem nearbyWeapon;
        private PlayerLife huntTarget;
        private float huntTimer;
        private float attackCooldown;
        private float windupLeft;
        private bool winding;
        private float repathTimer;
        private bool wasDown;

        public Enemy Enemy => enemy;
        public NavMeshAgent Agent => agent;

        /// <summary>Velocidad al perseguir (el jefe la sube en su segunda fase).</summary>
        public float ChaseSpeed
        {
            get => chaseSpeed;
            set => chaseSpeed = value;
        }
        public PlayerLife Player => player;
        public Vector3[] PatrolPoints => patrolPoints;
        public EnemyBrain Brain => brain ??= new EnemyBrain(transform.position, patrolPoints, brainSettings, Detection);

        private DetectionSettings Detection
        {
            get
            {
                DetectionSettings d = DetectionSettings.Default;
                d.farDistance = viewRange;
                d.nearTime = detectNearTime;
                d.farTime = detectFarTime;
                d.decayPerSecond = suspicionDecay;
                return d;
            }
        }

        // ---------- Rebobinar ----------

        private sealed class Snapshot
        {
            public bool Active;
            public Vector3 Position;
            public Quaternion Rotation;
            public CombatState.Snapshot Combat;
            public WeaponItem Weapon;
            public EnemyBrain.Snapshot Brain;
            public float AttackCooldown;
            public PlayerLife HuntTarget;
        }

        /// <summary>Todo el enemigo (cuerpo, combate, arma e IA): este componente representa al enemigo al rebobinar.</summary>
        public object Capture() => new Snapshot
        {
            Active = gameObject.activeSelf,
            Position = transform.position,
            Rotation = transform.rotation,
            Combat = enemy.State.Capture(),
            Weapon = enemy.Weapon,
            Brain = Brain.Capture(),
            AttackCooldown = attackCooldown,
            HuntTarget = huntTarget,
        };

        public void Restore(object snapshot)
        {
            var s = (Snapshot)snapshot;
            gameObject.SetActive(s.Active);

            if (agent != null && agent.enabled && agent.isOnNavMesh)
            {
                agent.ResetPath();
                agent.Warp(s.Position);
            }
            else
            {
                transform.position = s.Position;
            }
            transform.rotation = s.Rotation;

            enemy.RestoreState(s.Combat, s.Weapon);
            Brain.Restore(s.Brain);
            attackCooldown = s.AttackCooldown;
            huntTarget = s.HuntTarget;
            huntTimer = 0f;
            winding = false;
            windupLeft = 0f;
            repathTimer = 0f;
            nearbyWeapon = null;
            wasDown = s.Combat.Posture != Posture.Standing;
            UpdateHandVisual();
        }

        /// <summary>Nivel de alerta para el indicador (?, !). Derribado o muerto no muestra nada.</summary>
        public Awareness Awareness => enemy.Posture == Posture.Standing ? Brain.Awareness : Awareness.Unaware;

        /// <summary>¿Un golpe desde <paramref name="attacker"/> sería por la espalda y sin que lo haya detectado?</summary>
        public bool IsUnawareOf(Vector3 attacker) =>
            enemy.Posture == Posture.Standing &&
            StealthLogic.IsBackstab(transform.position, transform.forward, attacker, Brain.IsInCombat);
        public bool IsWindingUp => winding;
        public Vector3 EyePosition => transform.position + Vector3.up * eyeHeight;
        private Vector3 ShotOrigin => transform.position + Vector3.up;

        public WeaponKind CurrentWeaponKind
        {
            get
            {
                if (enemy.Weapon == null) return WeaponKind.None;
                return enemy.Weapon.Definition.IsMelee ? WeaponKind.Melee : WeaponKind.Ranged;
            }
        }

        public float AttackRange => enemy.Weapon != null ? enemy.Weapon.Definition.EnemyAttackRange : WeaponDefinition.UnarmedRange;

        private System.Random aimRandom;

        /// <summary>Puntería de este enemigo (0 malo, 1 muy bueno).</summary>
        public float Skill
        {
            get { EnsureAim(); return skill; }
            set => skill = Mathf.Clamp01(value);
        }

        /// <summary>Probabilidad de apuntar a la cabeza: solo los buenos lo intentan a menudo.</summary>
        public float HeadChance => Mathf.Clamp01(Skill * Skill * 0.45f);

        /// <summary>Error de puntería en grados.</summary>
        public float AimError => Mathf.Lerp(7f, 1.2f, Skill);

        private System.Random AimRandom
        {
            get { EnsureAim(); return aimRandom; }
        }

        /// <summary>Cada enemigo tiene su puntería; casi todos son mediocres y pocos son buenos.</summary>
        private void EnsureAim()
        {
            if (aimRandom == null) aimRandom = new System.Random(name.GetHashCode() ^ transform.position.GetHashCode());
            if (skill < 0f) skill = Mathf.Clamp01(0.15f + (float)(aimRandom.NextDouble() * aimRandom.NextDouble()) * 0.85f);
        }

        private void Awake()
        {
            EnsureAim();
            // No se guarda en el prefab: el giro lo controla ApplyRotation.
            if (agent != null) agent.updateRotation = false;
        }

        private void OnEnable()
        {
            NoiseSystem.NoiseMade += OnNoise;
            Enemy.AnyKilled += OnEnemyKilled;
        }

        private void OnDisable()
        {
            NoiseSystem.NoiseMade -= OnNoise;
            Enemy.AnyKilled -= OnEnemyKilled;
        }

        private void OnEnemyKilled(Enemy dead, KillCause cause) => WitnessDeath(dead);

        /// <summary>
        /// Muere otro enemigo: si lo ve (en su cono y sin paredes en medio, o muy cerca), se alerta.
        /// Devuelve true si se ha enterado.
        /// </summary>
        public bool WitnessDeath(Enemy dead)
        {
            if (dead == null || dead == enemy || enemy.Posture != Posture.Standing) return false;
            Vector3 position = dead.transform.position;
            if (!Floors.SameFloor(transform.position, position)) return false;
            if (!VisionLogic.InCone(transform.position, transform.forward, position, viewRange, viewHalfAngle, witnessRadius))
                return false;
            if (!LineOfSight.IsClear(EyePosition, position + Vector3.up * 0.5f, dead.transform)) return false;
            Brain.WitnessDeath(position);
            return true;
        }

        private void OnNoise(Vector3 position, float radius) => HearNoise(position, radius);

        /// <summary>Recibe un ruido; si está dentro del radio y de pie, va a investigarlo.</summary>
        public bool HearNoise(Vector3 position, float radius)
        {
            if (enemy.Posture != Posture.Standing) return false;
            if (!NoiseSystem.CanHear(transform.position, position, radius)) return false;
            Brain.HearNoise(position);
            return true;
        }

        public PlayerLife HuntTarget => huntTarget;

        /// <summary>
        /// Modo caza (refuerzos): sabe aproximadamente dónde está el jugador y va a por él
        /// aunque no lo vea. Al verlo, persigue y ataca como cualquier enemigo.
        /// </summary>
        public void Hunt(PlayerLife target)
        {
            huntTarget = target;
            Brain.SetHunting(true);
            huntTimer = 0f;
            UpdateHunt(0f);
        }

        /// <summary>Cada segundo actualiza el destino hacia la posición actual del jugador.</summary>
        public void UpdateHunt(float deltaTime)
        {
            if (huntTarget == null || huntTarget.IsDead) return;
            huntTimer -= deltaTime;
            if (huntTimer > 0f) return;
            huntTimer = HuntRefresh;
            Brain.HearNoise(huntTarget.transform.position);
        }

        private const float HuntRefresh = 1f;

        /// <summary>Cono de visión + línea de vista: no ve a través de paredes.</summary>
        public bool CanSee(PlayerLife target)
        {
            if (target == null || target.IsDead) return false;
            Vector3 targetPosition = target.transform.position;
            // Solo ve a quien está en su mismo piso (ni a través de huecos ni de la escalera).
            if (!Floors.SameFloor(transform.position, targetPosition)) return false;
            if (!VisionLogic.InCone(transform.position, transform.forward, targetPosition, viewRange, viewHalfAngle, proximity))
                return false;
            return LineOfSight.IsClear(EyePosition, targetPosition + Vector3.up, target.transform);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            attackCooldown = Mathf.Max(0f, attackCooldown - dt);

            if (enemy.Posture != Posture.Standing)
            {
                SetAgentActive(false);
                winding = false;
                wasDown = true;
                UpdateHandVisual();
                return;
            }
            if (wasDown)
            {
                wasDown = false;
                Brain.OnRecovered();
            }
            SetAgentActive(true);
            UpdateHunt(dt);

            // Aturdido tras recibir un golpe: cancela el ataque en curso y frena para no contraatacar encima.
            if (enemy.IsStaggered)
            {
                winding = false;
                windupLeft = 0f;
                attackCooldown = Mathf.Max(attackCooldown, 0.25f);
                if (agent != null && agent.enabled && agent.isOnNavMesh)
                {
                    agent.isStopped = true;
                    if (agent.hasPath) agent.ResetPath();
                }
                UpdateHandVisual();
                return;
            }

            Perception perception = BuildPerception();
            Brain.Tick(dt, perception);
            ApplyMovement(dt);
            ApplyRotation(dt);
            TryPickupWeapon();
            TickAttack(dt);
            UpdateHandVisual();
        }

        private Perception BuildPerception()
        {
            var p = new Perception
            {
                SelfPosition = transform.position,
                CanSeePlayer = CanSee(player),
                PlayerPosition = player != null ? player.transform.position : Vector3.zero,
                PlayerDead = player == null || player.IsDead,
                Weapon = CurrentWeaponKind,
                AttackRange = AttackRange,
            };

            nearbyWeapon = enemy.Weapon == null ? FindNearbyWeapon() : null;
            p.HasNearbyWeapon = nearbyWeapon != null;
            if (nearbyWeapon != null) p.NearbyWeaponPosition = nearbyWeapon.transform.position;
            return p;
        }

        private WeaponItem FindNearbyWeapon()
        {
            WeaponItem best = null;
            float bestDistance = retrieveRadius;
            foreach (WeaponItem item in WeaponItem.All)
            {
                if (!item.IsOnGround || !Floors.SameFloor(transform.position, item.transform.position)) continue;
                float distance = EnemyBrain.FlatDistance(transform.position, item.transform.position);
                if (distance > bestDistance) continue;
                best = item;
                bestDistance = distance;
            }
            return best;
        }

        private void ApplyMovement(float dt)
        {
            if (!agent.enabled || !agent.isOnNavMesh) return;
            agent.speed = Brain.State == AIState.Idle || Brain.State == AIState.Patrol ? walkSpeed : chaseSpeed;

            if (Brain.HasMoveTarget && !winding)
            {
                repathTimer -= dt;
                if (repathTimer > 0f && agent.hasPath) return;
                repathTimer = repathInterval;
                agent.isStopped = false;
                agent.SetDestination(Brain.MoveTarget);
            }
            else if (agent.hasPath)
            {
                agent.ResetPath();
            }
        }

        private void ApplyRotation(float dt)
        {
            Vector3 direction = Brain.HasLookTarget
                ? Brain.LookTarget - transform.position
                : (agent.enabled ? agent.desiredVelocity : Vector3.zero);
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.01f) return;
            Quaternion target = Quaternion.LookRotation(direction, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * dt);
        }

        private void TryPickupWeapon()
        {
            if (Brain.State != AIState.Retrieve || nearbyWeapon == null) return;
            if (EnemyBrain.FlatDistance(transform.position, nearbyWeapon.transform.position) > pickupDistance) return;
            enemy.Equip(nearbyWeapon);
            nearbyWeapon = null;
        }

        private void TickAttack(float dt)
        {
            if (winding)
            {
                windupLeft -= dt;
                if (windupLeft > 0f) return;
                winding = false;
                PerformMeleeHit();
                return;
            }

            if (!Brain.WantsAttack || attackCooldown > 0f || player == null) return;
            if (!IsFacing(player.transform.position, aimTolerance)) return;

            if (CurrentWeaponKind == WeaponKind.Ranged)
            {
                if (FireAt(player) > 0) attackCooldown = enemy.Weapon.Definition.EnemyAttackInterval;
            }
            else
            {
                winding = true;
                windupLeft = meleeWindup;
                // Al preparar el golpe suena el barrido al aire; el impacto del arma suena solo si realmente conecta.
                GameSounds.Play(Sound.Swing);
                float interval = enemy.Weapon != null ? enemy.Weapon.Definition.EnemyAttackInterval : WeaponDefinition.UnarmedEnemyInterval;
                attackCooldown = meleeWindup + interval;
            }
        }

        public bool IsFacing(Vector3 point, float tolerance)
        {
            Vector3 to = point - transform.position;
            to.y = 0f;
            return to.sqrMagnitude < 0.0001f || Vector3.Angle(transform.forward, to) <= tolerance;
        }

        /// <summary>Golpe cuerpo a cuerpo (arma o puños): mata al jugador si está al alcance y delante.</summary>
        public bool PerformMeleeHit()
        {
            if (player == null || player.IsDead) return false;
            WeaponDefinition def = enemy.Weapon != null ? enemy.Weapon.Definition : null;
            float range = def != null && def.IsMelee ? (def.EnemyMeleeRange > 0f ? def.EnemyMeleeRange : def.MeleeRange) : WeaponDefinition.UnarmedRange;
            float halfAngle = def != null && def.IsMelee ? def.MeleeHalfAngle : WeaponDefinition.UnarmedHalfAngle;

            Vector3 target = player.transform.position;
            if (!MeleeTargeting.InArc(transform.position, transform.forward, target, range, halfAngle)) return false;
            if (!LineOfSight.IsClear(ShotOrigin, target + Vector3.up, player.transform)) return false;
            CameraShake.Shake(0.3f);
            GameSounds.Play(def != null && def.IsMelee ? def.HitSound : Sound.Punch);
            // Golpe a la cabeza según su habilidad: solo el cuchillo mata así; el bate y los puños quitan vida.
            bool head = AimRandom.NextDouble() < HeadChance;
            float damage = def != null && def.IsMelee ? def.Damage : WeaponDefinition.UnarmedDamage;
            bool headKills = def != null && def.IsMelee && def.HeadKills;
            player.TakeHit(damage, head, headKills);
            return true;
        }

        /// <summary>Dispara al objetivo con su arma de fuego, sin gastar munición. Devuelve los proyectiles disparados.</summary>
        public int FireAt(PlayerLife target, System.Collections.Generic.List<Projectile> spawned = null)
        {
            if (target == null || CurrentWeaponKind != WeaponKind.Ranged) return 0;
            Vector3 origin = enemy.Weapon.ShotOriginFrom(ShotOrigin); // boca del arma
            // Apunta al pecho o, si es bueno, a veces a la cabeza; y falla más o menos según su habilidad.
            bool head = AimRandom.NextDouble() < HeadChance;
            Vector3 aimPoint = head ? HitZones.HeadPoint(target.transform) : HitZones.ChestPoint(target.transform);
            Vector3 direction = aimPoint - origin;
            float error = AimError;
            float yawError = ((float)AimRandom.NextDouble() * 2f - 1f) * error;
            float pitchError = ((float)AimRandom.NextDouble() * 2f - 1f) * error * 0.6f;
            Vector3 side = Vector3.Cross(Vector3.up, direction).normalized;
            direction = Quaternion.AngleAxis(yawError, Vector3.up) * Quaternion.AngleAxis(pitchError, side) * direction;
            return enemy.Weapon.TryFire(origin, direction, Faction.Enemy, spawned, consumeAmmo: false);
        }

        private void SetAgentActive(bool active)
        {
            if (agent == null || agent.enabled == active) return;
            agent.enabled = active;
        }

        private void UpdateHandVisual()
        {
            if (enemy.Hand == null) return;
            enemy.Hand.localRotation = winding ? Quaternion.Euler(0f, -70f, 0f) : Quaternion.identity;
        }
    }
}
