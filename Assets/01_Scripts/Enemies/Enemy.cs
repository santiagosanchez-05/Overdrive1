using System;
using System.Collections.Generic;
using Overdrive.CameraRig;
using Overdrive.Combat;
using Overdrive.Core;
using Overdrive.Weapons;
using UnityEngine;

namespace Overdrive.Enemies
{
    /// <summary>
    /// Cuerpo de un enemigo: recibe golpes, se cae, se levanta y muere.
    /// La IA (fase 4) se apoya en este componente.
    /// </summary>
    [DisallowMultipleComponent]
    public class Enemy : MonoBehaviour
    {
        private static readonly List<Enemy> all = new List<Enemy>();

        [SerializeField] private Transform body;
        [SerializeField] private Collider bodyCollider;
        [SerializeField] private Renderer bodyRenderer;
        [SerializeField] private Material deadMaterial;
        [SerializeField] private float knockdownDuration = 3f;
        [SerializeField] private Transform hand;
        [SerializeField] private WeaponItem weapon;
        [Tooltip("Vida: las balas y golpes en el cuerpo la van quitando; en la cabeza (armas de fuego, cuchillo) mata.")]
        [SerializeField] private float maxHealth = 40f;

        /// <summary>Vida del enemigo pesado (el gordo de la escopeta): aguanta dos cuchillazos (40 + 40).</summary>
        public const float HeavyMaxHealth = 80f;

        /// <summary>Aturdimiento al recibir un golpe cuerpo a cuerpo no letal (cancela su ataque y lo frena).</summary>
        private const float MeleeStaggerDuration = 0.75f;
        private const float BulletStaggerDuration = 0.22f;

        private readonly CombatState state = new CombatState();
        private Material aliveMaterial;
        private float health = -1f;
        private bool isHeavy;
        private float staggerLeft;
        private HeadHitbox headHitbox;
        private EnemyVisual visual;
        private UnityEngine.AI.NavMeshAgent agent;

        // Feedback visual breve al recibir un golpe (destello + sacudida del cuerpo).
        private float hitFlashLeft;
        private bool hitFlashLethal;
        private float flinchLeft;
        private Vector3 flinchLocalAxis;
        private Quaternion flinchBaseRotation = Quaternion.identity;
        private Transform flinchTarget;
        private int lastFeedbackFrame = -1;
        private MaterialPropertyBlock flashBlock;
        private Renderer[] cachedRenderers;
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private const float HitFlashDuration = 0.14f;
        private const float FlinchDuration = 0.18f;

        public float MaxHealth => maxHealth;
        public float Health => health < 0f ? maxHealth : health;
        public bool IsHeavy => isHeavy;
        /// <summary>True mientras el enemigo está aturdido tras recibir un golpe (no puede atacar ni avanzar).</summary>
        public bool IsStaggered => staggerLeft > 0f && state.Posture == Posture.Standing;

        /// <summary>Enemigos activos en la escena.</summary>
        public static IReadOnlyList<Enemy> All => all;

        /// <summary>Se dispara cuando muere cualquier enemigo.</summary>
        public static event Action<Enemy> AnyDied;

        /// <summary>Muerte de cualquier enemigo y cómo murió (para la puntuación).</summary>
        public static event Action<Enemy, KillCause> AnyKilled;

        /// <summary>Derribo de cualquier enemigo y cómo se le derribó (para la puntuación).</summary>
        public static event Action<Enemy, KnockdownCause> AnyKnockedDown;

        public CombatState State => state;
        public Posture Posture => state.Posture;
        public bool IsDead => state.IsDead;
        public float KnockdownDuration => knockdownDuration;
        public Transform Body => body;
        public Collider BodyCollider => bodyCollider;
        public Renderer BodyRenderer => bodyRenderer;
        public Material DeadMaterial => deadMaterial;
        public Transform Hand => hand;
        public WeaponItem Weapon => weapon;

        private void OnEnable() => all.Add(this);

