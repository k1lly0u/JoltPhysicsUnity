using System.Collections.Generic;
using UnityEngine;
using UnityEngine.LowLevel;
using UnityEngine.PlayerLoop;

namespace Jolt.Physics
{
    /// <summary>
    /// Restores the animated local pose of animation-following ragdolls at the start of each frame, in PreUpdate.
    /// A ragdoll writes its blended pose onto the bones in LateUpdate. Without the restore, bones that the
    /// Animator or a script does not write every frame would feed that pose back in as the next target.
    /// </summary>
    internal static class RagdollAnimationLoop
    {
        private struct JoltRagdollRestoreAnimatedPose { }

        private static readonly List<PhysicsRagdoll> Ragdolls = new();
        private static bool _injected;

        public static void Register(PhysicsRagdoll ragdoll)
        {
            if (!Ragdolls.Contains(ragdoll))
                Ragdolls.Add(ragdoll);

            if (_injected)
                return;

            // Remove first, because with domain reload off a previous session's entry can still be in the loop.
            PlayerLoopExtensions.Remove(typeof(PreUpdate), typeof(JoltRagdollRestoreAnimatedPose));
            PlayerLoopExtensions.Inject(typeof(PreUpdate), new PlayerLoopSystem
            {
                type = typeof(JoltRagdollRestoreAnimatedPose),
                updateDelegate = RestoreAll,
            });

            _injected = true;
        }

        public static void Unregister(PhysicsRagdoll ragdoll) => Ragdolls.Remove(ragdoll);

        private static void RestoreAll()
        {
            for (int i = Ragdolls.Count - 1; i >= 0; i--)
            {
                PhysicsRagdoll ragdoll = Ragdolls[i];
                if (!ragdoll)
                {
                    Ragdolls.RemoveAt(i);
                    continue;
                }

                ragdoll.RestoreAnimatedPose();
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Ragdolls.Clear();
            _injected = false;
        }
    }
}
