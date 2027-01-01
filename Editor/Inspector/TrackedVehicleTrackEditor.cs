using UnityEditor;

namespace Jolt.Physics.Editor
{
    /// <summary>Inspector for <see cref="TrackedVehicleTrack"/>, using the standard Jolt inspector layout.</summary>
    [CustomEditor(typeof(TrackedVehicleTrack))]
    [CanEditMultipleObjects]
    public sealed class TrackedVehicleTrackEditor : JoltEditorBase
    {
    }
}
