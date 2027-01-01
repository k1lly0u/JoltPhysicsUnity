using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>
    /// Builds a <see cref="PhysicsRagdoll"/> on a character's bones, like Unity's Ragdoll Wizard. It adds capsules for
    /// the limbs, boxes for the pelvis and chest, a sphere for the head, swing-twist joints with human limits where
    /// knees and elbows bend one way only, and splits the total mass between the parts. The PhysicsRagdoll goes on
    /// the hips bone. Every change is recorded for Undo.
    /// </summary>
    public static class PhysicsRagdollBuilder
    {
        /// <summary>Build options.</summary>
        public sealed class Options
        {
            /// <summary>Total mass of all parts in kg.</summary>
            public float totalMass = 70f;
            /// <summary>Add box parts for the feet.</summary>
            public bool includeFeet;
            /// <summary>Add box parts for the hands.</summary>
            public bool includeHands;
            /// <summary>Object layer of the parts. 0 means the configuration's default moving layer.</summary>
            public uint objectLayer;
            /// <summary>Make the ragdoll follow the Animator. See <see cref="PhysicsRagdoll"/>.</summary>
            public bool followAnimation = true;
            /// <summary>Drive mode when following the animation.</summary>
            public RagdollDriveMode driveMode = RagdollDriveMode.Kinematic;
            /// <summary>Initial visual blend, where 0 shows the animation and 1 shows the bodies.</summary>
            public float physicsBlend;
            /// <summary>Render interpolation of the parts. Defaults to Interpolate, see <see cref="PhysicsRagdoll.interpolation"/>.</summary>
            public BodyInterpolation interpolation = BodyInterpolation.Interpolate;
        }

        /// <summary>The bones a ragdoll is built on. The hips, both upper and lower legs, the chest or spine and the head are required.</summary>
        public struct BoneMap
        {
            /// <summary>
            /// Pelvis, spine, chest, neck and head bones. The hips and head are required, and so is the chest or the
            /// spine.
            /// </summary>
            public Transform hips, spine, chest, neck, head;

            /// <summary>Left leg bones from thigh to toes. The upper and lower leg are required.</summary>
            public Transform leftUpperLeg, leftLowerLeg, leftFoot, leftToes;

            /// <summary>Right leg bones from thigh to toes. The upper and lower leg are required.</summary>
            public Transform rightUpperLeg, rightLowerLeg, rightFoot, rightToes;

            /// <summary>Left arm bones from upper arm to hand. Optional.</summary>
            public Transform leftUpperArm, leftLowerArm, leftHand;

            /// <summary>Right arm bones from upper arm to hand. Optional.</summary>
            public Transform rightUpperArm, rightLowerArm, rightHand;

            /// <summary>Reads the bones from a humanoid Animator.</summary>
            public static BoneMap FromAnimator(Animator animator)
            {
                if (!animator || !animator.isHuman)
                    throw new ArgumentException("A humanoid Animator (Avatar set to Humanoid) is required.", nameof(animator));

                Transform B(HumanBodyBones b) => animator.GetBoneTransform(b);
                return new BoneMap
                {
                    hips = B(HumanBodyBones.Hips),
                    spine = B(HumanBodyBones.Spine),
                    chest = B(HumanBodyBones.Chest),
                    neck = B(HumanBodyBones.Neck),
                    head = B(HumanBodyBones.Head),
                    leftUpperLeg = B(HumanBodyBones.LeftUpperLeg),
                    leftLowerLeg = B(HumanBodyBones.LeftLowerLeg),
                    leftFoot = B(HumanBodyBones.LeftFoot),
                    leftToes = B(HumanBodyBones.LeftToes),
                    rightUpperLeg = B(HumanBodyBones.RightUpperLeg),
                    rightLowerLeg = B(HumanBodyBones.RightLowerLeg),
                    rightFoot = B(HumanBodyBones.RightFoot),
                    rightToes = B(HumanBodyBones.RightToes),
                    leftUpperArm = B(HumanBodyBones.LeftUpperArm),
                    leftLowerArm = B(HumanBodyBones.LeftLowerArm),
                    leftHand = B(HumanBodyBones.LeftHand),
                    rightUpperArm = B(HumanBodyBones.RightUpperArm),
                    rightLowerArm = B(HumanBodyBones.RightLowerArm),
                    rightHand = B(HumanBodyBones.RightHand),
                };
            }
        }

        private struct Joint
        {
            /// <summary>World space twist axis and plane axis of the joint.</summary>
            public Vector3 twist, plane;

            /// <summary>Twist limits and swing half cone angles of the joint, in degrees.</summary>
            public float twistMin, twistMax, planeHalf, normalHalf;
        }

        /// <summary>Builds a ragdoll on a humanoid Animator's bones. Returns the PhysicsRagdoll, which is on the hips.</summary>
        public static PhysicsRagdoll BuildFromHumanoid(Animator animator, Options options = null)
        {
            BoneMap bones = BoneMap.FromAnimator(animator);
            return Build(bones, animator.transform, animator, options);
        }

        /// <summary>
        /// Builds a ragdoll on explicit bones. <paramref name="characterRoot"/> gives the character's right, up and
        /// forward directions. The bones should be in a T-pose or A-pose.
        /// </summary>
        public static PhysicsRagdoll Build(BoneMap b, Transform characterRoot, Animator animator = null, Options options = null)
        {
            options ??= new Options();

            Transform torso = b.chest ? b.chest : b.spine;
            Transform neckOrHead = b.neck ? b.neck : b.head;

            if (!b.hips || !torso || !b.head || !b.leftUpperLeg || !b.leftLowerLeg || !b.rightUpperLeg || !b.rightLowerLeg)
                throw new ArgumentException("Hips, chest (or spine), head and both upper/lower legs are required.");

            if (b.hips.GetComponentInParent<PhysicsRagdoll>() || b.hips.GetComponentInChildren<PhysicsRagdollPart>())
                throw new InvalidOperationException($"'{b.hips.name}' already has ragdoll parts. Remove them first (Tools > Jolt > Ragdoll > Remove Ragdoll).");

            Vector3 R = characterRoot.right, U = characterRoot.up, F = characterRoot.forward;
            Quaternion frame = characterRoot.rotation;

            Vector3 hipsPos = b.hips.position;
            Vector3 torsoBottom = b.spine ? b.spine.position : torso.position;
            Vector3 neckPos = neckOrHead.position;
            float hipWidth = Vector3.Distance(b.leftUpperLeg.position, b.rightUpperLeg.position);
            float shoulderWidth = b.leftUpperArm && b.rightUpperArm
                ? Vector3.Distance(b.leftUpperArm.position, b.rightUpperArm.position)
                : hipWidth * 1.6f;

            List<(PhysicsRagdollPart part, float massFraction)> created = new();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Create Jolt Ragdoll");

            // The pelvis is the root, a box from below the hips to the spine.
            {
                float height = Mathf.Max(Vector3.Distance(hipsPos, torsoBottom) * 1.6f, hipWidth * 0.6f);
                Vector3 center = hipsPos + U * (Vector3.Dot(torsoBottom - hipsPos, U) * 0.5f - height * 0.15f);
                Vector3 size = new Vector3(hipWidth * 1.7f, height, hipWidth * 1.1f);
                created.Add((AddPart(b.hips, Box(b.hips, center, size, frame), null, 0.15f, 1f, options), 0.15f));
            }

            // The chest is a box from the spine to the neck, attached to the chest bone.
            {
                float height = Mathf.Max(Vector3.Distance(torsoBottom, neckPos), 0.1f);
                Vector3 center = (torsoBottom + neckPos) * 0.5f;
                Vector3 size = new Vector3(shoulderWidth * 0.85f, height, shoulderWidth * 0.5f);
                Joint j = Ball(Dir(torsoBottom, neckPos, U), R, 25f, 30f, 20f);
                created.Add((AddPart(torso, Box(torso, center, size, frame), j, 0f, 2f, options), 0.30f));
            }

            // The head is a sphere above the head bone.
            {
                float radius = Mathf.Max(Vector3.Distance(neckPos, b.head.position) * 0.75f, shoulderWidth * 0.28f, 0.06f);
                Vector3 center = b.head.position + U * radius * 0.7f;
                Joint j = Ball(U, R, 50f, 40f, 30f);
                created.Add((AddPart(b.head, Sphere(b.head, center, radius), j, 0f, 0.5f, options), 0.08f));
            }

            // Legs
            foreach ((Transform upper, Transform lower, Transform foot, Transform toes) in new[]
                     {
                         (b.leftUpperLeg, b.leftLowerLeg, b.leftFoot, b.leftToes),
                         (b.rightUpperLeg, b.rightLowerLeg, b.rightFoot, b.rightToes),
                     })
            {
                Vector3 kneePos = lower.position;
                Vector3 anklePos = foot ? foot.position : lower.position + (lower.position - upper.position);

                Vector3 thighDir = Dir(upper.position, kneePos, -U);
                float thighLength = Vector3.Distance(upper.position, kneePos);
                created.Add((AddPart(upper, Capsule(upper, upper.position, kneePos, thighLength * 0.18f),
                    Ball(thighDir, R, 25f, 75f, 35f), 0f, 2f, options), 0.10f));

                float shinLength = Vector3.Distance(kneePos, anklePos);
                created.Add((AddPart(lower, Capsule(lower, kneePos, anklePos, shinLength * 0.13f),
                    Hinge(Dir(kneePos, anklePos, -U), -F, 130f), 0f, 1f, options), 0.05f));

                if (options.includeFeet && foot)
                {
                    Vector3 toePos = toes ? toes.position : anklePos + F * shinLength * 0.35f;
                    Vector3 footFlat = Vector3.ProjectOnPlane(toePos - anklePos, U);
                    float length = Mathf.Max(footFlat.magnitude * 1.4f, 0.12f);
                    Vector3 center = anklePos + footFlat.normalized * length * 0.35f - U * shinLength * 0.08f;
                    Vector3 size = new Vector3(length * 0.4f, shinLength * 0.15f, length);
                    created.Add((AddPart(foot, Box(foot, center, size, Quaternion.LookRotation(footFlat.sqrMagnitude > 0 ? footFlat : F, U)),
                        Ball(F, R, 10f, 35f, 15f), 0f, 0.4f, options), 0.015f));
                }
            }

            // Arms
            foreach ((Transform upper, Transform lower, Transform hand) in new[]
                     {
                         (b.leftUpperArm, b.leftLowerArm, b.leftHand),
                         (b.rightUpperArm, b.rightLowerArm, b.rightHand),
                     })
            {
                if (!upper || !lower)
                    continue;

                Vector3 elbowPos = lower.position;
                Vector3 wristPos = hand ? hand.position : elbowPos + (elbowPos - upper.position);

                Vector3 armDir = Dir(upper.position, elbowPos, R);
                float upperLength = Vector3.Distance(upper.position, elbowPos);
                created.Add((AddPart(upper, Capsule(upper, upper.position, elbowPos, upperLength * 0.17f),
                    Ball(armDir, F, 70f, 80f, 70f), 0f, 0.6f, options), 0.03f));

                // Without a hand part the forearm capsule also covers the hand.
                float forearmLength = Vector3.Distance(elbowPos, wristPos);
                Vector3 forearmEnd = options.includeHands || !hand ? wristPos : wristPos + (wristPos - elbowPos).normalized * forearmLength * 0.35f;
                created.Add((AddPart(lower, Capsule(lower, elbowPos, forearmEnd, forearmLength * 0.14f),
                    Hinge(Dir(elbowPos, wristPos, R), F, 140f), 0f, 0.4f, options), 0.025f));

                if (options.includeHands && hand)
                {
                    Vector3 handDir = Dir(elbowPos, wristPos, R);
                    float length = forearmLength * 0.45f;
                    Vector3 center = wristPos + handDir * length * 0.5f;
                    Vector3 size = new Vector3(length * 0.25f, length, length * 0.5f);
                    created.Add((AddPart(hand, Box(hand, center, size, Quaternion.LookRotation(F, handDir)),
                        Ball(handDir, F, 30f, 60f, 30f), 0f, 0.2f, options), 0.01f));
                }
            }

            // Masses
            float fractionSum = 0f;
            foreach ((PhysicsRagdollPart part, float massFraction) entry in created)
                fractionSum += entry.massFraction;

            foreach ((PhysicsRagdollPart part, float fraction) in created)
            {
                SerializedObject so = new SerializedObject(part);
                so.FindProperty("mass").floatValue = options.totalMass * fraction / fractionSum;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // The ragdoll component goes on the hips, which already has its part.
            PhysicsRagdoll ragdoll = Undo.AddComponent<PhysicsRagdoll>(b.hips.gameObject);
            SerializedObject ro = new SerializedObject(ragdoll);
            ro.FindProperty("followAnimation").boolValue = options.followAnimation;
            ro.FindProperty("animator").objectReferenceValue = animator;
            ro.FindProperty("driveMode").enumValueIndex = (int)options.driveMode;
            ro.FindProperty("physicsBlend").floatValue = Mathf.Clamp01(options.physicsBlend);
            ro.FindProperty("interpolationMode").enumValueIndex = (int)options.interpolation;
            ro.ApplyModifiedPropertiesWithoutUndo();
            ragdoll.RefreshParts();

            Undo.CollapseUndoOperations(undoGroup);
            return ragdoll;
        }

        /// <summary>Removes every ragdoll part, its shapes and the PhysicsRagdoll under <paramref name="root"/>.</summary>
        public static void RemoveRagdoll(Transform root)
        {
            int undoGroup = Undo.GetCurrentGroup();
            foreach (PhysicsRagdoll ragdoll in root.GetComponentsInChildren<PhysicsRagdoll>(true))
                Undo.DestroyObjectImmediate(ragdoll);

            foreach (PhysicsRagdollPart part in root.GetComponentsInChildren<PhysicsRagdollPart>(true))
            {
                GameObject go = part.gameObject;
                Undo.DestroyObjectImmediate(part);
                foreach (PhysicsShape shape in go.GetComponents<PhysicsShape>())
                    if (shape is RotatedTranslatedPhysicsShape)
                        Undo.DestroyObjectImmediate(shape);

                foreach (PhysicsShape shape in go.GetComponents<PhysicsShape>())
                    Undo.DestroyObjectImmediate(shape);
            }

            Undo.CollapseUndoOperations(undoGroup);
        }

        #region Joints

        private static Vector3 Dir(Vector3 from, Vector3 to, Vector3 fallback)
        {
            Vector3 d = to - from;
            return d.sqrMagnitude > 1e-8f ? d.normalized : fallback;
        }

        /// <summary>A ball joint that twists along the bone and swings about <paramref name="planeHint"/>, made perpendicular to the bone.</summary>
        private static Joint Ball(Vector3 twist, Vector3 planeHint, float twistHalf, float planeHalf, float normalHalf)
        {
            Vector3 plane = Vector3.ProjectOnPlane(planeHint, twist);
            if (plane.sqrMagnitude < 1e-6f)
                plane = Vector3.Cross(twist, Vector3.forward);

            return new Joint
            {
                twist = twist,
                plane = plane.normalized,
                twistMin = -twistHalf,
                twistMax = twistHalf,
                planeHalf = planeHalf,
                normalHalf = normalHalf,
            };
        }

        /// <summary>
        /// A one-way hinge for a knee or elbow. The hinge is the twist axis because only twist limits can be asymmetric.
        /// A positive rotation about <c>Cross(bone, bendDirection)</c> moves the bone toward <paramref name="bendDirection"/>.
        /// </summary>
        private static Joint Hinge(Vector3 bone, Vector3 bendDirection, float maxBend)
        {
            Vector3 bend = Vector3.ProjectOnPlane(bendDirection, bone);
            Vector3 axis = Vector3.Cross(bone, bend.sqrMagnitude > 1e-6f ? bend.normalized : Vector3.forward).normalized;
            return new Joint
            {
                twist = axis,
                plane = bone,
                twistMin = -3f,
                twistMax = maxBend,
                planeHalf = 3f,
                normalHalf = 3f,
            };
        }

        #endregion

        #region Parts and Shapes

        private static PhysicsRagdollPart AddPart(Transform bone, PhysicsShape shape, Joint? joint, float mass, float motorStrength, Options options)
        {
            PhysicsRagdollPart part = Undo.AddComponent<PhysicsRagdollPart>(bone.gameObject);
            SerializedObject so = new SerializedObject(part);
            so.FindProperty("physicsShape").objectReferenceValue = shape;
            so.FindProperty("objectLayer").uintValue = options.objectLayer;
            so.FindProperty("mass").floatValue = mass;
            so.FindProperty("motorStrength").floatValue = motorStrength;
            so.FindProperty("jointType").enumValueIndex = (int)PhysicsRagdollPart.JointPreset.Custom;

            if (joint.HasValue)
            {
                Joint j = joint.Value;
                SerializedProperty pj = so.FindProperty("parentJoint");
                pj.FindPropertyRelative("twistAxis").vector3Value = bone.InverseTransformDirection(j.twist).normalized;
                pj.FindPropertyRelative("planeAxis").vector3Value = bone.InverseTransformDirection(j.plane).normalized;
                pj.FindPropertyRelative("swingType").enumValueIndex = (int)SwingType.Cone;
                pj.FindPropertyRelative("normalHalfConeAngle").floatValue = j.normalHalf;
                pj.FindPropertyRelative("planeHalfConeAngle").floatValue = j.planeHalf;
                pj.FindPropertyRelative("twistMinAngle").floatValue = j.twistMin;
                pj.FindPropertyRelative("twistMaxAngle").floatValue = j.twistMax;
                pj.FindPropertyRelative("maxFrictionTorque").floatValue = 0.5f;
            }

            so.ApplyModifiedPropertiesWithoutUndo();
            return part;
        }

        // The part applies the bone's lossy scale to its shape, so sizes are stored in bone units.
        private static float BoneScale(Transform bone)
        {
            Vector3 s = bone.lossyScale;
            float scale = (Mathf.Abs(s.x) + Mathf.Abs(s.y) + Mathf.Abs(s.z)) / 3f;
            return scale > 1e-6f ? scale : 1f;
        }

        private static PhysicsShape Wrap(Transform bone, PhysicsShape inner, Vector3 worldCenter, Quaternion worldRotation)
        {
            RotatedTranslatedPhysicsShape rt = Undo.AddComponent<RotatedTranslatedPhysicsShape>(bone.gameObject);
            SerializedObject so = new SerializedObject(rt);
            so.FindProperty("innerShape").objectReferenceValue = inner;
            so.FindProperty("localPosition").vector3Value = bone.InverseTransformPoint(worldCenter);
            so.FindProperty("localRotation").quaternionValue = Quaternion.Inverse(bone.rotation) * worldRotation;
            so.ApplyModifiedPropertiesWithoutUndo();
            return rt;
        }

        private static PhysicsShape Capsule(Transform bone, Vector3 from, Vector3 to, float radius)
        {
            float scale = BoneScale(bone);
            float length = Vector3.Distance(from, to);
            radius = Mathf.Clamp(radius, 0.01f, length * 0.45f);

            CapsulePhysicsShape capsule = Undo.AddComponent<CapsulePhysicsShape>(bone.gameObject);
            SerializedObject so = new SerializedObject(capsule);
            so.FindProperty("radius").floatValue = radius / scale;
            so.FindProperty("halfHeightOfCylinder").floatValue = Mathf.Max(0.001f, length * 0.5f - radius) / scale;
            so.ApplyModifiedPropertiesWithoutUndo();

            Vector3 dir = Dir(from, to, Vector3.up);
            return Wrap(bone, capsule, (from + to) * 0.5f, Quaternion.FromToRotation(Vector3.up, dir));
        }

        private static PhysicsShape Box(Transform bone, Vector3 center, Vector3 size, Quaternion worldRotation)
        {
            float scale = BoneScale(bone);
            Vector3 half = size * 0.5f / scale;

            BoxPhysicsShape box = Undo.AddComponent<BoxPhysicsShape>(bone.gameObject);
            SerializedObject so = new SerializedObject(box);
            so.FindProperty("halfExtent").vector3Value = half;
            so.FindProperty("convexRadius").floatValue = Mathf.Min(0.02f / scale, Mathf.Min(half.x, Mathf.Min(half.y, half.z)) * 0.5f);
            so.ApplyModifiedPropertiesWithoutUndo();

            return Wrap(bone, box, center, worldRotation);
        }

        private static PhysicsShape Sphere(Transform bone, Vector3 center, float radius)
        {
            SpherePhysicsShape sphere = Undo.AddComponent<SpherePhysicsShape>(bone.gameObject);
            SerializedObject so = new SerializedObject(sphere);
            so.FindProperty("radius").floatValue = radius / BoneScale(bone);
            so.ApplyModifiedPropertiesWithoutUndo();

            return Wrap(bone, sphere, center, bone.rotation);
        }

        #endregion

        #region Menu

        [MenuItem("GameObject/Jolt/Ragdoll/Create Ragdoll From Humanoid", false, 20)]
        [MenuItem("Tools/Jolt/Ragdoll/Create Ragdoll From Humanoid")]
        private static void CreateFromSelection()
        {
            Animator animator = Selection.activeGameObject ? Selection.activeGameObject.GetComponentInParent<Animator>() : null;
            if (!animator || !animator.isHuman)
            {
                EditorUtility.DisplayDialog("Create Jolt Ragdoll", "Select a character with a humanoid Animator.", "OK");
                return;
            }

            try
            {
                PhysicsRagdoll ragdoll = BuildFromHumanoid(animator);
                Selection.activeGameObject = ragdoll.gameObject;
            }
            catch (Exception ex)
            {
                EditorUtility.DisplayDialog("Create Jolt Ragdoll", ex.Message, "OK");
            }
        }

        [MenuItem("Tools/Jolt/Ragdoll/Remove Ragdoll")]
        private static void RemoveFromSelection()
        {
            if (Selection.activeTransform)
                RemoveRagdoll(Selection.activeTransform.root);
        }

        #endregion
    }
}
