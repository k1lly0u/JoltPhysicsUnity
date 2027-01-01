using System;
using System.Threading;
using Jolt.Physics.Characters;
using Jolt.Physics.Configuration;
using UnityEngine;

namespace Jolt.Physics
{
    /// <summary>
    /// Owns the Jolt physics world. [DefaultExecutionOrder(-32000)] forces this component's Awake to
    /// run before every other component's, so the physics system is up and running by the time
    /// bodies, shapes and constraints initialize. -32000 is the lowest order Unity's inspector
    /// exposes, so nothing authored there can run earlier.
    /// <para>The first Jolt component to wake creates the world from its configuration and owns it.
    /// While the owner is alive, for example in an additively loaded scene or on a DontDestroyOnLoad
    /// object, other Jolt components are ignored. When the owner is destroyed because its scene unloads,
    /// the world keeps running so the bodies being unloaded with it can remove themselves. The next Jolt
    /// component to wake replaces the world with its own configuration once no bodies remain in it.</para>
    /// <para>The world shuts down when play mode ends, when the player quits, or through
    /// <see cref="Shutdown"/>. <see cref="Initialize"/> creates a world without a component. When the
    /// first scene has no Jolt component, the world starts automatically from the project configuration
    /// unless its Auto Create World setting is off.</para>
    /// </summary>
    [DefaultExecutionOrder(-32000)]
    [HelpURL(JoltDocumentation.ComponentsUrl + "Jolt.html")]
    public class Jolt : MonoBehaviour
    {
        [SerializeField]
        private JoltConfiguration configuration;

        private static SynchronizationContext _mainThread;
        private static bool _isShuttingDown;
        private static bool _nativeInitialized;
        private static PhysicsWorld  _physicsWorld;
        private static JoltConfiguration _activeConfiguration;

        // The component whose scene owns the running world. Null when the world was created through
        // Initialize() or when its owner has been destroyed.
        private static Jolt _owner;

        /// <summary>The configuration of the running world, or the one the next world would use.</summary>
        public static JoltConfiguration Configuration
        {
            get
            {
                if (_physicsWorld != null && _activeConfiguration)
                    return _activeConfiguration;

                if (_owner && _owner.configuration)
                    return _owner.configuration;

                // Editor scripts read the configuration outside of play mode too. Without a running world,
                // use the Jolt component in the scene.
                Jolt instance = FindFirstObjectByType<Jolt>();
                if (instance && instance.configuration)
                    return instance.configuration;

                // Otherwise search the Resources folder and the asset database, or fall back to defaults.
                return JoltConfiguration.LoadOrDefault(true);
            }
        }

        /// <summary>The running physics world, or null when Jolt is not initialized.</summary>
        public static PhysicsWorld PhysicsWorld => _physicsWorld;

        /// <summary>
        /// The native Jolt PhysicsSystem of the running world. Throws InvalidOperationException when Jolt is not
        /// initialized, so check <see cref="IsInitialized"/> first if that can happen.
        /// </summary>
        public static PhysicsSystem PhysicsSystem
            => _physicsWorld?.PhysicsSystem
               ?? throw new InvalidOperationException("Jolt has not been initialized. Add a Jolt component to the scene or call Jolt.Initialize().");

        /// <summary>
        /// The scratch memory allocator the world steps with. Pass it to Jolt calls that ask for one. Throws
        /// InvalidOperationException when Jolt is not initialized.
        /// </summary>
        public static TempAllocator TempAllocator
            => _physicsWorld?.TempAllocator
               ?? throw new InvalidOperationException("Jolt has not been initialized. Add a Jolt component to the scene or call Jolt.Initialize().");

        /// <summary>True while a physics world is running and not in the middle of shutting down.</summary>
        public static bool IsInitialized => _physicsWorld is { IsInitialized: true } && !_isShuttingDown;

        /// <summary>
        /// Raised as soon as the <see cref="PhysicsWorld"/> is created and ready for use, but before any physics threads have started.
        /// </summary>
        public static event Action OnInitialized;

        /// <summary>Raised at the start of <see cref="Shutdown"/>, before the <see cref="PhysicsWorld"/> is disposed
        /// and the native subsystem is torn down. Subscribe to invalidate cached native handles, such as lazily
        /// allocated filter instances, before they become stale.</summary>
        public static event Action OnShutdown;

        #region Component Life Cycle

