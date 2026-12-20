using UnityEngine;

namespace MountainPlanner.App
{
    /// <summary>
    /// The winter week's caption bar (task 4.10, <c>-winterweek</c>) on a component of its own, enabled only while a
    /// caption shows. Bug Bash 2 BB139: the caption's OnGUI used to sit on <see cref="MountainViewer"/> itself, and Unity
    /// allocates a few hundred bytes every frame for each enabled OnGUI, even one that draws nothing, so every frame of
    /// every game made garbage (as <see cref="ViewerOverlay"/> says).
    /// </summary>
    public sealed class WeekCaptionOverlay : MonoBehaviour
    {
        public MountainViewer Viewer;

        void OnGUI()
        {
            if (Viewer != null) Viewer.DrawWeekCaption();
        }
    }
}
