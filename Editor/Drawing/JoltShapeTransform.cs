using System.Collections.Generic;
using System.Reflection;
using Jolt.Physics.Characters;
using UnityEditor;
using UnityEngine;
using UnityEngine.Pool;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Computes where the runtime places a shape, so scene drawing and handles match what Jolt builds.
    ///
    /// <para>A shape is raw geometry at its own origin, and whatever uses it places it. A body, character or
    /// ragdoll part places the shape it builds from at its Transform position and rotation, with
    /// <c>lossyScale</c> baked in through <see cref="PhysicsShapeBuilder.ApplyScale"/>. A RotatedTranslated,
    /// Scaled or OffsetCenterOfMass decorator applies its offset in its own frame, wherever the inner shape's
    /// GameObject is. A compound applies each gathered child's transform relative to the compound.
    /// The frame is found top down from the host that builds the shape. A shape no host reaches is drawn
    /// through its nearest decorator or compound, or where a body on its own GameObject would put it.</para>
    ///
    /// <para>Two runtime rules are mirrored in one place each, so they can follow runtime changes.
    /// <see cref="ResolveHostShape"/> picks which shape a body uses, and <see cref="GetScaleAppliedToShape"/>
    /// says how a shape reads the scale it is given.</para>
    /// </summary>
    public static class JoltShapeTransform
    {
        #region Runtime rules

        /// <summary>
        /// Returns the shape a body, character or ragdoll part is built from, picked the same way the runtime does.
        /// A RigidPhysicsBody uses its assigned shape. Without one it uses the shape it gathers with
        /// <see cref="RigidPhysicsBody.CollectBodyShapes"/>, but only when that is a single shape on its own GameObject.
        /// Several gathered shapes, or shapes on children, become an automatic compound that no single component stands
        /// for, so this returns null. Each gathered shape then sits at its own Transform, which is where the compound
        /// places it. A PhysicsCharacterBase or PhysicsRagdollPart uses its assigned shape, or else the outermost shape
        /// on its GameObject (<see cref="PhysicsShape.GetOutermostShape"/>). A character with neither uses its built-in
        /// capsule (<see cref="TryGetBuiltInCapsule"/>). Returns null for any other component.
        /// </summary>
        public static PhysicsShape ResolveHostShape(Component host)
        {
            FieldInfo field = host switch
            {
                RigidPhysicsBody => RigidBodyShapeField,
                PhysicsCharacterBase => CharacterShapeField,
                PhysicsRagdollPart => RagdollPartShapeField,
                _ => null,
            };

            if (field == null)
                return null;

            PhysicsShape assigned = field.GetValue(host) as PhysicsShape;
            if (assigned)
                return assigned;

            if (host is RigidPhysicsBody)
            {
                RigidPhysicsBody.CollectBodyShapes(host.transform, HostGatherBuffer);
                PhysicsShape single = HostGatherBuffer.Count == 1 && HostGatherBuffer[0].gameObject == host.gameObject ? HostGatherBuffer[0] : null;
                HostGatherBuffer.Clear();
                return single;
            }

            // Same rule as PhysicsCharacterBase.ShapeComponent and PhysicsRagdollPart. GetComponent could return the
            // inner shape of a decorator.
            return PhysicsShape.GetOutermostShape(host.gameObject);
        }

        private static readonly List<PhysicsShape> HostGatherBuffer = new(8);

        /// <summary>
        /// The scale a shape's geometry ends up with when Jolt is given <paramref name="scale"/> in the shape's
        /// own frame. Mirrors the runtime, which passes the scale through <c>Shape.MakeScaleValid</c> before
        /// wrapping the shape in a ScaledShape in <see cref="PhysicsShapeBuilder.ApplyScale"/>. Each axis is kept at
        /// least 1e-6. Spheres and capsules use the average of |x|, |y| and |z| on every axis. Cylinders use the
        /// average of |x| and |z| for the radius and |y| for the height. Tapered shapes keep the sign of y, which
        /// flips them. Other shapes take the scale as is.
        /// </summary>
        public static Vector3 GetScaleAppliedToShape(PhysicsShape shape, Vector3 scale)
        {
            const float minScale = 1e-6f;
            Vector3 abs = new(Mathf.Max(Mathf.Abs(scale.x), minScale), Mathf.Max(Mathf.Abs(scale.y), minScale), Mathf.Max(Mathf.Abs(scale.z), minScale));
            float signY = scale.y < 0f ? -1f : 1f;
            float uniform = (abs.x + abs.y + abs.z) / 3f;
            float xz = (abs.x + abs.z) * 0.5f;

            return shape switch
            {
                SpherePhysicsShape or CapsulePhysicsShape => new Vector3(uniform, uniform, uniform),
                TaperedCapsulePhysicsShape => new Vector3(uniform, signY * uniform, uniform),
                CylinderPhysicsShape => new Vector3(xz, abs.y, xz),
                TaperedCylinderPhysicsShape => new Vector3(xz, signY * abs.y, xz),
                _ => new Vector3(Mathf.Sign(scale.x) * abs.x, signY * abs.y, Mathf.Sign(scale.z) * abs.z),
            };
        }

        #endregion

        #region Draw matrices

        /// <summary>
        /// World matrix of <paramref name="shape"/>'s local frame as the runtime places it, including all
        /// scale that reaches it. Use <see cref="GetShapeDrawMatrix(PhysicsShape)"/> to draw the shape's own geometry.
        /// </summary>
        public static Matrix4x4 GetEffectiveDrawMatrix(PhysicsShape shape)
        {
            Visited.Clear();
            try
            {
                return GetFrame(shape);
            }
            finally
            {
                Visited.Clear();
            }
        }

        /// <summary>World rotation of <paramref name="shape"/>'s local frame, for orienting handles.</summary>
        public static Quaternion GetEffectiveDrawRotation(PhysicsShape shape)
        {
            PhysicsShapeBuilder.DecomposeTRS(GetEffectiveDrawMatrix(shape), out _, out Quaternion rotation, out _);
            return rotation;
        }

        /// <summary>
        /// <paramref name="frame"/> with its scale replaced by the scale the geometry of <paramref name="shape"/>
        /// actually gets from <see cref="GetScaleAppliedToShape"/>. Draw the shape's unscaled radius and half height
        /// through this matrix and run its handles in it, so both match Jolt.
        /// </summary>
        public static Matrix4x4 GetShapeDrawMatrix(PhysicsShape shape, Matrix4x4 frame)
        {
            if (!UsesScaleRule(shape))
                return frame;

            PhysicsShapeBuilder.DecomposeTRS(frame, out Vector3 position, out Quaternion rotation, out Vector3 scale);
            return Matrix4x4.TRS(position, rotation, GetScaleAppliedToShape(shape, scale));
        }

        /// <summary><see cref="GetShapeDrawMatrix(PhysicsShape, Matrix4x4)"/> at the shape's runtime frame.</summary>
        public static Matrix4x4 GetShapeDrawMatrix(PhysicsShape shape)
            => GetShapeDrawMatrix(shape, GetEffectiveDrawMatrix(shape));

        /// <summary>
        /// Placement of the shape of a body, character or ragdoll part. That is the Transform position and
        /// rotation, with lossyScale baked into the shape. A virtual character also moves its shape by its shape
        /// offset in its rotated frame and by its character padding along its up vector.
        /// </summary>
        public static Matrix4x4 GetHostMatrix(Component host)
            => GetUnscaledHostMatrix(host) * Matrix4x4.Scale(host.transform.lossyScale);

        // Position and rotation with a virtual character's offsets, without scale. A virtual character's
        // inner body shape is placed like this because Jolt builds it unscaled.
        private static Matrix4x4 GetUnscaledHostMatrix(Component host)
        {
            Transform t = host.transform;
            Matrix4x4 m = Matrix4x4.TRS(t.position, t.rotation, Vector3.one);

            if (host is PhysicsCharacterVirtual)
            {
                Vector3 offset = VirtualShapeOffsetField?.GetValue(host) is Vector3 o ? o : Vector3.zero;
                float padding = VirtualPaddingField?.GetValue(host) is float p ? p : 0f;
                Vector3 up = CharacterUpField?.GetValue(host) is Vector3 u ? u : Vector3.up;
                m = Matrix4x4.Translate(padding * up) * m * Matrix4x4.Translate(offset);
            }

            return m;
        }

        /// <summary>
        /// The built-in capsule of a character that uses no shape component, as the runtime builds and places it.
        /// The size comes from <see cref="PhysicsCharacterBase.GetScaledCapsule"/>, which follows the
        /// CharacterController scale rule, times <paramref name="fraction"/>. A virtual character's inner body uses
        /// <see cref="PhysicsCharacterVirtual.InnerBodyFraction"/> there. The capsule sits at the Transform position
        /// and rotation, plus a virtual character's shape offset and padding or a rigid character's center. A capsule
        /// shorter than its diameter is a sphere with <paramref name="halfHeightOfCylinder"/> 0. False when the
        /// character uses a shape component.
        /// </summary>
        public static bool TryGetBuiltInCapsule(PhysicsCharacterBase character, out Matrix4x4 frame, out float radius,
                                                out float halfHeightOfCylinder, float fraction = 1f)
        {
            frame = Matrix4x4.identity;
            radius = 0f;
            halfHeightOfCylinder = 0f;

            if (!character || !character.UsesBuiltInCapsule)
                return false;

            character.GetScaledCapsule(character.height, character.radius, out float h, out float r);
            radius = r * fraction;
            halfHeightOfCylinder = 0.5f * h * fraction - radius;

            if (halfHeightOfCylinder <= 1.0e-4f)
                halfHeightOfCylinder = 0f;

            frame = GetUnscaledHostMatrix(character);
            if (character is PhysicsCharacter rigid)
                frame *= Matrix4x4.Translate(rigid.center);

            return true;
        }

        /// <summary>Draws a character's built-in capsule from <see cref="TryGetBuiltInCapsule"/>. Does nothing when it uses a shape component.</summary>
        public static void DrawBuiltInCapsule(PhysicsCharacterBase character, Color color, float fraction = 1f)
        {
            if (!TryGetBuiltInCapsule(character, out Matrix4x4 frame, out float radius, out float halfCylinder, fraction))
                return;

            if (halfCylinder > 0f)
                JoltSceneDraw.WireCapsule(frame, radius, halfCylinder, color);
            else
                JoltSceneDraw.WireSphere(frame.MultiplyPoint3x4(Vector3.zero), radius, color);
        }

        /// <summary>
        /// Offset of a compound child in the compound's frame. That is the child's transform relative to the
        /// compound, decomposed to TRS exactly as <c>CompoundPhysicsShape</c> does.
        /// </summary>
        public static Matrix4x4 GetCompoundChildMatrix(CompoundPhysicsShape compound, PhysicsShape child)
        {
            Matrix4x4 relative = compound.transform.worldToLocalMatrix * child.transform.localToWorldMatrix;
            PhysicsShapeBuilder.DecomposeTRS(relative, out Vector3 position, out Quaternion rotation, out Vector3 scale);
            return Matrix4x4.TRS(position, rotation, scale);
        }

        /// <summary>
        /// The shapes a compound gathers, in the runtime's order. First come the outermost shapes on its own
        /// GameObject other than itself. Then, for each child branch, the outermost shapes on the first GameObject
        /// that has any shape. Inner shapes of a decorator chain are reached through the decorator.
        /// </summary>
        public static void GetCompoundChildren(CompoundPhysicsShape compound, List<PhysicsShape> results)
        {
            results.Clear();
            foreach (PhysicsShape shape in compound.GetComponents<PhysicsShape>())
            {
                if (shape == compound || shape.IsConsumedByDecoratorSibling()) continue;

                results.Add(shape);
            }

            Transform t = compound.transform;
            for (int i = 0; i < t.childCount; i++)
                CollectBranch(t.GetChild(i), results);
        }

        private static void CollectBranch(Transform t, List<PhysicsShape> results)
        {
            PhysicsShape[] shapes = t.GetComponents<PhysicsShape>();
            if (shapes.Length > 0)
            {
                foreach (PhysicsShape s in shapes)
                {
                    if (s.IsConsumedByDecoratorSibling()) continue;

                    results.Add(s);
                }

                return;
            }

            for (int i = 0; i < t.childCount; i++)
                CollectBranch(t.GetChild(i), results);
        }

        #endregion

        #region Wireframe ownership

        /// <summary>
        /// True if a RotatedTranslated, Scaled or OffsetCenterOfMass <see cref="PhysicsShape"/> on the same
        /// GameObject wraps this one as its inner shape.
        /// </summary>
        public static bool IsConsumedByDecoratorSibling(PhysicsShape shape)
            => shape.IsConsumedByDecoratorSibling();

        /// <summary>
        /// Whether a shape's own editor should draw its wireframe. A shape wrapped by a decorator sibling is
        /// drawn by that decorator's editor, and stacked decorators are drawn once by the outermost. The exception
        /// is a body that builds from the inner shape directly because <see cref="ResolveHostShape"/> picked it.
        /// The decorator's drawing is then not where the runtime puts the shape. Handles run either way.
        /// </summary>
        public static bool ShouldDrawOwnWireframe(PhysicsShape shape)
        {
            if (!shape.IsConsumedByDecoratorSibling())
                return true;

            return TryFindHostOf(shape, out _);
        }

        #endregion

        #region Consumer resolution

        private static readonly HashSet<PhysicsShape> Visited = new();
        private static readonly HashSet<PhysicsShape> Reached = new();

        private static Matrix4x4 GetFrame(PhysicsShape shape)
        {
            // Malformed graphs, such as a decorator wrapping itself or two compounds gathering each other, fail at
            // runtime. Draw them at their own Transform rather than recursing forever.
            if (!Visited.Add(shape))
                return GetHostMatrix(shape);

            if (TryGetHostedFrame(shape, out _, out Matrix4x4 hosted))
                return hosted;

            // No host builds this shape. Preview it through the decorator or compound that would place it.
            if (TryFindDecorator(shape, out PhysicsShape decorator, out Matrix4x4 offset))
                return GetFrame(decorator) * offset;

            if (TryFindCompound(shape, out CompoundPhysicsShape compound))
                return GetFrame(compound) * GetCompoundChildMatrix(compound, shape);

            return GetHostMatrix(shape);
        }

        /// <summary>
        /// Finds the nearest host on the shape's GameObject or an ancestor whose shape tree reaches
        /// <paramref name="shape"/>, and the frame it places the shape in.
        /// </summary>
        public static bool TryGetHostedFrame(PhysicsShape shape, out Component host, out Matrix4x4 frame)
        {
            for (Transform t = shape.transform; t; t = t.parent)
            {
                foreach (Component candidate in GetHosts(t))
                {
                    if (TryReachFromHost(candidate, ResolveHostShape(candidate), GetHostMatrix(candidate), shape, out frame))
                    {
                        host = candidate;
                        return true;
                    }

                    if (candidate is RigidPhysicsBody body && TryReachThroughAutoCompound(body, shape, out frame))
                    {
                        host = candidate;
                        return true;
                    }

                    if (candidate is PhysicsCharacterVirtual virtualCharacter
                        && VirtualInnerShapeField?.GetValue(virtualCharacter) is PhysicsShape inner && inner
                        && TryReachFromHost(candidate, inner, GetUnscaledHostMatrix(candidate), shape, out frame))
                    {
                        host = candidate;
                        return true;
                    }
                }
            }

            host = null;
            frame = Matrix4x4.identity;
            return false;
        }

        /// <summary>
        /// The shapes a body without an assigned shape gathers with <see cref="RigidPhysicsBody.CollectBodyShapes"/>.
        /// Empty for a body with an assigned shape.
        /// </summary>
        public static void GetBodyShapes(RigidPhysicsBody body, List<PhysicsShape> results)
        {
            results.Clear();
            if (!body || RigidBodyShapeField?.GetValue(body) is PhysicsShape assigned && assigned)
                return;

            RigidPhysicsBody.CollectBodyShapes(body.transform, results);
        }

        /// <summary>True when <paramref name="body"/> has a shape assigned in its Physics Shape field.</summary>
        public static bool HasAssignedShape(RigidPhysicsBody body)
            => body && RigidBodyShapeField?.GetValue(body) is PhysicsShape assigned && assigned;

        // A body with no assigned shape that gathers several shapes, or shapes on children, builds a static
        // compound. Each gathered shape sits at its Transform relative to the body's position and rotation, and
        // shapes on the body's own GameObject keep its lossyScale. Mirrors RigidPhysicsBody.BuildGatheredShape.
        private static bool TryReachThroughAutoCompound(RigidPhysicsBody body, PhysicsShape target, out Matrix4x4 frame)
        {
            frame = Matrix4x4.identity;
            if (HasAssignedShape(body))
                return false;

            using (ListPool<PhysicsShape>.Get(out List<PhysicsShape> gathered))
            {
                RigidPhysicsBody.CollectBodyShapes(body.transform, gathered);

                // A single shape on the body's own GameObject is the host shape, which ResolveHostShape handles.
                if (gathered.Count == 0 || (gathered.Count == 1 && gathered[0].gameObject == body.gameObject))
                    return false;

                Transform bt = body.transform;
                Matrix4x4 bodyFrame = Matrix4x4.TRS(bt.position, bt.rotation, Vector3.one);
                Matrix4x4 worldToBody = bodyFrame.inverse;

                foreach (PhysicsShape child in gathered)
                {
                    Matrix4x4 m;
                    if (child.gameObject == body.gameObject)
                    {
                        m = bodyFrame * Matrix4x4.Scale(bt.lossyScale);
                    }
                    else
                    {
                        PhysicsShapeBuilder.DecomposeTRS(worldToBody * child.transform.localToWorldMatrix, out Vector3 p, out Quaternion r, out Vector3 s);
                        m = bodyFrame * Matrix4x4.TRS(p, r, s);
                    }

                    Reached.Clear();
                    if (TryReach(child, m, target, out frame))
                        return true;
                }
            }

            frame = Matrix4x4.identity;
            return false;
        }

        private static bool TryReachFromHost(Component host, PhysicsShape root, Matrix4x4 hostMatrix, PhysicsShape target, out Matrix4x4 frame)
        {
            frame = hostMatrix;
            if (!root)
                return false;

            Reached.Clear();
            return TryReach(root, hostMatrix, target, out frame);
        }

        // Walks the shape tree the runtime builds from current, through decorator inner shapes and compound children.
        private static bool TryReach(PhysicsShape current, Matrix4x4 m, PhysicsShape target, out Matrix4x4 frame)
        {
            frame = m;
            if (current == target)
                return true;

            if (!current || !Reached.Add(current))
                return false;

            switch (current)
            {
                case RotatedTranslatedPhysicsShape rt:
                    return rt.InnerShape && TryReach(rt.InnerShape, m * Matrix4x4.TRS(rt.LocalPosition, rt.LocalRotation, Vector3.one), target, out frame);
                case ScaledPhysicsShape s:
                    return s.InnerShape && TryReach(s.InnerShape, m * Matrix4x4.Scale(s.LocalScale), target, out frame);
                case OffsetCenterOfMassPhysicsShape o:
                    return o.InnerShape && TryReach(o.InnerShape, m, target, out frame);
                case CompoundPhysicsShape compound:
                    List<PhysicsShape> children = new(8);
                    GetCompoundChildren(compound, children);
                    foreach (PhysicsShape child in children)
                        if (TryReach(child, m * GetCompoundChildMatrix(compound, child), target, out frame))
                            return true;

                    return false;
                default:
                    return false;
            }
        }

        // A host on the shape's GameObject or an ancestor that builds from exactly this shape.
        private static bool TryFindHostOf(PhysicsShape shape, out Component host)
        {
            for (Transform t = shape.transform; t; t = t.parent)
            {
                foreach (Component candidate in GetHosts(t))
                {
                    if (ResolveHostShape(candidate) != shape) continue;

                    host = candidate;
                    return true;
                }
            }

            host = null;
            return false;
        }

        private static IEnumerable<Component> GetHosts(Transform t)
        {
            RigidPhysicsBody body = t.GetComponent<RigidPhysicsBody>();
            if (body) yield return body;

            PhysicsCharacterBase character = t.GetComponent<PhysicsCharacterBase>();
            if (character) yield return character;

            PhysicsRagdollPart part = t.GetComponent<PhysicsRagdollPart>();
            if (part) yield return part;
        }

        // A decorator that wraps the shape, on the shape's GameObject or an ancestor, since the inner shape
        // usually sits on a child. The decorator's offset applies in the decorator's frame.
        private static bool TryFindDecorator(PhysicsShape shape, out PhysicsShape decorator, out Matrix4x4 offset)
        {
            for (Transform t = shape.transform; t; t = t.parent)
            {
                foreach (PhysicsShape other in t.GetComponents<PhysicsShape>())
                {
                    if (other == shape) continue;

                    switch (other)
                    {
                        case RotatedTranslatedPhysicsShape rt when rt.InnerShape == shape:
                            decorator = rt;
                            offset = Matrix4x4.TRS(rt.LocalPosition, rt.LocalRotation, Vector3.one);
                            return true;
                        case ScaledPhysicsShape s when s.InnerShape == shape:
                            decorator = s;
                            offset = Matrix4x4.Scale(s.LocalScale);
                            return true;
                        case OffsetCenterOfMassPhysicsShape o when o.InnerShape == shape:
                            decorator = o;
                            offset = Matrix4x4.identity;
                            return true;
                    }
                }
            }

            decorator = null;
            offset = Matrix4x4.identity;
            return false;
        }

        // The compound that would gather this shape. That is one on the same GameObject, or else the nearest
        // ancestor compound when no GameObject in between has a shape, because the runtime's gather stops there.
        private static bool TryFindCompound(PhysicsShape shape, out CompoundPhysicsShape compound)
        {
            compound = null;
            if (shape.IsConsumedByDecoratorSibling())
                return false;

            foreach (CompoundPhysicsShape c in shape.GetComponents<CompoundPhysicsShape>())
            {
                if (c == shape) continue;

                compound = c;
                return true;
            }

            for (Transform t = shape.transform.parent; t; t = t.parent)
            {
                compound = t.GetComponent<CompoundPhysicsShape>();
                if (compound)
                    return true;

                if (t.GetComponent<PhysicsShape>())
                    return false;
            }

            return false;
        }

        private static bool UsesScaleRule(PhysicsShape shape)
            => shape is SpherePhysicsShape or CapsulePhysicsShape or CylinderPhysicsShape
                or TaperedCylinderPhysicsShape or TaperedCapsulePhysicsShape;

        #endregion

        #region Reflection

        private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        private static readonly FieldInfo RigidBodyShapeField = typeof(RigidPhysicsBody).GetField("physicsShape", InstanceFields);
        private static readonly FieldInfo CharacterShapeField = typeof(PhysicsCharacterBase).GetField("physicsShape", InstanceFields);
        private static readonly FieldInfo RagdollPartShapeField = typeof(PhysicsRagdollPart).GetField("physicsShape", InstanceFields);
        private static readonly FieldInfo CharacterUpField = typeof(PhysicsCharacterBase).GetField("up", InstanceFields);
        private static readonly FieldInfo VirtualShapeOffsetField = typeof(PhysicsCharacterVirtual).GetField("shapeOffset", InstanceFields);
        private static readonly FieldInfo VirtualPaddingField = typeof(PhysicsCharacterVirtual).GetField("characterPadding", InstanceFields);
        private static readonly FieldInfo VirtualInnerShapeField = typeof(PhysicsCharacterVirtual).GetField("innerBodyShape", InstanceFields);

        #endregion

        #region Inspector notices

        /// <summary>
        /// Inspector notes for what the runtime does with <paramref name="shape"/> that the Transform does not
        /// show. One is part of a non-uniform scale dropped by a shape that needs a uniform one. Another is a body
        /// nearby that builds from a different shape, which leaves this one out of the world.
        /// </summary>
        public static void DrawInspectorNotices(PhysicsShape shape)
        {
            bool hosted = TryGetHostedFrame(shape, out Component hostedBy, out _);
            if (hosted)
            {
                DrawHostedNotice(shape, hostedBy);
            }
            else if (!TryFindNearestHost(shape, out Component nearest))
            {
                // With no body, character or ragdoll above it, the shape is an implicit static collider. A compound
                // or decorator that builds it puts it in the world through that shape instead.
                if (!shape.IsUsedByConsumer())
                {
                    EditorGUILayout.HelpBox(
                        "Static collider: there is no Rigid Body on this GameObject or its parents, so Jolt adds this " +
                        "shape to the world as a static collider (like a Unity Collider without a Rigidbody). Add a " +
                        "Rigid Body to make it move.",
                        MessageType.None);
                }
            }
            else if (nearest is RigidPhysicsBody gatheringBody && !HasAssignedShape(gatheringBody))
            {
                string reason = !shape.enabled || !shape.gameObject.activeInHierarchy
                    ? "this shape (or its GameObject) is disabled"
                    : "it is reached only through a decorator or compound shape that the body does not gather";

                EditorGUILayout.HelpBox(
                    $"Not in the world: the Rigid Body on '{gatheringBody.name}' gathers the enabled shapes on its GameObject " +
                    $"and children, but {reason}.",
                    MessageType.Info);
            }
            else if (nearest is { } host)
            {
                PhysicsShape used = ResolveHostShape(host);
                string usedText = used
                    ? $"'{ObjectNames.NicifyVariableName(used.GetType().Name)}'" + (used.gameObject != host.gameObject ? $" on '{used.name}'" : "")
                    : "no shape";

                EditorGUILayout.HelpBox(
                    $"Not in the world: the {ObjectNames.NicifyVariableName(host.GetType().Name)} on '{host.name}' builds from " +
                    $"{usedText}, which does not include this shape. Assign this shape to it, or gather it with a " +
                    "compound shape.",
                    MessageType.Info);
            }

            if (!UsesScaleRule(shape))
                return;

            PhysicsShapeBuilder.DecomposeTRS(GetEffectiveDrawMatrix(shape), out _, out _, out Vector3 scale);
            Vector3 applied = GetScaleAppliedToShape(shape, scale);
            Vector3 abs = new(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            Vector3 appliedAbs = new(Mathf.Abs(applied.x), Mathf.Abs(applied.y), Mathf.Abs(applied.z));

            if ((abs - appliedAbs).sqrMagnitude < 1e-8f)
                return;

            string requirement = (shape is CylinderPhysicsShape or TaperedCylinderPhysicsShape)
                ? "the same X and Z scale"
                : "a uniform scale";

            EditorGUILayout.HelpBox(
                $"Jolt needs {requirement} for this shape. The scale reaching it is {Format(scale)}; " +
                $"Jolt uses {Format(appliedAbs)}, which is what the scene view draws.",
                MessageType.Info);
        }

        /// <summary>True for the triangle mesh, height field and plane shapes, which Jolt can only put on static bodies.</summary>
        public static bool IsStaticOnlyShape(PhysicsShape shape)
            => shape is MeshPhysicsShape or HeightFieldPhysicsShape or PlanePhysicsShape;

        private static void DrawHostedNotice(PhysicsShape shape, Component host)
        {
            if (host is not RigidPhysicsBody body)
                return;

            if (body.gameObject != shape.gameObject)
                EditorGUILayout.HelpBox($"Collider of the Rigid Body on '{body.name}'.", MessageType.None);

            if (!IsStaticOnlyShape(shape))
                return;

            MotionType motion = body.MotionType;
            if (motion == MotionType.Dynamic)
            {
                EditorGUILayout.HelpBox(
                    $"A {ObjectNames.NicifyVariableName(shape.GetType().Name)} cannot be on a dynamic body: Jolt cannot compute " +
                    "its mass, and triangle meshes do not collide with other meshes. The body falls back to Static " +
                    "at runtime. For a moving object use a Convex Hull Shape (or several convex shapes on child " +
                    "GameObjects).",
                    MessageType.Warning);
            }
            else if (motion == MotionType.Kinematic)
            {
                EditorGUILayout.HelpBox(
                    "Kinematic body with a static-only shape: it pushes dynamic bodies, but does not collide with other " +
                    "mesh, height field or plane shapes.",
                    MessageType.Info);
            }
        }

        private static bool TryFindNearestHost(PhysicsShape shape, out Component host)
        {
            for (Transform t = shape.transform; t; t = t.parent)
            {
                foreach (Component candidate in GetHosts(t))
                {
                    host = candidate;
                    return true;
                }
            }

            host = null;
            return false;
        }

        private static string Format(Vector3 v) => $"({v.x:0.###}, {v.y:0.###}, {v.z:0.###})";

        #endregion
    }
}