        // El arma con la que empieza se colocó en el editor sin su punto de agarre (Grip): se vuelve a sujetar bien.
        private void Start()
        {
            ApplyHeavyPresetIfNeeded();
            headHitbox = HeadHitbox.Ensure(transform);
            headHitbox.SetActive(state.Posture == Posture.Standing);
            if (weapon != null && weapon.CurrentMode == WeaponItem.Mode.Held && weapon.transform.parent == hand) weapon.AttachTo(hand);
        }
        private void OnDisable() => all.Remove(this);

        private void Update()
        {
            Tick(Time.deltaTime);
            UpdateHitFeedback(Time.deltaTime);
        }

        /// <summary>Avanza el tiempo del derribo y del aturdimiento. Público para simularlo en el editor.</summary>
        public void Tick(float deltaTime)
        {
            if (staggerLeft > 0f) staggerLeft = Mathf.Max(0f, staggerLeft - deltaTime);
            if (state.Tick(deltaTime)) ApplyPosture();
        }

        /// <summary>Aturde brevemente al enemigo: interrumpe su ataque y le impide moverse o contraatacar.</summary>
        public void ApplyStagger(float duration)
        {
            if (state.IsDead || duration <= 0f) return;
            staggerLeft = Mathf.Max(staggerLeft, duration);
        }

        /// <summary>Si lo tiene (el jefe), aguanta golpes antes de caer.</summary>
        private IHitArmor armor;

        private void Awake()
        {
            armor = GetComponent<IHitArmor>();
            visual = GetComponent<EnemyVisual>();
            agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
            ApplyHeavyPresetIfNeeded();
        }

        /// <summary>El enemigo pesado (escopeta) tiene más aguante que el resto: resiste dos cuchillazos.</summary>
        private void ApplyHeavyPresetIfNeeded()
        {
            if (armor != null || weapon == null || weapon.Type != WeaponType.Shotgun) return;
            isHeavy = true;
            if (maxHealth < HeavyMaxHealth)
            {
                maxHealth = HeavyMaxHealth;
                if (health < 0f || health < maxHealth) health = maxHealth;
            }
        }

        /// <summary>Puñetazo o arma lanzada: derriba sin matar.</summary>
        public bool ReceiveKnockdown(KnockdownCause cause = KnockdownCause.Punch)
        {
            if (armor != null && !state.IsDead && armor.ResistKnockdown(cause)) return false;
            if (!state.KnockDown(knockdownDuration)) return false;
            DropWeapon();
            ApplyPosture();
            CameraShake.Shake(0.25f);
            GameSounds.Play(Sound.EnemyFall);
            AnyKnockedDown?.Invoke(this, cause);
            return true;
        }

        /// <summary>Golpe con arma o disparo: mata.</summary>
        public bool ReceiveLethalHit(KillCause cause = KillCause.Other)
        {
            // El golpe cuenta (la bala se gasta) pero el jefe sigue en pie mientras le quede vida.
            if (armor != null && !state.IsDead && armor.AbsorbLethal(cause)) return true;
            if (!state.Kill()) return false;
            OnKilled(cause);
            return true;
        }

        /// <summary>
        /// Impacto con daño: en la cabeza con un arma que mata a la cabeza, muere al instante; si no, pierde
        /// vida y muere al llegar a 0. Derribado en el suelo, cualquier golpe con arma lo remata.
        /// Devuelve true si este impacto lo mató.
        /// </summary>
        public bool ReceiveDamage(float amount, bool head, bool headKills, KillCause cause = KillCause.Other)
        {
            if (state.IsDead) return false;
            // El jefe tiene su propia armadura de golpes.
            if (armor != null) return ReceiveLethalHit(cause) && state.IsDead;
            // El gordo (escopeta) aguanta dos cuchillazos incluso en primera persona si el primer golpe roza la cabeza.
            bool instantHeadKill = head && headKills && !(isHeavy && cause == KillCause.Melee);
            if (state.Posture == Posture.Down || instantHeadKill) return ReceiveLethalHit(cause);
            health = Health - amount;
            if (health <= 0f) return ReceiveLethalHit(cause);
            // Herido: queda aturdido un instante para que no contraataque encima del golpe.
            ApplyStagger(cause == KillCause.Melee ? MeleeStaggerDuration : BulletStaggerDuration);
            CameraShake.Shake(0.14f);
            GameSounds.Play(Sound.Punch);
            BloodSpawner.SpawnAt(transform.position + transform.forward * -0.3f, 0.55f);
            PlayHitFeedback(-transform.forward, lethal: false, head: head);
            return false;
        }

