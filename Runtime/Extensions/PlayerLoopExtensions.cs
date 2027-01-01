using System;
using UnityEngine.LowLevel;

namespace Jolt.Physics
{
    /// <summary>
    /// Helpers to add and remove custom systems in Unity's player loop. The physics world uses them to run its
    /// step inside FixedUpdate and its interpolation in PreUpdate.
    /// </summary>
    public static class PlayerLoopExtensions
    {
        /// <summary>
        /// Appends <paramref name="systems"/> to the end of the top-level player loop phase whose type is
        /// <paramref name="entryPoint"/>, for example <c>typeof(FixedUpdate)</c>. Does nothing to the loop when
        /// that phase is not found.
        /// </summary>
        public static void Inject(Type entryPoint, params PlayerLoopSystem[] systems)
        {
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();

            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                if (loop.subSystemList[i].type != entryPoint) 
                    continue;

                PlayerLoopSystem system = loop.subSystemList[i];
                PlayerLoopSystem[] subsystems  = system.subSystemList;

                int length = subsystems.Length;

                Array.Resize(ref subsystems, length + systems.Length);

                for (int j = 0; j < systems.Length; j++)
                    subsystems[length + j] = systems[j];

                system.subSystemList    = subsystems;
                loop.subSystemList[i]        = system;
                break;
            }

            PlayerLoop.SetPlayerLoop(loop);
        }

        /// <summary>
        /// Removes every system whose type is in <paramref name="systems"/> from the top-level player loop phase
        /// whose type is <paramref name="entryPoint"/>. Systems that are not there are ignored.
        /// </summary>
        public static void Remove(Type entryPoint, params Type[] systems)
        {
            PlayerLoopSystem loop = PlayerLoop.GetCurrentPlayerLoop();

            for (int i = 0; i < loop.subSystemList.Length; i++)
            {
                if (loop.subSystemList[i].type != entryPoint) continue;

                PlayerLoopSystem system = loop.subSystemList[i];
                PlayerLoopSystem[] subsystems  = system.subSystemList;

                subsystems = Array.FindAll(
                    subsystems, 
                    s => Array.IndexOf(systems, s.type) < 0);

                system.subSystemList = subsystems;
                loop.subSystemList[i]     = system;
                break;
            }

            PlayerLoop.SetPlayerLoop(loop);
        }
    }
}