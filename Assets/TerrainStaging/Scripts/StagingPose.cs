using System;

namespace DanielFuzesi.Terrain.Staging
{
    /// <summary>
    /// A camera pose around the staging subject. Angles in degrees; distance and target height in subject sizes.
    /// Geometry: see StagingRig.PosePosition and STAGING.md.
    /// </summary>
    [Serializable]
    public struct StagingPose
    {
        public string name;
        public float yawDegrees;
        public float pitchDegrees;
        public float distanceInSubjectSizes;
        public float targetHeightInSubjectSizes;

        public StagingPose(string name, float yaw, float pitch, float distance, float targetHeight)
        {
            this.name = name;
            yawDegrees = yaw;
            pitchDegrees = pitch;
            distanceInSubjectSizes = distance;
            targetHeightInSubjectSizes = targetHeight;
        }
    }
}
