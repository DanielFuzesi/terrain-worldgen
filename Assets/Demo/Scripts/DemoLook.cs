using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DanielFuzesi.Terrain.Worldgen.Samples
{
    /// <summary>
    /// Background, light, camera framing, turntable and colour ramp of the demo. The values are the shared staging
    /// values of this repository's demos.
    /// </summary>
    [ExecuteAlways, DefaultExecutionOrder(-100)]
    public sealed class DemoLook : MonoBehaviour
    {
        private static readonly int LowColourId = Shader.PropertyToID("_StagingLowColour");
        private static readonly int HighColourId = Shader.PropertyToID("_StagingHighColour");
        private static readonly int RockColourId = Shader.PropertyToID("_StagingRockColour");
        private static readonly int SnowColourId = Shader.PropertyToID("_StagingSnowColour");
        private static readonly int SideColourId = Shader.PropertyToID("_StagingSideColour");
        private static readonly int RampHeightsId = Shader.PropertyToID("_StagingRampHeights");
        private static readonly int RampSlopesId = Shader.PropertyToID("_StagingRampSlopes");
        private static readonly int ShadeId = Shader.PropertyToID("_StagingShade");

        [Header("Scene")]
        [SerializeField] private Camera viewCamera;
        [SerializeField] private Light sun;
        [Tooltip("The object the turntable turns and the camera looks at. Empty: this object's position.")]
        [SerializeField] private Transform subject;
        [Tooltip("Width of the subject in metres. The camera distance and clip planes scale with it.")]
        [SerializeField, Min(1f)] private float subjectSize = 4096f;
        [Tooltip("Place the camera at the hero view.")]
        [SerializeField] private bool frameCamera = true;
        [Tooltip("Turn the subject in play mode.")]
        [SerializeField] private bool rotateSubject = true;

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
        public float nearClipInSubjectSizes = 0.0025f;
        public float farClipInSubjectSizes = 10f;
        [Tooltip("Hero view: compass angle of the camera around the subject, in degrees.")]
        public float heroYawDegrees = 225f;
        [Tooltip("Hero view: camera pitch above the horizon, in degrees.")]
        public float heroPitchDegrees = 28f;
        [Tooltip("Hero view: camera distance in subject sizes.")]
        public float heroDistanceInSubjectSizes = 2.5f;
        [Tooltip("Hero view: height of the point the camera looks at, in subject sizes.")]
        public float heroTargetHeightInSubjectSizes = 0.05f;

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

        private float clock;

        private void OnEnable()
        {
            clock = 0f;
            Apply();
        }

        private void Update()
        {
            if (!Application.isPlaying || !rotateSubject || subject == null) return;
            clock += Time.deltaTime;
            SetSubjectYaw(TurntableAngle(clock));
        }

        /// <summary>Applies the values to the camera, the sun, the render settings and the shader globals.</summary>
        public void Apply()
        {
            if (viewCamera == null) return;

            viewCamera.clearFlags = CameraClearFlags.SolidColor;
            viewCamera.backgroundColor = backgroundColour;
            viewCamera.fieldOfView = fieldOfView;
            viewCamera.nearClipPlane = nearClipInSubjectSizes * subjectSize;
            viewCamera.farClipPlane = farClipInSubjectSizes * subjectSize;
            UniversalAdditionalCameraData data = viewCamera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;

            if (sun != null)
            {
                sun.type = LightType.Directional;
                sun.transform.rotation = Quaternion.Euler(sunEuler);
                sun.color = sunColour;
                sun.intensity = sunIntensity;
                sun.shadows = LightShadows.None;
            }

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = ambientColour;
            RenderSettings.fog = false;

            Shader.SetGlobalVector(LowColourId, lowColour.linear);
            Shader.SetGlobalVector(HighColourId, highColour.linear);
            Shader.SetGlobalVector(RockColourId, rockColour.linear);
            Shader.SetGlobalVector(SnowColourId, snowColour.linear);
            Shader.SetGlobalVector(SideColourId, sideColour.linear);
            Shader.SetGlobalVector(RampHeightsId, new Vector4(lowHeight, highHeight, snowStartHeight, snowFullHeight));
            Shader.SetGlobalVector(RampSlopesId, new Vector4(rockSlopeStart, rockSlopeFull, snowSlopeSteep, snowSlopeFlat));
            Shader.SetGlobalVector(ShadeId, new Vector4(shadeMin, shadeMax, 0f, 0f));

            if (frameCamera) PlaceHero();
            if (rotateSubject && subject != null) SetSubjectYaw(TurntableAngle(0f));
        }

        /// <summary>Moves the camera to the hero view of the subject.</summary>
        public void PlaceHero()
        {
            if (viewCamera == null) return;
            Vector3 centre = subject != null ? subject.position : transform.position;
            Vector3 position = PosePosition(centre, subjectSize, heroYawDegrees, heroPitchDegrees, heroDistanceInSubjectSizes,
                                            heroTargetHeightInSubjectSizes, out Vector3 target);
            viewCamera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
        }

        /// <summary>Turns the subject about world Y.</summary>
        public void SetSubjectYaw(float degrees)
        {
            if (subject != null) subject.rotation = Quaternion.Euler(0f, degrees, 0f);
        }

        /// <summary>
        /// target = subject + (0, targetHeight * S, 0); direction = (sin yaw cos pitch, sin pitch, cos yaw cos pitch);
        /// position = target + direction * distance * S.
        /// </summary>
        public static Vector3 PosePosition(Vector3 subjectPosition, float subjectSize, float yawDegrees, float pitchDegrees,
                                           float distanceInSubjectSizes, float targetHeightInSubjectSizes, out Vector3 target)
        {
            float yaw = yawDegrees * Mathf.Deg2Rad;
            float pitch = pitchDegrees * Mathf.Deg2Rad;
            target = subjectPosition + new Vector3(0f, targetHeightInSubjectSizes * subjectSize, 0f);
            var direction = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
            return target + direction * (distanceInSubjectSizes * subjectSize);
        }

        /// <summary>Turntable angle in degrees after the given time in seconds.</summary>
        public float TurntableAngle(float seconds) => turntableStartDegrees + turntableDegreesPerSecond * seconds;
    }
}
