using Jolt.Physics.Characters;
using Jolt.Physics.Configuration;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// The GameObject > Jolt presets. Each one is ready to simulate in an empty scene. Static floors are shapes without
    /// a body, which makes them implicit static colliders. Moving objects get a Rigid Body. The world starts from the
    /// project configuration when the scene has no Jolt object.
    /// </summary>
    internal static class JoltGameObjectMenu
    {
        private const string Root = "GameObject/Jolt/";
        private const int Priority = 10;
        private const float DropHeight = 3f;

        [MenuItem(Root + "Jolt World", false, Priority)]
        private static void CreateWorld(MenuCommand command)
        {
            GameObject go = CreateJoltWorld(SceneManager.GetActiveScene());
            Selection.activeGameObject = go;
        }

        [MenuItem(Root + "Static Floor (Box)", false, Priority + 20)]
        private static void CreateBoxFloor(MenuCommand command)
        {
            GameObject go = CreatePrimitive(PrimitiveType.Cube, "Floor", command, Vector3.down * 0.5f);
            go.transform.localScale = new Vector3(20f, 1f, 20f);
            AddShape<BoxPhysicsShape>(go);
            Finish(go, isBody: false);
        }

        [MenuItem(Root + "Static Floor (Plane)", false, Priority + 21)]
        private static void CreatePlaneFloor(MenuCommand command)
        {
            GameObject go = CreatePrimitive(PrimitiveType.Plane, "Ground Plane", command, Vector3.zero);
            AddShape<PlanePhysicsShape>(go);
            Finish(go, isBody: false);
        }

        [MenuItem(Root + "Dynamic Box", false, Priority + 40)]
        private static void CreateDynamicBox(MenuCommand command)
        {
            GameObject go = CreatePrimitive(PrimitiveType.Cube, "Box", command, Vector3.up * DropHeight);
            AddShape<BoxPhysicsShape>(go);
            AddBody(go, MotionType.Dynamic);
            Finish(go, isBody: true);
        }

        [MenuItem(Root + "Dynamic Sphere", false, Priority + 41)]
        private static void CreateDynamicSphere(MenuCommand command)
        {
            GameObject go = CreatePrimitive(PrimitiveType.Sphere, "Sphere", command, Vector3.up * DropHeight);
            AddShape<SpherePhysicsShape>(go, s => s.Set("radius", 0.5f));
            AddBody(go, MotionType.Dynamic);
            Finish(go, isBody: true);
        }

        [MenuItem(Root + "Dynamic Capsule", false, Priority + 42)]
        private static void CreateDynamicCapsule(MenuCommand command)
        {
            GameObject go = CreatePrimitive(PrimitiveType.Capsule, "Capsule", command, Vector3.up * DropHeight);
            AddShape<CapsulePhysicsShape>(go, s => s.Set("halfHeightOfCylinder", 0.5f).Set("radius", 0.5f));
            AddBody(go, MotionType.Dynamic);
            Finish(go, isBody: true);
        }

        [MenuItem(Root + "Kinematic Platform", false, Priority + 60)]
        private static void CreateKinematicPlatform(MenuCommand command)
        {
            GameObject go = CreatePrimitive(PrimitiveType.Cube, "Kinematic Platform", command, Vector3.up);
            go.transform.localScale = new Vector3(4f, 0.5f, 4f);
            AddShape<BoxPhysicsShape>(go);
            AddBody(go, MotionType.Kinematic, b => b.Set("followTransform", true));
            Finish(go, isBody: true);
        }

        [MenuItem(Root + "Trigger Volume", false, Priority + 61)]
        private static void CreateTrigger(MenuCommand command)
        {
            GameObject go = new("Trigger Volume");
            Place(go, command, Vector3.up);
            AddShape<BoxPhysicsShape>(go, s => s.Set("halfExtent", Vector3.one));
            AddBody(go, MotionType.Static, b => b.Set("isSensor", true));
            Finish(go, isBody: true);
        }

        [MenuItem(Root + "Character (Virtual)", false, Priority + 80)]
        private static void CreateCharacter(MenuCommand command)
        {
            GameObject go = CreatePrimitive(PrimitiveType.Capsule, "Character", command, Vector3.up * 1.5f);
            PhysicsCharacterVirtual character = Undo.AddComponent<PhysicsCharacterVirtual>(go);
            using (JoltComponentSetup s = JoltComponentSetup.For(character, undo: false))
            {
                if (s.Has("capsuleHeight")) s.Set("capsuleHeight", 2f);

                if (s.Has("capsuleRadius")) s.Set("capsuleRadius", 0.5f);
            }

            Finish(go, isBody: true);
        }

        #region World

        /// <summary>Adds a "Jolt" world object using the project configuration to <paramref name="scene"/>.</summary>
        public static GameObject CreateJoltWorld(Scene scene)
        {
            Jolt existing = FindWorld(scene);
            if (existing)
            {
                EditorGUIUtility.PingObject(existing);
                return existing.gameObject;
            }

            GameObject go = new("Jolt");
            if (scene.IsValid() && go.scene != scene)
                SceneManager.MoveGameObjectToScene(go, scene);

            Undo.RegisterCreatedObjectUndo(go, "Create Jolt World");

            Jolt jolt = go.AddComponent<Jolt>();
            using (JoltComponentSetup s = JoltComponentSetup.For(jolt, undo: false))
                s.Set("configuration", JoltProjectSettings.GetOrCreateProjectConfiguration());

            EditorSceneManager.MarkSceneDirty(go.scene);
            return go;
        }

        /// <summary>The Jolt world object in <paramref name="scene"/>, or null.</summary>
        public static Jolt FindWorld(Scene scene)
        {
            if (!scene.IsValid())
                return null;

            foreach (GameObject root in scene.GetRootGameObjects())
            {
                Jolt jolt = root.GetComponentInChildren<Jolt>(true);
                if (jolt)
                    return jolt;
            }

            return null;
        }

        /// <summary>
        /// Called after a body is created. Physics starts by itself when the project configuration's Auto Create World
        /// is on. When it is off and the scene has no Jolt object, this offers to add one.
        /// </summary>
        public static void OfferWorldIfMissing(Scene scene)
        {
            if (Application.isPlaying || FindWorld(scene))
                return;

            JoltConfiguration config = JoltProjectSettings.GetOrCreateProjectConfiguration();
            if (!config || config.AutoCreateWorld)
                return;

            int choice = EditorUtility.DisplayDialogComplex(
                "No Jolt world in this scene",
                "This scene has no Jolt object, and Auto Create World is off in Project Settings > Jolt Physics, so " +
                "bodies will not simulate. Add a Jolt world object to the scene?",
                "Add Jolt World", "Not Now", "Turn On Auto Create World");

            if (choice == 0)
            {
                CreateJoltWorld(scene);
            }
            else if (choice == 2)
            {
                using JoltComponentSetup s = JoltComponentSetup.For(config);
                s.Set("autoCreateWorld", true);
            }
        }

        #endregion

        #region Helpers

        private static GameObject CreatePrimitive(PrimitiveType type, string name, MenuCommand command, Vector3 offset)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;

            // Primitives come with a PhysX collider. Jolt uses its own shapes.
            if (go.TryGetComponent(out Collider collider))
                Object.DestroyImmediate(collider);

            Place(go, command, offset);
            return go;
        }

        private static void Place(GameObject go, MenuCommand command, Vector3 offset)
        {
            if (command.context is GameObject parent)
            {
                GameObjectUtility.SetParentAndAlign(go, parent);
            }
            else
            {
                SceneView view = SceneView.lastActiveSceneView;
                Vector3 pivot = view ? view.pivot : Vector3.zero;
                go.transform.position = pivot + offset;
            }

            GameObjectUtility.EnsureUniqueNameForSibling(go);
            Undo.RegisterCreatedObjectUndo(go, "Create " + go.name);
        }

        private static T AddShape<T>(GameObject go, System.Action<JoltComponentSetup> setup = null) where T : PhysicsShape
        {
            T shape = go.AddComponent<T>();
            if (setup != null)
            {
                using JoltComponentSetup s = JoltComponentSetup.For(shape, undo: false);
                setup(s);
            }

            return shape;
        }

        private static RigidPhysicsBody AddBody(GameObject go, MotionType motion, System.Action<JoltComponentSetup> setup = null)
        {
            RigidPhysicsBody body = go.AddComponent<RigidPhysicsBody>();
            using JoltComponentSetup s = JoltComponentSetup.For(body, undo: false);
            s.SetEnum("motionType", motion);
            setup?.Invoke(s);
            return body;
        }

        private static void Finish(GameObject go, bool isBody)
        {
            JoltProjectSettings.GetOrCreateProjectConfiguration();
            Selection.activeGameObject = go;
            EditorSceneManager.MarkSceneDirty(go.scene);

            if (isBody)
                OfferWorldIfMissing(go.scene);
        }

        #endregion
    }
}
