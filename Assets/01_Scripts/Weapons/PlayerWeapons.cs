using System;
using System.Collections.Generic;
using Overdrive.CameraRig;
using Overdrive.Combat;
using Overdrive.Core;
using Overdrive.Enemies;
using Overdrive.Player;
using UnityEngine;

namespace Overdrive.Weapons
{
    /// <summary>
    /// Armas del jugador: E recoge o intercambia, clic derecho lanza, clic izquierdo ataca.
    /// Sin arma, el clic izquierdo es un puñetazo.
    /// </summary>
    public class PlayerWeapons : MonoBehaviour
    {
        [SerializeField] private Transform hand;
        [SerializeField] private PlayerLife life;
        [SerializeField] private PlayerFinisher finisher;
        [SerializeField] private PlayerMelee melee;
        [SerializeField] private float pickupRadius = 1.6f;
        [SerializeField] private float swingTime = 0.15f;
        [Tooltip("Arma con la que empieza el nivel (opcional). Se equipa al empezar.")]
        [SerializeField] private WeaponItem startingWeapon;

        private readonly List<WeaponItem> grounded = new List<WeaponItem>();
        private readonly List<Vector3> positions = new List<Vector3>();
        private WeaponItem current;
        private float swingLeft;
        private float activeSwingDuration;
        private bool lastSwingHit;

        public WeaponItem Current => current;
        public Transform Hand => hand;
        public PlayerLife Life => life;
        public PlayerFinisher Finisher => finisher;
        public PlayerMelee Melee => melee;

        /// <summary>Progreso del golpe actual en [0..1], o -1 si no está golpeando.</summary>
        public float SwingProgress => swingLeft > 0f && activeSwingDuration > 0f ? 1f - swingLeft / activeSwingDuration : -1f;

        /// <summary>True si el golpe cuerpo a cuerpo en curso conectó contra un enemigo.</summary>
        public bool LastSwingHit => lastSwingHit;

        /// <summary>Se dio un golpe con un arma cuerpo a cuerpo (golpee o no a alguien).</summary>
        public event Action<WeaponType> Swung;

        private PlayerAim aim;

        /// <summary>Hacia la mira (vista cenital o primera persona).</summary>
        private Vector3 AimDirection => aim != null ? aim.ShotDirection(ShotOrigin) : transform.forward;

        /// <summary>Los disparos y lanzamientos salen del centro del cuerpo, nunca desde dentro de una pared.</summary>
        public Vector3 ShotOrigin => transform.position + Vector3.up * transform.lossyScale.y;

        private void Awake() => aim = GetComponent<PlayerAim>();

        private void Start()
        {
            if (current == null && startingWeapon != null) Equip(startingWeapon);
        }

        private void Update()
        {
            UpdateSwingVisual(Time.deltaTime);
            if (life != null && life.IsDead) return;
            if (finisher != null && finisher.IsFinishing) return;

            if (GameInput.PickupPressed && !Overdrive.Story.NpcDialogue.IsBlockingPickup) TryPickup(WeaponItem.All);
            if (GameInput.ThrowPressed) Throw();

            if (current == null)
            {
                if (GameInput.AttackPressed && melee != null) melee.TryPunch(Enemy.All);
            }
            else
            {
                Attack(GameInput.AttackPressed, GameInput.AttackHeld, Enemy.All);
            }
        }

        /// <summary>Rebobinar: vuelve a llevar el arma guardada (el arma restaura su propia posición).</summary>
        public void RestoreCurrent(WeaponItem weapon)
        {
            current = weapon;
            swingLeft = 0f;
            activeSwingDuration = 0f;
            lastSwingHit = false;
        }

        /// <summary>Recoge el arma del suelo más cercana; si ya lleva una, la deja en su lugar.</summary>
        public WeaponItem TryPickup(IReadOnlyList<WeaponItem> items)
        {
            grounded.Clear();
            positions.Clear();
            foreach (WeaponItem item in items)
            {
                if (item == null || !item.IsOnGround) continue;
                grounded.Add(item);
                positions.Add(item.transform.position);
            }

            int index = PickupLogic.FindNearest(transform.position, positions, pickupRadius);
            if (index < 0) return null;

            WeaponItem picked = grounded[index];
            if (current != null) current.DropAt(picked.transform.position, picked.transform.eulerAngles.y);
            Equip(picked);
            GameSounds.Play(Sound.WeaponChange);
            return picked;
        }

        public void Equip(WeaponItem weapon)
        {
            current = weapon;
            weapon.AttachTo(hand);
        }

        /// <summary>Lanza el arma actual hacia donde mira el jugador.</summary>
        public WeaponItem Throw()
        {
            if (current == null) return null;
            WeaponItem thrown = current;
            current = null;
            // Sale de la mano (si no hay pared en medio) hacia la mira: en primera persona también arriba o abajo.
            Vector3 origin = hand != null && Overdrive.Enemies.LineOfSight.IsClear(ShotOrigin, hand.position, null) ? hand.position : ShotOrigin;
            Vector3 direction = aim != null ? aim.ShotDirection(origin) : transform.forward;
            thrown.Throw(origin, direction, Faction.Player, ViewMode.FirstPerson);
            return thrown;
        }

