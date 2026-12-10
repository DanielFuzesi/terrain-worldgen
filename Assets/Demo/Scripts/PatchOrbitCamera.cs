using UnityEngine;

namespace DanielFuzesi.Terrain.Worldgen.Samples
{
    /// <summary>Slowly orbits a point, looking at it from above. The orbit starts once the patch is built.</summary>
    public sealed class PatchOrbitCamera : MonoBehaviour
    {
        [SerializeField] private Vector3 target = new Vector3(0f, 500f, 0f);
        [SerializeField] private float radius = 11500f;
        [SerializeField] private float height = 6800f;
        [SerializeField] private float degreesPerSecond = 2f;
        [SerializeField] private float startAzimuth = 215f;

        private WorldgenPatchDemo patch;
        private float elapsed;

        private void Start()
        {
            patch = FindFirstObjectByType<WorldgenPatchDemo>();
        }

        private void LateUpdate()
        {
            if (patch == null || patch.IsReady) elapsed += Time.deltaTime;
            float angle = (startAzimuth + degreesPerSecond * elapsed) * Mathf.Deg2Rad;
            transform.position = target + new Vector3(Mathf.Sin(angle) * radius, height, Mathf.Cos(angle) * radius);
            transform.LookAt(target);
        }
    }
}
