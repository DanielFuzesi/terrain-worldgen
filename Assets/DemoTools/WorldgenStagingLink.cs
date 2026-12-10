using System.Collections;
using System.Collections.Generic;
using DanielFuzesi.Terrain.Staging;
using DanielFuzesi.Terrain.Worldgen.Samples;
using UnityEngine;

/// <summary>
/// Connects the staged Floating Patch scene to the staging capture: the capture waits until the patch mesh is built,
/// and capture.json records the patch's fixed values. Writes no files of its own.
/// </summary>
[DefaultExecutionOrder(-2000)]
public sealed class WorldgenStagingLink : MonoBehaviour, IStagingCaptureSource
{
    [SerializeField] private WorldgenPatchDemo patch;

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