        /// <summary>Ataca con el arma actual. Devuelve true si golpeó o disparó.</summary>
        public bool Attack(bool pressed, bool held, IReadOnlyList<Enemy> enemies)
        {
            if (current == null) return false;
            WeaponDefinition def = current.Definition;

            if (def.IsMelee)
            {
                if (!pressed || !current.State.TryUse()) return false;
                activeSwingDuration = def.Type == WeaponType.Knife ? 0.22f : Mathf.Max(swingTime, 0.24f);
                swingLeft = activeSwingDuration;
                Swung?.Invoke(def.Type);

                Enemy target = FindMeleeTarget(enemies, def);
                if (target != null)
                {
                    lastSwingHit = true;
                    // Cabeza: en primera persona, si la mira está sobre su cabeza al golpear.
                    bool head = ViewMode.FirstPerson && aim != null && aim.HasAim &&
                                FlatDistance(aim.AimPoint, target.transform.position) < 1f &&
                                HitZones.IsHead(target.transform, aim.AimPoint);
                    // Sonido de impacto del arma solo cuando realmente conecta (más claro y con pegada).
                    GameSounds.Play(def.HitSound, 1.15f);
                    bool killed = target.ReceiveDamage(def.Damage, head, def.HeadKills, KillCause.Melee);
                    target.PlayHitFeedback(transform.forward, killed, head);
                    CameraShake.Shake(killed ? def.Shake * 1.25f : def.Shake);
                    Crosshair.ShowHit(killed);
                }
                else
                {
                    lastSwingHit = false;
                    // Al aire: sonido de barrido y temblor mínimo para diferenciarlo claramente del impacto.
                    GameSounds.Play(Sound.Swing);
                    CameraShake.Shake(0.04f);
                }
                return true;
            }

            bool trigger = def.Automatic ? held : pressed;
            if (!trigger) return false;
            Vector3 origin = FireOrigin();
            Vector3 direction = aim != null ? aim.ShotDirection(origin) : transform.forward;
            // Las balas del jugador van rectas: sin dispersión en armas de una bala; la escopeta abre su abanico.
            float spread = def.Pellets > 1 ? 1f : 0f;
            return current.TryFire(origin, direction, Faction.Player, spreadScale: spread) > 0;
        }

        /// <summary>
        /// Desde dónde sale la bala: la boca del arma, hacia la mira. En vista cenital el disparo es horizontal,
        /// así que va a la altura del cuerpo (pecho de los enemigos) y no a la de la mano: con la mano alta
        /// (animación o un modelo más grande) las balas pasarían por encima de las cabezas.
        /// </summary>
        public Vector3 FireOrigin()
        {
            if (current == null) return ShotOrigin;
            // Primera persona: la bala sale del centro de la vista, justo bajo la mira, y va recta hacia ella
            // (si saliera de la boca del arma, abajo a la derecha, cruzaría la pantalla en diagonal).
            Camera cam = aim != null ? aim.AimCamera : null;
            if (ViewMode.FirstPerson && cam != null)
            {
                Vector3 eye = cam.transform.position + cam.transform.forward * 0.45f - cam.transform.up * 0.05f;
                if (Overdrive.Enemies.LineOfSight.IsClear(ShotOrigin, eye, null)) return eye;
            }
            Vector3 origin = current.ShotOriginFrom(ShotOrigin);
            if (!ViewMode.FirstPerson) origin.y = ShotOrigin.y;
            return origin;
        }

        /// <summary>
        /// Enemigo alcanzable por el ataque cuerpo a cuerpo actual (arma melee o puños), para indicar en la mira
        /// cuándo el golpe va a conectar. Devuelve null con armas de fuego o sin objetivo en alcance.
        /// </summary>
        public Enemy PreviewMeleeTarget()
        {
            if (life != null && life.IsDead) return null;
            if (finisher != null && finisher.IsFinishing) return null;
            if (current == null) return melee != null ? melee.FindBestTarget(Enemy.All) : null;
            WeaponDefinition def = current.Definition;
            if (!def.IsMelee) return null;
            return FindMeleeTarget(Enemy.All, def);
        }

        private Enemy FindMeleeTarget(IReadOnlyList<Enemy> enemies, WeaponDefinition def)
        {
            if (enemies == null || enemies.Count == 0) return null;
            Vector3 origin = transform.position;
            Vector3 eye = origin + Vector3.up * 1.35f;
            Enemy best = null;
            float bestDist = float.MaxValue;
            for (int i = 0; i < enemies.Count; i++)
            {
                Enemy candidate = enemies[i];
                if (candidate == null || !candidate.isActiveAndEnabled) continue;
                Posture posture = candidate.Posture;
                if (posture != Posture.Standing && posture != Posture.Down) continue;
                Vector3 pos = candidate.transform.position;
                if (!MeleeTargeting.InArc(origin, transform.forward, pos, def.MeleeRange, def.MeleeHalfAngle)) continue;
                float targetHeight = posture == Posture.Down ? 0.45f : 1.35f;
                if (!Overdrive.Enemies.LineOfSight.IsClearFrom(transform, eye, pos + Vector3.up * targetHeight, candidate.transform)) continue;
                float d = MeleeTargeting.FlatDistance(origin, pos);
                if (d < bestDist)
                {
                    best = candidate;
                    bestDist = d;
                }
            }
            return best;
        }

        private static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        private void UpdateSwingVisual(float deltaTime)
        {
            if (hand == null) return;
            swingLeft = Mathf.Max(0f, swingLeft - deltaTime);
            float duration = activeSwingDuration > 0f ? activeSwingDuration : swingTime;
            float t = duration > 0f ? 1f - swingLeft / duration : 1f;
            hand.localRotation = swingLeft > 0f ? Quaternion.Euler(0f, Mathf.Lerp(-70f, 70f, t), 0f) : Quaternion.identity;
        }
    }
}
