using System.Collections;
using System.Collections.Generic;

namespace DanielFuzesi.Terrain.Staging
{
    /// <summary>Something in the scene that adds files to a capture, for example a heightmap. Found with FindObjectsByType.</summary>
    public interface IStagingCaptureSource
    {
        string CaptureName { get; }    // orders the sources (ordinal) and names them in capture.json
        bool IsReady { get; }          // the capture waits for every source (watchdog 300 s)
        string CaptureError { get; }   // not null: the capture stops with exit code 5
        /// <summary>Writes files for one pose into folder, named poseName + suffix, and adds their names to written.</summary>
        IEnumerator WritePoseFiles(string folder, string poseName, List<string> written);
        /// <summary>One JSON object, deterministic for a given scene: no times, instance ids or paths.</summary>
        string DescribeJson();
    }
}