        /// <summary>
        /// Respuesta visual y física inmediata al recibir un impacto (destello en el modelo,
        /// salpicadura 3D a altura de impacto y retroceso breve si sigue en pie).
        /// </summary>
        public void PlayHitFeedback(Vector3 hitDirection, bool lethal, bool head = false)
        {
            if (!Application.isPlaying) return;
            bool freshFrame = lastFeedbackFrame != Time.frameCount;
            lastFeedbackFrame = Time.frameCount;

            Vector3 dir = hitDirection;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) dir = -transform.forward;
            dir.Normalize();

            if (freshFrame)
            {
                Vector3 impactPoint = head ? HitZones.HeadPoint(transform) : HitZones.ChestPoint(transform);
                BloodSpawner.SpawnImpactBurst(impactPoint, dir + Vector3.up * 0.25f, lethal);
            }

            hitFlashLeft = HitFlashDuration;
            hitFlashLethal = lethal;
            ApplyHitFlash(1f);

            // En golpes no letales de pie: empuja ligeramente hacia atrás y sacude el torso para que se note el impacto.
            if (!lethal && state.Posture == Posture.Standing)
            {
                if (freshFrame && agent != null && agent.enabled && agent.isOnNavMesh)
                    agent.Move(dir * 0.26f);

                Transform model = visual != null && visual.ActiveModel != null ? visual.ActiveModel.transform : body;
                if (model != null)
                {
                    if (flinchTarget != model)
                    {
                        RestoreFlinch();
                        flinchTarget = model;
                        flinchBaseRotation = model.localRotation;
                    }
                    Vector3 worldAxis = Vector3.Cross(Vector3.up, dir);
                    Transform parent = model.parent;
                    flinchLocalAxis = parent != null ? parent.InverseTransformDirection(worldAxis).normalized : worldAxis.normalized;
                    flinchLeft = FlinchDuration;
                }
            }
        }

        private void UpdateHitFeedback(float dt)
        {
            if (hitFlashLeft > 0f)
            {
                hitFlashLeft = Mathf.Max(0f, hitFlashLeft - dt);
                ApplyHitFlash(hitFlashLeft / HitFlashDuration);
            }

            if (flinchLeft > 0f || IsStaggered)
            {
                if (flinchLeft > 0f) flinchLeft = Mathf.Max(0f, flinchLeft - dt);
                if (flinchTarget != null)
                {
                    if (state.Posture != Posture.Standing || (flinchLeft <= 0f && !IsStaggered))
                    {
                        RestoreFlinch();
                    }
                    else
                    {
                        float angle;
                        if (flinchLeft > 0f)
                        {
                            float p = flinchLeft / FlinchDuration;
                            angle = Mathf.Sin(p * Mathf.PI) * 18f;
                        }
                        else
                        {
                            // Balanceo suave mientras sigue aturdido para que se note vulnerable.
                            float sway = Mathf.Clamp01(staggerLeft / MeleeStaggerDuration);
                            angle = (7f + Mathf.Sin(Time.time * 22f) * 4f) * sway;
                        }
                        flinchTarget.localRotation = flinchBaseRotation * Quaternion.AngleAxis(angle, flinchLocalAxis);
                    }
                }
            }
        }

