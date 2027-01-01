using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Reusable interactive handles for shape parameters. Each method returns the value, changed or not.
    /// Callers wrap the calls in EditorGUI.BeginChangeCheck and EndChangeCheck to detect drags, and apply the
    /// value through a SerializedProperty so undo works.
    ///
    /// <para>All methods take a world space <c>localToWorld</c> matrix and work in the local frame of the
    /// shape. Handles render in world space, but the returned radii and half heights are in local units,
    /// exactly as the shape stores them.</para>
    /// </summary>
    public static class JoltShapeHandles
    {
        // These handles are stateless wrappers, so one static instance can be shared. Allocating per call
        // would make about 50 bytes of garbage per frame per selected shape, which adds up across compounds.
        private static readonly BoxBoundsHandle BoxHandle = new() { wireframeColor = Color.clear, handleColor = Color.white };
        private static readonly SphereBoundsHandle SphereHandle = new() { wireframeColor = Color.clear, handleColor = Color.white };
        private static readonly CapsuleBoundsHandle CapsuleHandle = new() { wireframeColor = Color.clear, handleColor = Color.white };

        /// <summary>
        /// Interactive box handle. The handle's own wireframe is clear because the caller draws the shape
        /// with JoltSceneDraw, so the outline isn't drawn twice.
        /// </summary>
        public static Vector3 BoxHalfExtents(Matrix4x4 localToWorld, Vector3 halfExtents)
        {
            using (new Handles.DrawingScope(localToWorld))
            {
                BoxHandle.center = Vector3.zero;
                BoxHandle.size = halfExtents * 2f;
                BoxHandle.DrawHandle();
                return Vector3.Max(BoxHandle.size * 0.5f, Vector3.zero);
            }
        }

        /// <summary>Interactive sphere radius handle with a dot on each axis.</summary>
        public static float SphereRadius(Matrix4x4 localToWorld, float radius)
        {
            using (new Handles.DrawingScope(localToWorld))
            {
                SphereHandle.center = Vector3.zero;
                SphereHandle.radius = Mathf.Max(0f, radius);
                SphereHandle.DrawHandle();
                return Mathf.Max(0f, SphereHandle.radius);
            }
        }

        /// <summary>Interactive capsule handle for the radius and height. The capsule axis is local Y.</summary>
        public static (float radius, float halfHeightOfCylinder) Capsule(Matrix4x4 localToWorld, float radius, float halfHeightOfCylinder)
        {
            using (new Handles.DrawingScope(localToWorld))
            {
                CapsuleHandle.axes = PrimitiveBoundsHandle.Axes.All;
                CapsuleHandle.heightAxis = CapsuleBoundsHandle.HeightAxis.Y;
                CapsuleHandle.center = Vector3.zero;
                CapsuleHandle.radius = Mathf.Max(0f, radius);
                // The handle's height is the total height, the cylinder plus both hemispheres.
                CapsuleHandle.height = Mathf.Max(0f, halfHeightOfCylinder) * 2f + CapsuleHandle.radius * 2f;
                CapsuleHandle.DrawHandle();

                float newRadius = Mathf.Max(0f, CapsuleHandle.radius);
                float newCylHalfHeight = Mathf.Max(0f, (CapsuleHandle.height - newRadius * 2f) * 0.5f);
                return (newRadius, newCylHalfHeight);
            }
        }

        /// <summary>
        /// Slider handle that drags a radius along <paramref name="axis"/> from
        /// <paramref name="centerLocal"/>. Used for the caps of cylinders, tapered cylinders and tapered
        /// capsules, where pulling along one axis is more natural than a sphere handle. The handle sits at the
        /// scaled radius and the returned value is in local units.
        /// </summary>
        public static float RadiusOnAxis(Matrix4x4 localToWorld, Vector3 centerLocal, Vector3 axis, float radius)
        {
            Vector3 newLocal = SlideLocal(localToWorld, centerLocal, axis.normalized, radius, out bool changed);
            if (!changed) return radius;

            return Mathf.Max(0f, Vector3.Dot(newLocal - centerLocal, axis.normalized));
        }

        /// <summary>
        /// Slider handle that drags a half height along <paramref name="axis"/> from the local origin. Used
        /// for cylinder and capsule heights. Returns the absolute value in local units, so the caller doesn't
        /// have to fix the sign.
        /// </summary>
        public static float HalfHeightOnAxis(Matrix4x4 localToWorld, Vector3 axis, float halfHeight)
        {
            Vector3 newLocal = SlideLocal(localToWorld, Vector3.zero, axis.normalized, halfHeight, out bool changed);
            if (!changed) return halfHeight;

            return Mathf.Abs(Vector3.Dot(newLocal, axis.normalized));
        }

        // Dot slider at centerLocal + axis * distance, dragged along the axis in world space and
        // mapped back to local space, so a scaled frame edits the unscaled value.
        private static Vector3 SlideLocal(Matrix4x4 localToWorld, Vector3 centerLocal, Vector3 axis, float distance, out bool changed)
        {
            Vector3 handleLocal = centerLocal + axis * distance;
            Vector3 handlePos = localToWorld.MultiplyPoint3x4(handleLocal);
            Vector3 worldAxis = localToWorld.MultiplyVector(axis).normalized;
            float size = HandleUtility.GetHandleSize(handlePos) * 0.05f;

            EditorGUI.BeginChangeCheck();
            Vector3 newPos = Handles.Slider(handlePos, worldAxis, size, Handles.DotHandleCap, snap: 0f);
            changed = EditorGUI.EndChangeCheck();
            return changed ? localToWorld.inverse.MultiplyPoint3x4(newPos) : handleLocal;
        }

        /// <summary>
        /// Free move handle for a local space point. Returns the new local space position. Useful for
        /// triangle vertices and center of mass offsets.
        /// </summary>
        public static Vector3 LocalPoint(Matrix4x4 localToWorld, Vector3 localPos)
        {
            Vector3 worldPos = localToWorld.MultiplyPoint3x4(localPos);
            float size = HandleUtility.GetHandleSize(worldPos) * 0.05f;

            EditorGUI.BeginChangeCheck();
            Vector3 newWorld = Handles.FreeMoveHandle(worldPos, size, Vector3.zero, Handles.SphereHandleCap);

            if (!EditorGUI.EndChangeCheck()) return localPos;

            return localToWorld.inverse.MultiplyPoint3x4(newWorld);
        }
    }
}
