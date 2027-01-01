using UnityEngine;

namespace Jolt.Physics.Examples.Ragdolls
{
    /// <summary>
    /// Switches an animation-following <see cref="PhysicsRagdoll"/> between its modes on a timer. After
    /// <see cref="limpAtStep"/> physics steps it goes limp with <c>GoLimp</c>, and after <see cref="recoverAtStep"/> it
    /// blends back to the animation with <c>BlendToAnimation</c>. Outside automated runs the cycle repeats every
    /// <see cref="cycleSteps"/> steps. The L key goes limp and K recovers.
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Ragdolls/Ragdoll Mode Driver")]
    public class RagdollModeDriver : MonoBehaviour
    {
        /// <summary>The ragdoll to switch.</summary>
        public PhysicsRagdoll ragdoll;

        /// <summary>Physics step in the cycle at which the ragdoll goes limp.</summary>
        [Min(1)] public int limpAtStep = 100;

        /// <summary>Physics step in the cycle at which the ragdoll blends back to the animation.</summary>
        [Min(1)] public int recoverAtStep = 250;

        /// <summary>How the ragdoll follows the animation again after recovering.</summary>
        public RagdollDriveMode recoverMode = RagdollDriveMode.Kinematic;

        /// <summary>Seconds GoLimp takes to blend out of the animation.</summary>
        [Min(0f)] public float limpBlend = 0.1f;

        /// <summary>Seconds BlendToAnimation takes to blend back.</summary>
        [Min(0f)] public float recoverBlend = 0.8f;

        /// <summary>Repeat the cycle every this many steps outside automated runs. 0 runs it once.</summary>
        [Tooltip("Repeat the cycle every this many steps outside automated runs. 0 runs it once.")]
        [Min(0)] public int cycleSteps = 400;

        private int _step;

        private void Update()
        {
            if (!ragdoll || !ragdoll.HasRagdoll)
                return;

            if (ExampleInput.GetKeyDown(KeyCode.L))
                ragdoll.GoLimp(limpBlend);

            if (ExampleInput.GetKeyDown(KeyCode.K))
                ragdoll.BlendToAnimation(recoverBlend, recoverMode);
        }

        private void FixedUpdate()
        {
            if (!ragdoll || !ragdoll.HasRagdoll)
                return;

            _step++;
            int t = _step;

            if (cycleSteps > 0 && !ExampleScene.IsAutomatedRun)
                t = (_step - 1) % cycleSteps + 1;

            if (t == limpAtStep)
                ragdoll.GoLimp(limpBlend);
            else if (t == recoverAtStep)
                ragdoll.BlendToAnimation(recoverBlend, recoverMode);
        }
    }
}
