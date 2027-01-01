using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics.Examples.Basics
{
    /// <summary>
    /// Saves the whole physics state with Jolt's StateRecorder and restores it later, then checks that the replay
    /// is deterministic. The world simulated again from the saved state must end exactly where it ended the first time.
    /// <para>It saves after <see cref="saveStep"/> steps. After <see cref="saveStep"/> + <see cref="replaySteps"/> steps
    /// it notes every body's position and restores the saved state, so the world jumps back. After another
    /// <see cref="replaySteps"/> steps it compares. K saves now and L restores the last save.</para>
    /// </summary>
    [AddComponentMenu("Jolt/Examples/Basics/State Replay")]
    public class StateReplay : StepBehaviour
    {
        /// <summary>Saves the state once this many physics steps have completed.</summary>
        [Min(0)] public int saveStep = 25;

        /// <summary>Steps to run before restoring, and steps to replay before comparing.</summary>
        [Min(1)] public int replaySteps = 100;

        /// <summary>The bodies whose positions are compared.</summary>
        [Tooltip("Bodies whose positions are compared.")]
        public List<RigidPhysicsBody> bodies = new();

        private StateRecorderImpl _recorder;
        private int _restoreAt = -1, _compareAt = -1;
        private Vector3[] _first, _saved;
        private bool _saveKey, _restoreKey;

        /// <summary>Bytes in the saved state.</summary>
        public long SavedBytes { get; private set; }

        /// <summary>True once RestoreState succeeded. It returns false when the state does not match the world.</summary>
        public bool Restored { get; private set; }

        /// <summary>Largest distance between a body's position right after the restore and at the save.</summary>
        public float RestoreError { get; private set; } = float.NaN;

        /// <summary>Largest distance between a body's position after the replay and after the first run.</summary>
        public float ReplayError { get; private set; } = float.NaN;

        /// <summary>Largest distance any body moved during the replayed steps, which shows the replay was not trivial.</summary>
        public float ReplayTravel { get; private set; } = float.NaN;

        private void Update()
        {
            _saveKey |= ExampleInput.GetKeyDown(KeyCode.K);
            _restoreKey |= ExampleInput.GetKeyDown(KeyCode.L);
        }

        protected override void OnStep(int completedSteps)
        {
            if (completedSteps == saveStep || _saveKey)
            {
                Save();
                _saved = Positions();

                if (completedSteps == saveStep)
                    _restoreAt = completedSteps + replaySteps;
            }

            if (completedSteps == _restoreAt)
            {
                _first = Positions();
                Restore();
                RestoreError = MaxDistance(Positions(), _saved);
                ReplayTravel = MaxDistance(_first, _saved);
                _compareAt = completedSteps + replaySteps;
            }
            else if (_restoreKey && _recorder != null)
            {
                Restore();
            }

            if (completedSteps == _compareAt)
                ReplayError = MaxDistance(Positions(), _first);

            _saveKey = _restoreKey = false;
        }

        private void Save()
        {
            _recorder ??= StateRecorderImpl.Create();
            _recorder.Clear();
            Jolt.PhysicsSystem.SaveState(_recorder, StateRecorderState.All);
            SavedBytes = (long)_recorder.GetDataSize();
        }

        private void Restore()
        {
            // The recorder is a stream, so rewind it to read the saved state from the start.
            _recorder.Rewind();
            Restored = Jolt.PhysicsSystem.RestoreState(_recorder);

            if (!Restored)
                Debug.LogWarning("[Jolt Example] RestoreState failed: the world no longer matches the saved state.", this);
        }

        private Vector3[] Positions()
        {
            Vector3[] result = new Vector3[bodies.Count];
            for (int i = 0; i < bodies.Count; i++)
                result[i] = bodies[i].position;

            return result;
        }

        private static float MaxDistance(Vector3[] a, Vector3[] b)
        {
            float worst = 0f;
            for (int i = 0; i < a.Length; i++)
                worst = Mathf.Max(worst, Vector3.Distance(a[i], b[i]));

            return worst;
        }

        private void OnDestroy()
        {
            // The recorder's memory comes from Jolt's allocator, so free it only while Jolt is running.
            if (Jolt.IsInitialized)
                _recorder?.Dispose();

            _recorder = null;
        }
    }
}
