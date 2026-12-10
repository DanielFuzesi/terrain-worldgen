using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace DanielFuzesi.Terrain.Staging
{
    /// <summary>
    /// Applies a TerrainStagingProfile to the scene: camera, sun, ambient light, the colour ramp shader globals, the
    /// hero framing and the turntable. The subject is the object that turns; subjectSize is its width in metres.
    /// </summary>
    [ExecuteAlways, DefaultExecutionOrder(-100)]
    public sealed class StagingRig : MonoBehaviour
    {
        private static readonly int LowColourId = Shader.PropertyToID("_StagingLowColour");
        private static readonly int HighColourId = Shader.PropertyToID("_StagingHighColour");
        private static readonly int RockColourId = Shader.PropertyToID("_StagingRockColour");
        private static readonly int SnowColourId = Shader.PropertyToID("_StagingSnowColour");
        private static readonly int SideColourId = Shader.PropertyToID("_StagingSideColour");
        private static readonly int RampHeightsId = Shader.PropertyToID("_StagingRampHeights");
        private static readonly int RampSlopesId = Shader.PropertyToID("_StagingRampSlopes");
        private static readonly int ShadeId = Shader.PropertyToID("_StagingShade");

        [SerializeField] private TerrainStagingProfile profile;
        [SerializeField] private Camera stagingCamera;
        [SerializeField] private Light sun;
        [Tooltip("The object the turntable turns and the poses look at. Empty: the rig's own position.")]
        [SerializeField] private Transform subject;
        [Tooltip("Width of the subject in metres. Pose distances and clip planes scale with it.")]
        [SerializeField, Min(1f)] private float subjectSize = 4096f;
        [Tooltip("Place the camera at the profile's hero pose.")]
        [SerializeField] private bool frameCamera = true;
        [Tooltip("Turn the subject in play mode.")]
        [SerializeField] private bool rotateSubject = true;

        private float clock;

        /// <summary>True while a capture runs: the turntable stands still.</summary>
        public static bool CaptureActive { get; internal set; }

        public TerrainStagingProfile Profile => profile;
        public Camera StagingCamera => stagingCamera;
        public Light Sun => sun;
        public Transform Subject => subject;
        public float SubjectSize => subjectSize;

        /// <summary>Sets every reference and option at once (scene builders and tests).</summary>
        public void Configure(TerrainStagingProfile profile, Camera camera, Light sun, Transform subject, float subjectSize,
                              bool frameCamera, bool rotateSubject)
        {
            this.profile = profile;
            stagingCamera = camera;
            this.sun = sun;
            this.subject = subject;
            this.subjectSize = Mathf.Max(1f, subjectSize);
            this.frameCamera = frameCamera;
            this.rotateSubject = rotateSubject;
        }

        private void OnEnable()
        {
            clock = 0f;
            Apply();
        }

        private void Update()
        {
            if (!Application.isPlaying || !rotateSubject || subject == null || CaptureActive || profile == null) return;
            clock += Time.deltaTime;
            SetSubjectYaw(TurntableAngle(profile, clock));
        }

        /// <summary>Applies the profile to the camera, the sun, the render settings and the shader globals.</summary>
        public void Apply()
        {
            if (profile == null || stagingCamera == null) return;

            stagingCamera.clearFlags = CameraClearFlags.SolidColor;
            stagingCamera.backgroundColor = profile.backgroundColour;
            stagingCamera.fieldOfView = profile.fieldOfView;
            stagingCamera.nearClipPlane = profile.nearClipInSubjectSizes * subjectSize;
            stagingCamera.farClipPlane = profile.farClipInSubjectSizes * subjectSize;
            UniversalAdditionalCameraData data = stagingCamera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            data.antialiasingQuality = AntialiasingQuality.High;

            if (sun != null)
            {
                sun.type = LightType.Directional;
                sun.transform.rotation = Quaternion.Euler(profile.sunEuler);
                sun.color = profile.sunColour;
                sun.intensity = profile.sunIntensity;
                sun.shadows = LightShadows.None;
            }

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = profile.ambientColour;
            RenderSettings.fog = false;

            Shader.SetGlobalVector(LowColourId, profile.lowColour.linear);
            Shader.SetGlobalVector(HighColourId, profile.highColour.linear);
            Shader.SetGlobalVector(RockColourId, profile.rockColour.linear);
            Shader.SetGlobalVector(SnowColourId, profile.snowColour.linear);
            Shader.SetGlobalVector(SideColourId, profile.sideColour.linear);
            Shader.SetGlobalVector(RampHeightsId, new Vector4(profile.lowHeight, profile.highHeight, profile.snowStartHeight, profile.snowFullHeight));
            Shader.SetGlobalVector(RampSlopesId, new Vector4(profile.rockSlopeStart, profile.rockSlopeFull, profile.snowSlopeSteep, profile.snowSlopeFlat));
            Shader.SetGlobalVector(ShadeId, new Vector4(profile.shadeMin, profile.shadeMax, 0f, 0f));

            if (frameCamera) PlacePose(profile.heroPose);
            if (rotateSubject && subject != null) SetSubjectYaw(TurntableAngle(profile, 0f));
        }

        /// <summary>Moves the staging camera to a pose around the subject.</summary>
        public void PlacePose(in StagingPose pose)
        {
            if (stagingCamera == null) return;
            Vector3 centre = subject != null ? subject.position : transform.position;
            Vector3 position = PosePosition(centre, subjectSize, pose, out Vector3 target);
            stagingCamera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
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
        public static Vector3 PosePosition(Vector3 subjectPosition, float subjectSize, in StagingPose pose, out Vector3 target)
        {
            float yaw = pose.yawDegrees * Mathf.Deg2Rad;
            float pitch = pose.pitchDegrees * Mathf.Deg2Rad;
            target = subjectPosition + new Vector3(0f, pose.targetHeightInSubjectSizes * subjectSize, 0f);
            var direction = new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch));
            return target + direction * (pose.distanceInSubjectSizes * subjectSize);
        }

        /// <summary>Turntable angle in degrees after the given time in seconds.</summary>
        public static float TurntableAngle(TerrainStagingProfile profile, float seconds) =>
            profile.turntableStartDegrees + profile.turntableDegreesPerSecond * seconds;
    }
}
