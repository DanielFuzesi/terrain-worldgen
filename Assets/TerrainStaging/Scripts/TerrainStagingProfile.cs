using UnityEngine;

namespace DanielFuzesi.Terrain.Staging
{
    /// <summary>
    /// Every staging value in one place: background, sun, shading, camera, turntable, colour ramp and capture poses.
    /// The defaults below are the values of TerrainStaging.asset and of STAGING.md; change all three together.
    /// Colours are sRGB.
    /// </summary>
    [CreateAssetMenu(menuName = "Terrain Staging/Profile")]
    public sealed class TerrainStagingProfile : ScriptableObject
    {
        [Header("Background")]
        [Tooltip("Camera clear colour (solid).")]
        public Color backgroundColour = new Color(0.79f, 0.83f, 0.86f, 1f);
        [Tooltip("Flat ambient light.")]
        public Color ambientColour = new Color(0.79f, 0.83f, 0.86f, 1f);

        [Header("Sun")]
        [Tooltip("Directional light rotation in degrees.")]
        public Vector3 sunEuler = new Vector3(50f, 130f, 0f);
        public Color sunColour = new Color(1.00f, 0.97f, 0.92f, 1f);
        public float sunIntensity = 1f;

        [Header("Shading")]
        [Tooltip("Shade factor where the surface faces away from the sun (N.L = 0).")]
        public float shadeMin = 0.62f;
        [Tooltip("Shade factor where the surface faces the sun (N.L = 1).")]
        public float shadeMax = 1.04f;

        [Header("Camera")]
        [Tooltip("Vertical field of view in degrees.")]
        public float fieldOfView = 30f;
        [Tooltip("Vertical field of view in degrees for square (1:1) media captures.")]
        public float squareFieldOfView = 40f;
        public float nearClipInSubjectSizes = 0.0025f;
        public float farClipInSubjectSizes = 10f;
        public StagingPose heroPose = new StagingPose("hero", 225f, 28f, 2.5f, 0.05f);

        [Header("Turntable")]
        [Tooltip("Subject rotation about world Y, degrees per second.")]
        public float turntableDegreesPerSecond = 3f;
        public float turntableStartDegrees = 0f;

        [Header("Colour ramp")]
        public Color lowColour = new Color(184f / 255f, 216f / 255f, 168f / 255f, 1f);
        [Tooltip("Metres.")]
        public float lowHeight = 0f;
        public Color highColour = new Color(206f / 255f, 222f / 255f, 170f / 255f, 1f);
        [Tooltip("Metres.")]
        public float highHeight = 650f;
        public Color rockColour = new Color(190f / 255f, 194f / 255f, 200f / 255f, 1f);
        [Tooltip("Normal Y where rock starts.")]
        public float rockSlopeStart = 0.84f;
        [Tooltip("Normal Y where rock is full.")]
        public float rockSlopeFull = 0.72f;
        public Color snowColour = new Color(246f / 255f, 247f / 255f, 250f / 255f, 1f);
        [Tooltip("Metres.")]
        public float snowStartHeight = 950f;
        [Tooltip("Metres.")]
        public float snowFullHeight = 1100f;
        [Tooltip("Normal Y below which no snow lies.")]
        public float snowSlopeSteep = 0.55f;
        [Tooltip("Normal Y above which snow is full.")]
        public float snowSlopeFlat = 0.75f;
        [Tooltip("Slab walls and floor.")]
        public Color sideColour = new Color(204f / 255f, 209f / 255f, 214f / 255f, 1f);

        [Header("Capture")]
        public int captureWidth = 1920;
        public int captureHeight = 1080;
        [Tooltip("Frames rendered at each pose before the image is read (Time.captureFramerate 60).")]
        public int captureWarmupFrames = 30;
        public StagingPose[] capturePoses =
        {
            new StagingPose("hero", 225f, 28f, 2.5f, 0.05f),
            new StagingPose("opposite", 45f, 28f, 2.5f, 0.05f),
            new StagingPose("top", 180f, 89f, 2.5f, 0.00f),
            new StagingPose("low", 270f, 12f, 2.1f, 0.10f),
        };
    }
}
