using Overdrive.Core;
using UnityEngine;

namespace Overdrive.Combat
{
    /// <summary>
    /// Manchas de sangre en el suelo cuando alguien muere (enemigo o jugador). Cada mancha es un quad con
    /// M_Blood, que recorta una salpicadura de un atlas 2x2; aquí se elige una de las cuatro al azar.
    /// </summary>
    public class BloodSpawner : MonoBehaviour, IRewindable
    {
        [SerializeField] private GameObject bloodPrefab;
        [SerializeField] private int maxSplats = 200;
        [SerializeField] private float spread = 0.6f;
        [Tooltip("Salpicaduras por lado en la textura de M_Blood (atlas 2x2 = 4 manchas distintas).")]
        [SerializeField] private int atlasCells = 2;

        private static MaterialPropertyBlock block;
        private static Material impactParticleMat;

        private static BloodSpawner instance;
        private int spawned;

        public GameObject BloodPrefab => bloodPrefab;
        public int SplatCount => transform.childCount;

        public static BloodSpawner Instance
        {
            get
            {
                if (instance == null) instance = FindAnyObjectByType<BloodSpawner>();
                return instance;
            }
        }

        /// <summary>Guarda cuántas manchas había; al rebobinar se borran las posteriores.</summary>
        public object Capture() => transform.childCount;

        public void Restore(object snapshot)
        {
            int keep = (int)snapshot;
            // Recorrido de longitud fija: en Play Mode Destroy() es diferido y childCount no baja hasta el final del fotograma.
            for (int i = transform.childCount - 1; i >= keep; i--) Remove(transform.GetChild(i).gameObject);
        }

        /// <summary>Mancha grande y un par de salpicaduras alrededor del punto.</summary>
        public static void SpawnAt(Vector3 position, float size = 1f)
        {
            BloodSpawner spawner = Instance;
            if (spawner != null) spawner.Spawn(position, size);
        }

        /// <summary>
        /// Salpicadura 3D inmediata en el punto de impacto (altura de pecho/cabeza), visible tanto en
        /// vista cenital como en primera persona. No depende de prefabs nuevos ni altera el conteo del suelo.
        /// </summary>
        public static void SpawnImpactBurst(Vector3 position, Vector3 direction, bool lethal = false)
        {
            if (!Application.isPlaying) return;
            var go = new GameObject("ImpactBurst");
            go.transform.position = position;
            Vector3 dir = direction.sqrMagnitude > 0.001f ? direction.normalized : Vector3.up;
            go.transform.rotation = Quaternion.LookRotation(dir);

            var ps = go.AddComponent<ParticleSystem>();
            // AddComponent inicia la reproducción por defecto (playOnAwake=true); detener antes de cambiar duration.
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 0.25f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.16f, lethal ? 0.38f : 0.28f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(lethal ? 3.2f : 2.2f, lethal ? 7.5f : 5.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(lethal ? 0.07f : 0.055f, lethal ? 0.16f : 0.12f);
            main.gravityModifier = 1.6f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 32;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(0.95f, 0.06f, 0.12f, 1f),
                new Color(0.55f, 0.01f, 0.04f, 1f));

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, lethal ? (short)20 : (short)12) });

            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = lethal ? 48f : 38f;
            shape.radius = 0.06f;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = GetImpactParticleMaterial();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            ps.Play();
            Destroy(go, 0.6f);
        }

        private static Material GetImpactParticleMaterial()
        {
            if (impactParticleMat != null) return impactParticleMat;
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit")
                ?? Shader.Find("Particles/Standard Unlit")
                ?? Shader.Find("Sprites/Default");
            impactParticleMat = new Material(shader);
            impactParticleMat.name = "M_ImpactBloodParticle";
            if (impactParticleMat.HasProperty("_BaseColor")) impactParticleMat.SetColor("_BaseColor", Color.white);
            if (impactParticleMat.HasProperty("_Color")) impactParticleMat.SetColor("_Color", Color.white);
            return impactParticleMat;
        }

        public void Spawn(Vector3 position, float size)
        {
            if (bloodPrefab == null) return;
            SpawnOne(position, size * Random.Range(1f, 1.4f));
            for (int i = 0; i < 2; i++)
            {
                Vector2 offset = Random.insideUnitCircle * spread * size;
                SpawnOne(position + new Vector3(offset.x, 0f, offset.y), size * Random.Range(0.3f, 0.6f));
            }
            // Borra las más viejas si hay demasiadas (longitud fija, ver Restore).
            int excess = transform.childCount - maxSplats;
            for (int i = excess - 1; i >= 0; i--) Remove(transform.GetChild(i).gameObject);
        }

        private void SpawnOne(Vector3 position, float size)
        {
            if (!GroundProbe.TrySurface(position, out var surface)) return;
            Quaternion rotation = Quaternion.FromToRotation(Vector3.up, surface.normal)
                * Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
            // Reduce las manchas junto a un escalón para que no queden suspendidas sobre el piso inferior.
            bool fits = false;
            for (int attempt = 0; attempt < 6; attempt++)
            {
                if (FitsSurface(surface.point, rotation, size)) { fits = true; break; }
                size *= .6f;
            }
            if (!fits) return;
            // Cada mancha un poco más alta que la anterior para que no parpadeen al solaparse.
            position = surface.point + surface.normal * (0.01f + (spawned % 40) * 0.0005f);
            spawned++;
            GameObject splat = Instantiate(bloodPrefab, position, rotation, transform);
            splat.transform.localScale = Vector3.one * size;
            PickVariant(splat);
        }

        /// <summary>Elige una de las salpicaduras del atlas para esta mancha.</summary>
        private void PickVariant(GameObject splat)
        {
            if (atlasCells <= 1) return;
            Renderer r = splat.GetComponentInChildren<Renderer>();
            if (r == null) return;
            block ??= new MaterialPropertyBlock();
            r.GetPropertyBlock(block);
            int cell = Random.Range(0, atlasCells * atlasCells);
            float s = 1f / atlasCells;
            block.SetVector("_BaseMap_ST", new Vector4(s, s, (cell % atlasCells) * s, (cell / atlasCells) * s));
            r.SetPropertyBlock(block);
        }

        private static bool FitsSurface(Vector3 center, Quaternion rotation, float size)
        {
            for (int x = -1; x <= 1; x++)
                for (int y = -1; y <= 1; y++)
                {
                    if (x == 0 && y == 0) continue;
                    Vector3 corner = center + rotation * new Vector3(x * size * .5f, y * size * .5f, 0f);
                    if (!GroundProbe.TrySurface(corner, out var hit) || Mathf.Abs(hit.point.y - corner.y) > .06f)
                        return false;
                }
            return true;
        }

        /// <summary>
        /// Quita la mancha. Se desengancha primero para que deje de contar como hija ya mismo,
        /// aunque en Play Mode Destroy() no la borre hasta el final del fotograma.
        /// </summary>
        private static void Remove(GameObject go)
        {
            go.transform.SetParent(null, true);
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }
    }
}
