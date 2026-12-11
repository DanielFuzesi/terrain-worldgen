using System.Collections.Generic;

namespace DanielFuzesi.Terrain.Staging
{
    /// <summary>What the showcase animates. Exactly one active implementation per scene, on any GameObject.</summary>
    public interface IStagingShowcaseTarget
    {
        /// <summary>Module name shown by the overlay, for example "Terrain Quadtree". Return a constant.</summary>
        string ShowcaseTitle { get; }

        /// <summary>
        /// 0 is the base state, 1 the full feature. Called from StagingShowcase.Update (execution order -60) only when
        /// the value changes. Must take effect in the frame it is called (no asynchronous work), allocate nothing,
        /// depend only on the value (never on earlier calls) and leave assets unchanged. One blend may drive several
        /// effects; where a blend makes no sense, switch at 0.5.
        /// </summary>
        void SetFeatureBlend(float blend);
    }

    /// <summary>
    /// Optional, on the same component: named still views for screenshots, for example "wireframe-only". A view
    /// combines with SetFeatureBlend rather than overriding it: the showcase keeps calling SetFeatureBlend while a view
    /// is set, and the target decides how the blend shows in that view (for example the wireframe still fades in).
    /// </summary>
    public interface IStagingShowcaseViews
    {
        /// <summary>View names: lower case letters, digits and hyphens.</summary>
        IReadOnlyList<string> ShowcaseViews { get; }

        /// <summary>Switches to a view. null or "" restores the normal view; returns false for an unknown name.</summary>
        bool SetShowcaseView(string view);
    }
}