        private void ApplyHitFlash(float amount)
        {
            if (cachedRenderers == null || cachedRenderers.Length == 0)
                cachedRenderers = GetComponentsInChildren<Renderer>(true);
            flashBlock ??= new MaterialPropertyBlock();

            Color emission = hitFlashLethal
                ? new Color(2.6f, 0.25f, 0.2f, 1f) * amount
                : new Color(2.1f, 0.55f, 0.35f, 1f) * amount;
            Color tint = Color.Lerp(Color.white, new Color(1f, 0.45f, 0.45f, 1f), amount * 0.65f);

            for (int i = 0; i < cachedRenderers.Length; i++)
            {
                Renderer r = cachedRenderers[i];
                if (r == null || r is ParticleSystemRenderer || r is TrailRenderer) continue;
                if (r.GetComponentInParent<WeaponItem>() != null) continue;
                if (amount <= 0.001f)
                {
                    r.SetPropertyBlock(null);
                    continue;
                }
                r.GetPropertyBlock(flashBlock);
                flashBlock.SetColor(EmissionColorId, emission);
                flashBlock.SetColor(BaseColorId, tint);
                r.SetPropertyBlock(flashBlock);
            }
        }

        private void RestoreFlinch()
        {
            if (flinchTarget != null && state.Posture == Posture.Standing)
                flinchTarget.localRotation = flinchBaseRotation;
            flinchTarget = null;
            flinchLeft = 0f;
        }

        public bool BeginFinish() => state.BeginFinish();

        public void CancelFinish() => state.CancelFinish();

        public bool CompleteFinish()
        {
            if (!state.Finish()) return false;
            OnKilled(KillCause.Finisher);
            return true;
        }

        public void Equip(WeaponItem item)
        {
            weapon = item;
            if (item != null) item.AttachTo(hand);
        }

        /// <summary>Suelta el arma delante de sus pies. Devuelve el arma soltada o null.</summary>
        public WeaponItem DropWeapon()
        {
            if (weapon == null) return null;
            WeaponItem dropped = weapon;
            weapon = null;
            dropped.DropAt(transform.position + transform.forward * 0.7f, transform.eulerAngles.y + 90f);
            return dropped;
        }

        public MeleeTargeting.Target AsTarget() => new MeleeTargeting.Target(transform.position, state.Posture);

        public static void CollectTargets(IReadOnlyList<Enemy> enemies, List<MeleeTargeting.Target> buffer)
        {
            buffer.Clear();
            for (int i = 0; i < enemies.Count; i++) buffer.Add(enemies[i].AsTarget());
        }

        private void OnKilled(KillCause cause)
        {
            RestoreFlinch();
            DropWeapon();
            ApplyPosture();
            BloodSpawner.SpawnAt(transform.position, 1.2f);
            PlayHitFeedback(-transform.forward, lethal: true);
            CameraShake.Shake(0.35f);
            GameSounds.Play(Sound.EnemyFall);
            AnyDied?.Invoke(this);
            AnyKilled?.Invoke(this, cause);
        }

        private void ApplyPosture()
        {
            bool lying = state.Posture != Posture.Standing;
            if (body != null)
            {
                body.localRotation = lying ? Quaternion.Euler(90f, 0f, 0f) : Quaternion.identity;
                body.localPosition = new Vector3(0f, lying ? 0.4f : 0.9f, 0f);
            }
            // En el suelo no bloquea: el jugador puede ponerse encima para rematarlo.
            if (bodyCollider != null) bodyCollider.enabled = !lying;
            if (headHitbox != null) headHitbox.SetActive(!lying);
            if (bodyRenderer != null)
            {
                // Se recuerda el material de vivo para poder volver a él al rebobinar.
                if (aliveMaterial == null) aliveMaterial = bodyRenderer.sharedMaterial;
                Material wanted = state.IsDead && deadMaterial != null ? deadMaterial : aliveMaterial;
                if (wanted != null && bodyRenderer.sharedMaterial != wanted) bodyRenderer.sharedMaterial = wanted;
            }
        }

        /// <summary>Rebobinar: vuelve a la postura y el arma guardadas, sin efectos (ni sangre ni soltar el arma).</summary>
        public void RestoreState(CombatState.Snapshot snapshot, WeaponItem heldWeapon)
        {
            staggerLeft = 0f;
            hitFlashLeft = 0f;
            ApplyHitFlash(0f);
            RestoreFlinch();
            state.Restore(snapshot);
            if (!state.IsDead) health = maxHealth;
            weapon = heldWeapon;
            ApplyPosture();
        }
    }
}
