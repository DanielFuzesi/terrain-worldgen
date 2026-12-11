using System.Collections;
using System.Collections.Generic;
using DanielFuzesi.Terrain.Staging;
using DanielFuzesi.Terrain.Worldgen.Samples;
using UnityEngine;

/// <summary>
/// Connects the staged Floating Patch scene to the staging capture: the capture waits until the patch mesh is built,
/// and capture.json records the patch's fixed values. Writes no files of its own. Also drives the patch's Feature Blend
/// for the staging showcase: 0 the plain geology, 1 the generated biomes.
/// </summary>
[DefaultExecutionOrder(-2000)]
public sealed class WorldgenStagingLink : MonoBehaviour, IStagingCaptureSource, IStagingShowcaseTarget
{
    [SerializeField] private WorldgenPatchDemo patch;

    public string ShowcaseTitle => "Terrain Worldgen";

    // Shader only: a property block on the patch, takes effect this frame, allocates nothing, depends only on the value.
    public void SetFeatureBlend(float blend)
    {
        if (patch != null) patch.FeatureBlend = blend;
    }

    public string CaptureName => "WorldgenDemo";
    public bool IsReady => patch != null && patch.IsReady;
    public string CaptureError => patch == null || !patch.isActiveAndEnabled ? "no enabled WorldgenPatchDemo in the scene" : null;

    public IEnumerator WritePoseFiles(string folder, string poseName, List<string> written)
    {
        yield break;
    }

    public string DescribeJson()
    {
        if (patch == null) return "{\"name\":\"FloatingPatch\"}";
        return "{\"name\":\"FloatingPatch\",\"seedRoot\":" + patch.SeedRoot.ToString(System.Globalization.CultureInfo.InvariantCulture)
               + ",\"patchSize\":" + patch.PatchSize.ToString("R", System.Globalization.CultureInfo.InvariantCulture)
               + ",\"resolution\":" + patch.Resolution.ToString(System.Globalization.CultureInfo.InvariantCulture) + "}";
    }
}
