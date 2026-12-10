namespace DanielFuzesi.Terrain.Worldgen
{
    /// <summary>
    /// A scene object that renders terrain from the generated definitions. The editor tools read the height
    /// range and finest texel from it, and ask it to regenerate after Generate in Play mode.
    /// </summary>
    public interface IWorldgenHost
    {
        float MaxTerrainHeight { get; }   // metres; values above 0 count as set
        float FinestTexel { get; }        // metres between the finest height samples
        void RequestRegenerate();
    }
}