        private void Awake()
        {
            if (_physicsWorld != null)
            {
                if (_owner && _owner != this)
                {
                    // A DontDestroyOnLoad Jolt or one in another loaded scene already owns the world.
                    if (configuration && configuration != _activeConfiguration)
                        Debug.LogWarning($"[Jolt] '{name}' (scene '{gameObject.scene.name}') was ignored: the world is already " +
                                         $"running with configuration '{NameOf(_activeConfiguration)}', owned by '{_owner.name}' " +
                                         $"(scene '{_owner.gameObject.scene.name}'). Only one Jolt world exists at a time.", this);

                    return;
                }

                // The owner is gone because its scene unloaded, or the world was created through Initialize().
                // Objects still in the world belong to scenes that stay loaded, so the world can only be
                // replaced once it is empty.
                uint remainingBodies = _physicsWorld.PhysicsSystem.GetNumBodies();
                int remainingComponents = CountWorldComponents(out UnityEngine.Object example);

                if (remainingBodies > 0 || remainingComponents > 0)
                {
                    if (configuration && configuration != _activeConfiguration)
                        Debug.LogWarning($"[Jolt] Configuration '{NameOf(configuration)}' on '{name}' was not applied: " +
                                         $"{remainingBodies} bodies and {remainingComponents} physics components from other " +
                                         $"loaded scenes (e.g. '{(example ? example.name : "?")}') are still in the world, which " +
                                         $"keeps running with '{NameOf(_activeConfiguration)}'. Destroy them, or call " +
                                         "Jolt.Shutdown() before they are created, to start a fresh world.", this);

                    _owner = this;
                    return;
                }

                Shutdown();
            }

            if (Initialize(configuration))
                _owner = this;
        }

        private void OnDestroy()
        {
            // Leave the world running. The rest of this scene is being destroyed too and removes its
            // bodies from it. The next Jolt to wake, the end of play mode, or Shutdown() tears it down.
            if (_owner == this)
                _owner = null;
        }

        #endregion

        #region World Life Cycle

        /// <summary>
        /// Creates the physics world without a <see cref="Jolt"/> component, for example from tests or a
        /// bootstrap script. Uses <paramref name="config"/>, or the project configuration when null.
        /// Returns true when a world is running afterwards, including when one already was.
        /// </summary>
        public static bool Initialize(JoltConfiguration config = null)
        {
            if (_physicsWorld != null)
            {
                if (config && config != _activeConfiguration)
                    Debug.LogWarning($"[Jolt] Initialize ignored configuration '{NameOf(config)}': the world is already running " +
                                     $"with '{NameOf(_activeConfiguration)}'. Call Jolt.Shutdown() first.");

                return true;
            }

            // With no world running, a component that still holds a world object got it from a world that
            // is gone. Destroying it under a new world would remove or free whatever reuses that slot there,
            // which corrupts the world, so refuse to start one until those components are gone.
            int stale = CountWorldComponents(out UnityEngine.Object example);
            if (stale > 0)
            {
                Debug.LogError($"[Jolt] Cannot start a new world: {stale} physics component(s) (e.g. '{example.name}') still " +
                               "hold bodies, constraints or characters from the previous world. Destroy them " +
                               "(DestroyImmediate, or unload their scene) before starting a new one.", example);

                return false;
            }

            _isShuttingDown = false;

            // The native library outlives the managed domain in the Editor, so it may still be up.
            if (!JoltNative.IsInitialized() && !JoltNative.Initialize())
            {
                Debug.LogError("[Jolt] Failed to initialize Jolt Physics.");
                return false;
            }

            _nativeInitialized = true;

            // Captured before any physics threads spin up.
            _mainThread = SynchronizationContext.Current;

            // Installed before the world exists so asserts raised while it is created are logged.
            SetupTraceHandler();
            SetupAssertHandler();

            if (!config)
                config = JoltConfiguration.LoadOrDefault();

            try
            {
                _physicsWorld = new PhysicsWorld(config);
            }
            catch (Exception ex)
            {
                Debug.LogException(ex);
                Debug.LogError("[Jolt] Failed to create the physics world.");
                _physicsWorld = null;
                ShutdownNative();
                return false;
            }

            _activeConfiguration = config;

            try { OnInitialized?.Invoke(); }
            catch (Exception ex) { Debug.LogException(ex); }

            return true;
        }

        /// <summary>
        /// Destroys the physics world and every body, constraint and character in it, then shuts the
        /// native library down. <see cref="OnShutdown"/> is raised first. Components that are still
        /// alive keep handles into the destroyed world, so destroy or unload them before the next
        /// world starts. Loading the next scene does this. Does nothing when Jolt is not running.
        /// </summary>
        public static void Shutdown()
        {
            if (_physicsWorld == null && !_nativeInitialized)
                return;

            _isShuttingDown = true;

            // Lets listeners such as PhysicsCharacterFilters drop cached native handles before they are torn down.
            try { OnShutdown?.Invoke(); }
            catch (Exception ex) { Debug.LogException(ex); }

            try { _physicsWorld?.Dispose(); }
            catch (Exception ex) { Debug.LogException(ex); }

            _physicsWorld = null;
            _activeConfiguration = null;
            _owner = null;

            ShutdownNative();

            _isShuttingDown = false;
        }

