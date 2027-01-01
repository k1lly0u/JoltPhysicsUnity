using System.Collections.Generic;
using System.Linq;
using Jolt.Physics.Configuration;
using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Inspector for every body component. Warns about common setup mistakes such as a body without a shape, a
    /// static-only shape on a moving body or a layer that collides with nothing, and shows live body state in play
    /// mode.
    /// </summary>
    [CustomEditor(typeof(PhysicsBody), editorForChildClasses: true)]
    [CanEditMultipleObjects]
    public class PhysicsBodyEditor : JoltEditorBase
    {
        private readonly List<PhysicsShape> _shapes = new();

        protected override void DrawAdditionalGUI()
        {
            if (targets.Length != 1 || target is not PhysicsBody body)
                return;

            if (body is RigidPhysicsBody rigid)
                DrawShapeNotices(rigid);

            DrawLayerNotice(body);
            DrawSetupNotices(body);

            if (!Application.isPlaying)
                return;

            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Runtime Stats", EditorStyles.boldLabel);

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUILayout.Toggle("Native Body Valid", body.IsValid);
                if (body.IsValid)
                {
                    EditorGUILayout.LabelField("Body ID", body.BodyID.Id.ToString());
                    EditorGUILayout.Toggle("In World", body.IsInWorld);
                    EditorGUILayout.Toggle("Active", body.IsActive());
                    EditorGUILayout.Toggle("In Broad Phase", body.IsInBroadPhase());
                    EditorGUILayout.LabelField("Object Layer", ((uint)body.GetObjectLayer()).ToString());

                    string motion =
                        body.IsStatic() ? "Static" :
                        body.IsKinematic() ? "Kinematic" :
                        body.IsDynamic() ? "Dynamic" : "Unknown";

                    EditorGUILayout.LabelField("Motion Type", motion);

                    if (body is RigidPhysicsBody rb)
                    {
                        EditorGUILayout.FloatField("Mass", rb.mass);
                        EditorGUILayout.IntField("Colliders", rb.Colliders.Count);
                    }
                }
            }
        }

        // Which shapes the body uses, and the common mistakes of no shape at all or a static-only shape on a moving body.
        private void DrawShapeNotices(RigidPhysicsBody body)
        {
            bool assigned = JoltShapeTransform.HasAssignedShape(body);
            if (assigned)
            {
                PhysicsShape shape = JoltShapeTransform.ResolveHostShape(body);
                _shapes.Clear();

                if (shape)
                    _shapes.Add(shape);
            }
            else
            {
                JoltShapeTransform.GetBodyShapes(body, _shapes);
            }

            if (_shapes.Count == 0)
            {
                EditorGUILayout.HelpBox(
                    "This body has no shape, so it collides with nothing (and a dynamic body falls forever). Add a shape " +
                    "to this GameObject or to a child GameObject, like colliders under a Rigidbody.",
                    MessageType.Warning);

                DrawAddShapeButtons(body.gameObject);
                return;
            }

            if (!assigned && (_shapes.Count > 1 || _shapes[0].gameObject != body.gameObject))
            {
                string list = string.Join(", ", _shapes.Take(6).Select(s =>
                    ObjectNames.NicifyVariableName(s.GetType().Name) + (s.gameObject != body.gameObject ? $" on '{s.name}'" : "")));

                if (_shapes.Count > 6)
                    list += $", and {_shapes.Count - 6} more";

                EditorGUILayout.HelpBox($"Uses {_shapes.Count} shape(s), combined into one compound: {list}.", MessageType.None);
            }

            if (body.MotionType == MotionType.Dynamic)
            {
                PhysicsShape staticOnly = _shapes.FirstOrDefault(JoltShapeTransform.IsStaticOnlyShape);
                if (staticOnly)
                {
                    EditorGUILayout.HelpBox(
                        $"'{staticOnly.name}' has a {ObjectNames.NicifyVariableName(staticOnly.GetType().Name)}, which Jolt only allows on " +
                        "static (or kinematic) bodies. This body becomes Static at runtime. Use a Convex Hull Shape or simple " +
                        "shapes for a dynamic body.",
                        MessageType.Warning);
                }
            }

            if (body.AllowedDOFs == AllowedDOFs.None)
                EditorGUILayout.HelpBox("All degrees of freedom are locked, which Jolt does not allow. Make the body Kinematic or Static instead.", MessageType.Error);
        }

        private static void DrawAddShapeButtons(GameObject go)
        {
            Mesh mesh = go.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Add Box Shape"))
                {
                    BoxPhysicsShape box = Undo.AddComponent<BoxPhysicsShape>(go);
                    if (mesh)
                    {
                        Vector3 half = Vector3.Max(mesh.bounds.extents, Vector3.one * 1e-3f);
                        using JoltComponentSetup s = JoltComponentSetup.For(box);
                        s.Set("halfExtent", half);
                        s.Set("convexRadius", Mathf.Min(0.05f, Mathf.Min(half.x, Mathf.Min(half.y, half.z)) * 0.5f));
                    }
                }

                if (GUILayout.Button("Add Sphere Shape"))
                {
                    SpherePhysicsShape sphere = Undo.AddComponent<SpherePhysicsShape>(go);
                    if (mesh)
                    {
                        using JoltComponentSetup s = JoltComponentSetup.For(sphere);
                        s.Set("radius", Mathf.Max(1e-3f, Mathf.Max(mesh.bounds.extents.x, Mathf.Max(mesh.bounds.extents.y, mesh.bounds.extents.z))));
                    }
                }

                if (GUILayout.Button("Add Capsule Shape"))
                    Undo.AddComponent<CapsulePhysicsShape>(go);

                using (new EditorGUI.DisabledScope(!mesh))
                {
                    if (GUILayout.Button(new GUIContent("Add Convex Hull", mesh ? $"Convex hull of '{mesh.name}'" : "Needs a MeshFilter")))
                    {
                        ConvexHullPhysicsShape hull = Undo.AddComponent<ConvexHullPhysicsShape>(go);
                        using JoltComponentSetup s = JoltComponentSetup.For(hull);
                        s.Set("sourceMesh", mesh);
                    }
                }
            }
        }

        private static void DrawSetupNotices(PhysicsBody body)
        {
            if (body.GetComponent<Rigidbody>() || body.GetComponent<Collider>())
            {
                EditorGUILayout.HelpBox(
                    "This GameObject still has PhysX components (Rigidbody / Collider). PhysX simulates them separately " +
                    "from Jolt. Remove them, or convert them with Tools > Jolt > Convert Selected GameObjects.",
                    MessageType.Warning);
            }

            if (Application.isPlaying || JoltGameObjectMenu.FindWorld(body.gameObject.scene))
                return;

            JoltConfiguration config = JoltProjectSettings.FindProjectConfiguration();
            if (config && !config.AutoCreateWorld)
            {
                EditorGUILayout.HelpBox(
                    "This scene has no Jolt world object and Auto Create World is off in Project Settings > Jolt Physics, " +
                    "so this body will not simulate.",
                    MessageType.Warning);

                if (GUILayout.Button("Add Jolt World to the Scene"))
                    JoltGameObjectMenu.CreateJoltWorld(body.gameObject.scene);
            }
        }

        // The layer the body will use, and a warning when it collides with nothing.
        private static void DrawLayerNotice(PhysicsBody body)
        {
            JoltConfiguration config = Jolt.Configuration;
            PhysicsLayerMatrix matrix = config ? config.PhysicsLayers : null;

            if (matrix == null)
                return;

            uint layer = body.EffectiveObjectLayer;
            string layerName = matrix.IsValidLayer(layer) ? matrix.objectLayers[layer].Name : $"#{layer}";

            if (!body.UsesExplicitObjectLayer)
                EditorGUILayout.HelpBox($"Object layer: '{layerName}' (the default for its motion type).", MessageType.None);

            if (!matrix.CollidesWithAnything(layer))
                EditorGUILayout.HelpBox($"Object layer '{layerName}' collides with no layer in the collision matrix of '{config.name}'. This body will pass through everything.", MessageType.Warning);
        }
    }
}
