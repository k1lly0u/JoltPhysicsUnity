using UnityEngine;

namespace Jolt.Physics.Examples.Basics
{
    /// <summary>
    /// Base for example scripts that act at a given physics step. Jolt steps at the end of the FixedUpdate phase, so
    /// MonoBehaviour FixedUpdate runs before it. <see cref="OnStep"/> sees the world after <c>completedSteps</c> steps
    /// and its changes apply to the next one. Counting our own FixedUpdates keeps the numbers the same as
    /// the step count of the test bench and the checks' <c>atStep</c>.
    /// </summary>
    public abstract class StepBehaviour : MonoBehaviour
    {
        private int _fixedUpdates;

        /// <summary>Physics steps completed before the current FixedUpdate.</summary>
        protected int CompletedSteps { get; private set; }

        /// <summary>
        /// Counts the step and calls <see cref="OnStep"/>. A subclass that overrides it must call the base method.
        /// </summary>
        protected virtual void FixedUpdate()
        {
            CompletedSteps = _fixedUpdates++;
            if (Jolt.IsInitialized)
                OnStep(CompletedSteps);
        }

        /// <summary>Called every FixedUpdate, before the next physics step.</summary>
        protected abstract void OnStep(int completedSteps);
    }
}
