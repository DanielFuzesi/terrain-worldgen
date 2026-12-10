using UnityEngine;

namespace DanielFuzesi.Terrain.Worldgen.Samples
{
    /// <summary>Flies the camera straight over the terrain at a fixed height, looking slightly down.</summary>
    public sealed class BridgeDemoFlyCamera : MonoBehaviour
    {
        [Tooltip("Flight height in metres.")]
        [SerializeField] private float altitude = 2600f;
        [Tooltip("Compass heading in degrees.")]
        [SerializeField] private float heading = 30f;
        [Tooltip("Forward speed in metres per second.")]
        [SerializeField, Min(0f)] private float speed = 60f;
        [Tooltip("Downward pitch in degrees.")]
        [SerializeField] private float pitchDegrees = 18f;

        private void Update()
        {
            Quaternion yaw = Quaternion.Euler(0f, heading, 0f);
            Vector3 position = transform.position + yaw * Vector3.forward * (speed * Time.deltaTime);
            position.y = altitude;
            transform.SetPositionAndRotation(position, yaw * Quaternion.Euler(pitchDegrees, 0f, 0f));
        }
    }
}