        /// <summary>
        /// <see cref="Shutdown"/> followed by <see cref="Initialize"/>, for resetting the world between
        /// tests. Uses <paramref name="config"/>, or the configuration of the world being replaced when null.
        /// </summary>
        public static bool Reinitialize(JoltConfiguration config = null)
        {
            if (!config)
                config = _activeConfiguration;

            Shutdown();
            return Initialize(config);
        }

        private static void ShutdownNative()
        {
            if (!_nativeInitialized)
                return;

            JoltNative.SetTraceHandler(null);
            JoltNative.SetAssertFailureHandler(null);
            JoltNative.Shutdown();
            _nativeInitialized = false;
        }

        // Counts live bodies, constraints, characters and ragdolls that hold an object in the world.
        private static int CountWorldComponents(out UnityEngine.Object first)
        {
            int count = 0;
            first = null;
            Count<PhysicsBody>(c => c.IsValid, ref count, ref first);
            Count<PhysicsConstraint>(c => c.HasConstraint, ref count, ref first);
            Count<PhysicsCharacterBase>(c => c.HasCharacter, ref count, ref first);
            Count<PhysicsRagdoll>(c => c.HasRagdoll, ref count, ref first);
            return count;
        }

        private static void Count<T>(Func<T, bool> holdsWorldObject, ref int count, ref UnityEngine.Object first)
            where T : UnityEngine.Object
        {
            foreach (T component in FindObjectsByType<T>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (!holdsWorldObject(component))
                    continue;

                if (!first)
                    first = component;

                count++;
            }
        }

        private static string NameOf(JoltConfiguration config) => config ? config.name : "<default>";

        // With domain reload disabled, statics survive from the previous play session. Runs before any
        // scene loads, so a world left over from edit mode or a previous session is torn down before this
        // session starts. That raises OnShutdown, which clears the body, shape and query registries.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            Shutdown();

            _owner = null;
            _activeConfiguration = null;
            _isShuttingDown = false;
            _mainThread = null;

#if !UNITY_EDITOR
            Application.quitting -= Shutdown;
            Application.quitting += Shutdown;
#endif
        }

        // Physics works without a Jolt component. When the first scene has none, the world starts from the
        // project configuration in Project Settings > Jolt Physics. Runs after ResetStaticState, which uses
        // SubsystemRegistration, once the first scene's objects are loaded but before any Awake. A scene loaded
        // later with its own Jolt component replaces this world once it is empty, as Awake describes.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void AutoInitialize()
        {
            if (_physicsWorld != null)
                return;

            if (FindAnyObjectByType<Jolt>(FindObjectsInactive.Include))
                return;

            JoltConfiguration config = JoltConfiguration.LoadOrDefault(true);
            if (config && !config.AutoCreateWorld)
                return;

            Initialize(config);
        }

#if UNITY_EDITOR
        // In the Editor the world shuts down once play mode has fully exited, not on Application.quitting.
        // Quitting fires before the scene is destroyed, and shutting down then would stop every component
        // from releasing its native objects and unsubscribing from PhysicsWorld events.
        [UnityEditor.InitializeOnLoadMethod]
        private static void RegisterEditorHooks()
        {
            UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
            UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

            // Native callbacks must not outlive the managed domain they point into.
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= Shutdown;
            UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += Shutdown;
            UnityEditor.EditorApplication.quitting -= Shutdown;
            UnityEditor.EditorApplication.quitting += Shutdown;
        }

        private static void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange change)
        {
            if (change == UnityEditor.PlayModeStateChange.EnteredEditMode)
                Shutdown();
        }
#endif

        #endregion

        #region Logging

        private static void SetupTraceHandler()
        {
            JoltNative.SetTraceHandler(message =>
            {
                // Trace can fire from physics threads, so post back to the main thread.
                string log = $"[Jolt] {message}";
                if (_mainThread != null)
                    _mainThread.Post(_ => Debug.Log(log), null);
                else
                    Debug.Log(log);
            });
        }

        private static void SetupAssertHandler()
        {
            JoltNative.SetAssertFailureHandler((expression, message, file, line) =>
            {
                // Build the full string on the calling thread before posting,
                // since the native string pointers may not be valid later.
                string log = string.IsNullOrEmpty(message)
                    ? $"[Jolt Assert] ({file}:{line})\n{expression}"
                    : $"[Jolt Assert] ({file}:{line})\n{expression}\n{message}";

                if (_mainThread != null)
                    _mainThread.Post(_ => Debug.LogError(log), null);
                else
                    Debug.LogError(log);

                // Returning false continues execution without a breakpoint.
                // Return true only if you want Jolt to halt and break into a debugger.
                return false;
            });
        }

        #endregion
    }
}
