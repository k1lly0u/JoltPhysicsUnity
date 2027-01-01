using Jolt.Physics;
using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Menu entries that spawn ready to use <see cref="SoftPhysicsBody"/> demo objects with welded meshes built
    /// by <see cref="SoftBodyMeshBuilder"/>. Each entry creates a GameObject with a <see cref="MeshFilter"/>,
    /// a <see cref="MeshRenderer"/> and a <see cref="SoftPhysicsBody"/>, sets <c>Render Mode</c> to
    /// <see cref="SoftPhysicsBody.MeshRenderMode.UpdateMeshFilter"/> so the visible mesh deforms, and registers
    /// one undo step so a single Ctrl+Z removes it all.
    /// </summary>
    internal static class SoftBodyPrimitiveMenu
    {
        private const string MenuRoot = "Tools/Jolt/Soft Body Primitives/";

        [MenuItem(MenuRoot + "Plane (16×16)", priority = 10)]
        private static void CreatePlane(MenuCommand menuCommand)
        {
            Mesh mesh = SoftBodyMeshBuilder.CreatePlane(new Vector2(2f, 2f), 16, 16);
            Spawn("Soft Plane", mesh, menuCommand);
        }

        [MenuItem(MenuRoot + "Box (sub 4)", priority = 11)]
        private static void CreateBox(MenuCommand menuCommand)
        {
            Mesh mesh = SoftBodyMeshBuilder.CreateBox(Vector3.one, 4);
            Spawn("Soft Box", mesh, menuCommand);
        }

        [MenuItem(MenuRoot + "Sphere (icosphere sub 2)", priority = 12)]
        private static void CreateSphere(MenuCommand menuCommand)
        {
            Mesh mesh = SoftBodyMeshBuilder.CreateSphere(0.5f, 2);
            Spawn("Soft Sphere", mesh, menuCommand);
        }

        [MenuItem(MenuRoot + "Cylinder (16×4)", priority = 13)]
        private static void CreateCylinder(MenuCommand menuCommand)
        {
            Mesh mesh = SoftBodyMeshBuilder.CreateCylinder(0.5f, 1f, 16, 4);
            Spawn("Soft Cylinder", mesh, menuCommand);
        }

        [MenuItem(MenuRoot + "Torus (24×12)", priority = 14)]
        private static void CreateTorus(MenuCommand menuCommand)
        {
            Mesh mesh = SoftBodyMeshBuilder.CreateTorus(0.5f, 0.15f, 24, 12);
            Spawn("Soft Torus", mesh, menuCommand);
        }

        [MenuItem(MenuRoot + "Cloth (pinned at two corners)", priority = 30)]
        private static void CreatePinnedCloth(MenuCommand menuCommand)
        {
            Mesh mesh = SoftBodyMeshBuilder.CreatePlane(new Vector2(2f, 2f), 20, 20);
            SoftPhysicsBody body = Spawn("Soft Cloth", mesh, menuCommand);
            SerializedObject so = new SerializedObject(body);
            so.FindProperty("pinMode").enumValueIndex = (int)SoftPhysicsBody.PinMode.LocalBoxes;
            SerializedProperty boxes = so.FindProperty("pinLocalBoxes");
            boxes.arraySize = 2;
            boxes.GetArrayElementAtIndex(0).boundsValue = new Bounds(new Vector3(-1f, 0f, 1f), Vector3.one * 0.1f);
            boxes.GetArrayElementAtIndex(1).boundsValue = new Bounds(new Vector3(1f, 0f, 1f), Vector3.one * 0.1f);
            so.FindProperty("bendType").enumValueIndex = (int)BendType.Dihedral;
            so.FindProperty("lraType").enumValueIndex = (int)LRAType.EuclideanDistance;
            so.FindProperty("facesDoubleSided").boolValue = true;
            so.FindProperty("updatePosition").boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();
            body.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        }

        [MenuItem(MenuRoot + "Balloon (pressure)", priority = 31)]
        private static void CreateBalloon(MenuCommand menuCommand)
        {
            Mesh mesh = SoftBodyMeshBuilder.CreateSphere(0.5f, 3);
            SoftPhysicsBody body = Spawn("Soft Balloon", mesh, menuCommand);
            SerializedObject so = new SerializedObject(body);
            so.FindProperty("pressure").floatValue = 2000f;
            so.FindProperty("constraintCompliance").floatValue = 1e-4f;
            so.FindProperty("bendType").enumValueIndex = (int)BendType.None;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static SoftPhysicsBody Spawn(string name, Mesh mesh, MenuCommand menuCommand)
        {
            GameObject go = new GameObject(name);
            // Parent it under the right-clicked object, if there is one.
            GameObjectUtility.SetParentAndAlign(go, menuCommand.context as GameObject);

            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;

            MeshRenderer mr = go.AddComponent<MeshRenderer>();
            // A default material makes the object visible without further setup. The active pipeline's default
            // material is used when there is one. The built-in Default-Material is assigned but never edited.
            Material defaultMaterial = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline
                ? UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.defaultMaterial
                : AssetDatabase.GetBuiltinExtraResource<Material>("Default-Material.mat");

            if (defaultMaterial)
                mr.sharedMaterial = defaultMaterial;

            SoftPhysicsBody body = go.AddComponent<SoftPhysicsBody>();
            // Only public state is set here. The private sourceMesh is picked up from the MeshFilter when the
            // body is created, and mf.sharedMesh is already set above.
            body.RenderMode = SoftPhysicsBody.MeshRenderMode.UpdateMeshFilter;

            Undo.RegisterCreatedObjectUndo(go, $"Create {name}");
            Selection.activeGameObject = go;
            return body;
        }
    }
}
