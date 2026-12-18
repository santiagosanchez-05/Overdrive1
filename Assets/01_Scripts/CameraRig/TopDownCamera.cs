using Overdrive.Core;
using Overdrive.Player;
using UnityEngine;

namespace Overdrive.CameraRig
{
    /// <summary>
    /// Cámara cenital ligeramente inclinada que sigue al jugador y se adelanta hacia el mouse.
    /// Jerarquía: CameraRig (este script, sigue al foco) > Shake > Main Camera (offset fijo).
    /// </summary>
    public class TopDownCamera : MonoBehaviour
    {
        [SerializeField] private Transform target;
        [SerializeField] private PlayerAim aim;
        [SerializeField] private Camera cam;
        [SerializeField, Range(45f, 90f)] private float pitch = 70f;
        [SerializeField] private float distance = 20f;
        [SerializeField] private float smoothTime = 0.12f;
        [Tooltip("Suavizado vertical independiente para que subir o bajar escaleras no se note brusco.")]
        [SerializeField] private float verticalSmoothTime = 0.28f;
        [SerializeField] private CameraLookAhead.Settings lookAhead = CameraLookAhead.Settings.Default;

        private Vector3 velocity;
        private float verticalVelocity;

        public Transform Target => target;
        public PlayerAim Aim => aim;
        public Camera Cam => cam;

        /// <summary>Distancia de la cámara (p. ej. más lejos en una sala grande). Cambiarla recoloca la cámara.</summary>
        public float Distance
        {
            get => distance;
            set
            {
                distance = value;
                ApplyCameraOffset();
            }
        }

        private void Awake()
        {
            // La vista en primera persona (tecla V) vive en el mismo rig.
            if (GetComponent<FirstPersonCamera>() == null) gameObject.AddComponent<FirstPersonCamera>();
            // Sangre en la pantalla al morir.
            if (target != null && FindAnyObjectByType<DeathBloodOverlay>() == null)
                new GameObject("DeathBlood").AddComponent<DeathBloodOverlay>().Init(target.GetComponent<PlayerLife>());
            ApplyCameraOffset();
            SnapToTarget();
        }

        private void LateUpdate()
        {
            if (target == null) return;
            Vector3 aimPoint = aim != null && aim.HasAim ? aim.AimPoint : target.position;
            Vector3 focus = CameraLookAhead.ComputeFocus(target.position, aimPoint, GameInput.LookFar, lookAhead);
            Vector3 current = transform.position;
            float nextX = Mathf.SmoothDamp(current.x, focus.x, ref velocity.x, smoothTime);
            float nextZ = Mathf.SmoothDamp(current.z, focus.z, ref velocity.z, smoothTime);
            float nextY = Mathf.SmoothDamp(current.y, focus.y, ref verticalVelocity, verticalSmoothTime);
            transform.position = new Vector3(nextX, nextY, nextZ);
        }

        /// <summary>Coloca la cámara hija para que mire al origen del rig con el ángulo configurado.</summary>
        public void ApplyCameraOffset()
        {
            if (cam == null) return;
            Quaternion rotation = Quaternion.Euler(pitch, 0f, 0f);
            cam.transform.localRotation = rotation;
            cam.transform.localPosition = rotation * new Vector3(0f, 0f, -distance);
        }

        public void SnapToTarget()
        {
            if (target == null) return;
            transform.position = target.position;
            velocity = Vector3.zero;
            verticalVelocity = 0f;
        }
    }
}
