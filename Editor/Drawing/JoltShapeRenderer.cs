using System.Collections.Generic;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Wireframe renderer for any <see cref="PhysicsShape"/>, picked by type. Shape editors without their own
    /// handle code use it directly. Decorator and compound editors use it recursively to draw what they contain,
    /// placed the way the runtime places it with <see cref="JoltShapeTransform"/>.
    ///
    /// <para>Mesh, convex hull and height field shapes are drawn as a bounding box. Drawing the full mesh
    /// edges would be a separate, larger feature.</para>
    /// </summary>
    public static class JoltShapeRenderer
    {
        // Catches accidental cycles in the decorator graph, such as a scaled shape wrapping itself, so a
        // mistake doesn't lock up the editor. Well-formed graphs are 1 to 3 deep, so the capacity is small.
        private static readonly HashSet<PhysicsShape> Visiting = new(8);

        /// <summary>
        /// Draws the wireframe of <paramref name="shape"/> with <see cref="JoltSceneDraw"/>.
        /// <paramref name="localToWorld"/> is the shape's frame including all scale that reaches it. Spheres,
        /// capsules and cylinders only honor part of a scale and drop the rest, as Jolt does. Recurses through
        /// decorators and compounds. Does nothing for a null shape or an unsupported type.
        /// </summary>
        public static void DrawWireframe(PhysicsShape shape, Matrix4x4 localToWorld, Color color)
        {
            if (!shape) return;

            if (!Visiting.Add(shape)) return; // Cycle guard.

            try
            {
                DrawDispatch(shape, localToWorld, color);
            }
            finally
            {
                Visiting.Remove(shape);
            }
        }

        private static void DrawDispatch(PhysicsShape shape, Matrix4x4 ltw, Color color)
        {
            switch (shape)
            {
                case BoxPhysicsShape b:
                    JoltSceneDraw.WireBox(ltw, b.HalfExtent, color);
                    break;

                case SpherePhysicsShape s:
                    WireSphere(JoltShapeTransform.GetShapeDrawMatrix(s, ltw), s.Radius, color);
                    break;

                case CapsulePhysicsShape c:
                    JoltSceneDraw.WireCapsule(JoltShapeTransform.GetShapeDrawMatrix(c, ltw), c.Radius, c.HalfHeightOfCylinder, color);
                    break;

                case CylinderPhysicsShape c:
                    JoltSceneDraw.WireCylinder(JoltShapeTransform.GetShapeDrawMatrix(c, ltw), c.Radius, c.HalfHeight, color);
                    break;

                case TaperedCylinderPhysicsShape t:
                    JoltSceneDraw.WireTaperedCylinder(JoltShapeTransform.GetShapeDrawMatrix(t, ltw), t.TopRadius, t.BottomRadius, t.HalfHeightOfTaperedCylinder, color);
                    break;

                case TaperedCapsulePhysicsShape t:
                    WireTaperedCapsule(JoltShapeTransform.GetShapeDrawMatrix(t, ltw), t.TopRadius, t.BottomRadius, t.HalfHeightOfTaperedCylinder, color);
                    break;

                case TrianglePhysicsShape tri:
                    WireTriangle(ltw, tri.Vertex1, tri.Vertex2, tri.Vertex3, color);
                    break;

                case PlanePhysicsShape p:
                    WirePlane(ltw, p.Normal, p.Distance, p.HalfExtent, color);
                    break;

                // Decorators transform the matrix and recurse.
                case ScaledPhysicsShape scaled when scaled.InnerShape:
                    DrawWireframe(scaled.InnerShape, ltw * Matrix4x4.Scale(scaled.LocalScale), color);
                    break;

                case RotatedTranslatedPhysicsShape rt when rt.InnerShape:
                    DrawWireframe(rt.InnerShape, ltw * Matrix4x4.TRS(rt.LocalPosition, rt.LocalRotation, Vector3.one), color);
                    break;

                case OffsetCenterOfMassPhysicsShape ocom when ocom.InnerShape:
                    // The center of mass offset only changes mass properties, not geometry. The inner shape is
                    // drawn as is and the editor adds a small marker at the offset.
                    DrawWireframe(ocom.InnerShape, ltw, color);
                    break;

                // A compound draws the children the runtime gathers, relative to the compound.
                case CompoundPhysicsShape compound:
                    DrawCompoundChildren(compound, ltw, color);
                    break;

                // Mesh based shapes fall back to their bounding box.
                case ConvexHullPhysicsShape ch when ch.SourceMesh:
                    DrawMeshBounds(ltw, ch.SourceMesh, color);
                    break;

                case MeshPhysicsShape ms when ms.SourceMesh:
                    DrawMeshBounds(ltw, ms.SourceMesh, color);
                    break;

                case HeightFieldPhysicsShape hf when hf.TerrainData:
                    DrawTerrainBounds(ltw, hf.TerrainData, color);
                    break;
            }
        }

        // Primitive helpers without a JoltSceneDraw counterpart.

        // Three great circles in the sphere's local frame. The draw matrix carries a uniform scale.
        private static void WireSphere(Matrix4x4 ltw, float radius, Color color, int segments = 32)
        {
            Vector3 center = ltw.MultiplyPoint3x4(Vector3.zero);
            float worldRadius = radius * ltw.MultiplyVector(Vector3.right).magnitude;
            JoltSceneDraw.WireDisc(center, ltw.MultiplyVector(Vector3.right), worldRadius, color, segments);
            JoltSceneDraw.WireDisc(center, ltw.MultiplyVector(Vector3.up), worldRadius, color, segments);
            JoltSceneDraw.WireDisc(center, ltw.MultiplyVector(Vector3.forward), worldRadius, color, segments);
        }

        private static void WireTriangle(Matrix4x4 ltw, Vector3 v1, Vector3 v2, Vector3 v3, Color color)
        {
            Vector3 w1 = ltw.MultiplyPoint3x4(v1);
            Vector3 w2 = ltw.MultiplyPoint3x4(v2);
            Vector3 w3 = ltw.MultiplyPoint3x4(v3);
            JoltSceneDraw.Line(w1, w2, color);
            JoltSceneDraw.Line(w2, w3, color);
            JoltSceneDraw.Line(w3, w1, color);
        }

        private static void WirePlane(Matrix4x4 ltw, Vector3 normal, float distance, float halfExtent, Color color)
        {
            Vector3 n = normal.sqrMagnitude > 0f ? normal.normalized : Vector3.up;
            // For the plane n.p + distance = 0, the point closest to the origin is -distance * n.
            Vector3 centerLocal = -distance * n;
            Quaternion rot = Quaternion.FromToRotation(Vector3.up, n);
            // A Jolt plane is effectively infinite and halfExtent is often 1000 or more, which makes a
            // wireframe useless. Show at most 5 m.
            float vis = Mathf.Min(halfExtent, 5f);

            Matrix4x4 planeMat = ltw * Matrix4x4.TRS(centerLocal, rot, Vector3.one);
            // Flat rectangle in local XZ. After the rotation Y is the normal direction.
            Vector3 a = planeMat.MultiplyPoint3x4(new Vector3(-vis, 0, -vis));
            Vector3 b = planeMat.MultiplyPoint3x4(new Vector3( vis, 0, -vis));
            Vector3 c = planeMat.MultiplyPoint3x4(new Vector3( vis, 0,  vis));
            Vector3 d = planeMat.MultiplyPoint3x4(new Vector3(-vis, 0,  vis));
            JoltSceneDraw.Line(a, b, color);
            JoltSceneDraw.Line(b, c, color);
            JoltSceneDraw.Line(c, d, color);
            JoltSceneDraw.Line(d, a, color);

            // Normal arrow rising out of the plane. Normals transform by the inverse transpose, so the
            // arrow stays perpendicular under non-uniform scale.
            Vector3 origin = planeMat.MultiplyPoint3x4(Vector3.zero);
            Vector3 worldNormal = PlaneWorldNormal(ltw, n);
            float arrowLength = (planeMat.MultiplyPoint3x4(new Vector3(vis, 0, 0)) - origin).magnitude * 0.25f;
            JoltSceneDraw.Arrow(origin, origin + worldNormal * arrowLength, color);
        }

        /// <summary>World space unit normal of a plane with local normal <paramref name="localNormal"/>.</summary>
        public static Vector3 PlaneWorldNormal(Matrix4x4 ltw, Vector3 localNormal)
        {
            Vector3 n = ltw.inverse.transpose.MultiplyVector(localNormal);
            return n.sqrMagnitude > 1e-12f ? n.normalized : Vector3.up;
        }

        /// <summary>
        /// Draws an approximate tapered capsule wireframe. Jolt joins the two end spheres with a tangent cone, but this
        /// draws straight lines between their equators, and the difference is barely visible in a wireframe.
        /// </summary>
        public static void WireTaperedCapsule(Matrix4x4 ltw, float topRadius, float bottomRadius, float halfHeight, Color color, int segments = 24)
        {
            // The radii scale with the frame's X scale, as in JoltShapeTransform.GetScaleAppliedToShape.
            float radiusScale = ltw.MultiplyVector(Vector3.right).magnitude;
            Vector3 topCenter = ltw.MultiplyPoint3x4(new Vector3(0, halfHeight, 0));
            Vector3 botCenter = ltw.MultiplyPoint3x4(new Vector3(0, -halfHeight, 0));
            JoltSceneDraw.WireSphere(topCenter, topRadius * radiusScale, color, segments);
            JoltSceneDraw.WireSphere(botCenter, bottomRadius * radiusScale, color, segments);
            // Side lines between the two equators stand in for the tangent cone.
            JoltSceneDraw.WireTaperedCylinder(ltw, topRadius, bottomRadius, halfHeight, color, segments);
        }

        private static void DrawCompoundChildren(CompoundPhysicsShape compound, Matrix4x4 compoundLtw, Color color)
        {
            // Same children, in the same frames, as CompoundPhysicsShape gathers at runtime. Inner shapes of
            // decorator chains are drawn through their decorator. Nested compounds recurse, so each call needs
            // its own list.
            List<PhysicsShape> children = new(8);
            JoltShapeTransform.GetCompoundChildren(compound, children);
            foreach (PhysicsShape child in children)
                DrawWireframe(child, compoundLtw * JoltShapeTransform.GetCompoundChildMatrix(compound, child), color);
        }

        private static void DrawMeshBounds(Matrix4x4 ltw, Mesh mesh, Color color)
        {
            Bounds b = mesh.bounds;
            // The mesh bounds are in mesh space, which is the shape's local space here, so they compose
            // directly with the shape's localToWorld.
            JoltSceneDraw.WireBox(ltw * Matrix4x4.Translate(b.center), b.extents, color);
        }

        private static void DrawTerrainBounds(Matrix4x4 ltw, TerrainData td, Color color)
        {
            Vector3 size = td.size;
            // The terrain origin is at its min corner.
            JoltSceneDraw.WireBox(ltw * Matrix4x4.Translate(size * 0.5f), size * 0.5f, color);
        }
    }
}
