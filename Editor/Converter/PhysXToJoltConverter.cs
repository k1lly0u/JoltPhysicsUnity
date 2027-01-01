using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Jolt.Physics.Characters;
using Jolt.Physics.Configuration;
using UnityEditor;
using UnityEngine;
using U = UnityEngine;

namespace Jolt.Physics.Editor
{
    /// <summary>What happens to the PhysX components once their Jolt counterparts exist.</summary>
    public enum PhysXComponentHandling
    {
        /// <summary>Remove Rigidbody, Collider, Joint and CharacterController components.</summary>
        Remove,

        /// <summary>Disable colliders and character controllers, and make rigidbodies kinematic without gravity so PhysX leaves them alone.</summary>
        Disable,

        /// <summary>Leave them as they are. PhysX keeps simulating them too.</summary>
        Keep,
    }

    /// <summary>How well one PhysX component converted.</summary>
    public enum ConversionStatus
    {
        /// <summary>Converted with the same behaviour.</summary>
        Supported,

        /// <summary>Converted, but something behaves differently. The entry's note says what.</summary>
        Partial,

        /// <summary>Not converted, because Jolt or the package has no counterpart. The note says why.</summary>
        Unsupported,

        /// <summary>Left alone, usually because the GameObject already has the Jolt component.</summary>
        Skipped,
    }

    /// <summary>One line of the conversion report.</summary>
    public sealed class ConversionEntry
    {
        /// <summary>The GameObject the PhysX component is on.</summary>
        public GameObject GameObject;

        /// <summary>Hierarchy path of that GameObject, for the report.</summary>
        public string ObjectPath;

        /// <summary>Name of the PhysX component, such as Rigidbody or BoxCollider.</summary>
        public string Source;

        /// <summary>What it became in Jolt, or a dash when nothing was created.</summary>
        public string Target;

        /// <summary>How well it converted.</summary>
        public ConversionStatus Status;

        /// <summary>
        /// Details about the conversion, such as what behaves differently. Empty when there is nothing to add.
        /// </summary>
        public string Note;
    }

    /// <summary>Settings for <see cref="PhysXToJoltConverter.Run"/>.</summary>
    public sealed class ConversionOptions
    {
        /// <summary>What happens to the PhysX components once their Jolt counterparts exist. Default Remove.</summary>
        public PhysXComponentHandling Handling = PhysXComponentHandling.Remove;

        /// <summary>
        /// Give bodies a Jolt object layer named after their Unity layer, adding layers to the Jolt configuration with
        /// collisions copied from Unity's layer matrix.
        /// </summary>
        public bool MapLayers = true;

        /// <summary>Create PhysicsMaterialAssets from the colliders' PhysicsMaterials.</summary>
        public bool CreateMaterials = true;

        /// <summary>Folder for materials made from built-in PhysicsMaterials that have no asset of their own.</summary>
        public readonly string MaterialFolder = "Assets/Jolt Physics Materials";
    }

    /// <summary>
    /// Converts PhysX components, Unity's built-in physics, to Jolt components. Run it once with
    /// <c>apply: false</c> for a report of what would change, then with <c>apply: true</c>. Scene edits are undoable
    /// as one step.
    /// </summary>
    public sealed class PhysXToJoltConverter
    {
        private readonly ConversionOptions _options;
        private readonly bool _apply;
        private readonly List<ConversionEntry> _entries = new();
        private readonly Dictionary<U.PhysicsMaterial, PhysicsMaterialAsset> _materials = new();
        private readonly HashSet<GameObject> _bodyObjects = new();   // GameObjects that have or will have a RigidPhysicsBody.
        private readonly Dictionary<GameObject, int> _staticLayerBodies = new();
        private readonly HashSet<string> _plannedLayers = new();
        private JoltConfiguration _config;

        /// <summary>The report lines collected so far.</summary>
        public IReadOnlyList<ConversionEntry> Entries => _entries;

        private PhysXToJoltConverter(ConversionOptions options, bool apply)
        {
            _options = options ?? new ConversionOptions();
            _apply = apply;
        }

        /// <summary>Converts every PhysX component under <paramref name="roots"/>. With <paramref name="apply"/> false it only reports them.</summary>
        public static List<ConversionEntry> Run(IEnumerable<GameObject> roots, ConversionOptions options, bool apply)
        {
            PhysXToJoltConverter converter = new(options, apply);
            converter.Convert(roots.Where(r => r).ToList());
            return converter._entries;
        }

        #region Driver

        private void Convert(List<GameObject> roots)
        {
            _config = JoltProjectSettings.FindProjectConfiguration();
            if (_apply && !_config)
                _config = JoltProjectSettings.GetOrCreateProjectConfiguration();

            List<Rigidbody> bodies = Collect<Rigidbody>(roots);
            List<Collider> colliders = Collect<Collider>(roots);
            List<Joint> joints = Collect<Joint>(roots);

            foreach (Rigidbody rb in bodies)
                _bodyObjects.Add(rb.gameObject);

            foreach (GameObject root in roots)
            {
                foreach (RigidPhysicsBody existing in root.GetComponentsInChildren<RigidPhysicsBody>(true))
                    _bodyObjects.Add(existing.gameObject);
            }

            foreach (Rigidbody rb in bodies)
                ConvertRigidbody(rb);

            HashSet<GameObject> handledShapeObjects = new();
            foreach (Collider collider in colliders)
            {
                switch (collider)
                {
                    case CharacterController cc: ConvertCharacterController(cc); break;
                    case WheelCollider wheel:
                        Add(wheel, wheel.GetType().Name, "-", ConversionStatus.Unsupported,
                            "Rebuild the vehicle with the Jolt vehicle components (Wheeled Vehicle constraint and Vehicle Wheel).");

                        break;
                    default: ConvertCollider(collider, handledShapeObjects); break;
                }
            }

            foreach (Joint joint in joints)
                ConvertJoint(joint);

            ReportOtherComponents(roots);

            if (_apply)
            {
                HandlePhysXComponents(joints, colliders, bodies);
                if (_config)
                    AssetDatabase.SaveAssetIfDirty(_config);

                AssetDatabase.SaveAssets();
            }
        }

        private static List<T> Collect<T>(List<GameObject> roots) where T : Component
        {
            List<T> list = new();
            HashSet<T> seen = new();
            foreach (GameObject root in roots)
            {
                foreach (T c in root.GetComponentsInChildren<T>(true))
                {
                    if (seen.Add(c))
                        list.Add(c);
                }
            }

            return list;
        }

        #endregion

        #region Rigidbody

        private void ConvertRigidbody(Rigidbody rb)
        {
            GameObject go = rb.gameObject;
            if (go.TryGetComponent(out RigidPhysicsBody _))
            {
                Add(rb, "Rigidbody", "Rigid Body", ConversionStatus.Skipped, "Already has a Rigid Body.");
                return;
            }

            List<string> notes = new();
            ConversionStatus status = ConversionStatus.Supported;

            AllowedDOFs dofs = (AllowedDOFs)(~((int)rb.constraints >> 1) & 0x3f);
            MotionType motion = rb.isKinematic ? MotionType.Kinematic : MotionType.Dynamic;

            if (dofs == AllowedDOFs.None)
            {
                if (motion == MotionType.Dynamic)
                {
                    motion = MotionType.Kinematic;
                    notes.Add("All axes frozen: Jolt needs a free axis, made kinematic");
                    status = ConversionStatus.Partial;
                }

                dofs = AllowedDOFs.All;
            }

            BodyInterpolation interpolation = rb.interpolation == RigidbodyInterpolation.None ? BodyInterpolation.None : BodyInterpolation.Interpolate;
            if (rb.interpolation == RigidbodyInterpolation.Extrapolate)
            {
                notes.Add("Extrapolate uses Interpolate");
                status = ConversionStatus.Partial;
            }

            MotionQuality quality = rb.collisionDetectionMode == CollisionDetectionMode.Discrete ? MotionQuality.Discrete : MotionQuality.LinearCast;
            if (!rb.automaticCenterOfMass || !rb.automaticInertiaTensor)
            {
                notes.Add("custom center of mass / inertia tensor not converted (set RigidPhysicsBody.centerOfMass from script)");
                status = ConversionStatus.Partial;
            }

            uint? layer = MapLayer(go, motion != MotionType.Static, notes);

            bool hasShapeSource = rb.GetComponentsInChildren<Collider>(true).Any(c =>
                c is not (WheelCollider or CharacterController) && c.GetComponentInParent<Rigidbody>(true) == rb);

            if (!hasShapeSource)
            {
                notes.Add("no collider converts to a shape, so the body collides with nothing; add a shape");
                status = ConversionStatus.Partial;
            }

            (float friction, float bounce)? surface = FindBodySurface(rb);

            if (_apply)
            {
                RigidPhysicsBody body = Undo.AddComponent<RigidPhysicsBody>(go);
                using JoltComponentSetup s = JoltComponentSetup.For(body);
                s.SetEnum("motionType", motion);
                s.Set("followTransform", true);
                s.SetEnum("allowedDoFs", dofs);
                s.SetEnum("interpolationMode", interpolation);
                s.SetEnum("motionQuality", quality);
                s.SetEnum("overrideMassProperties", OverrideMassProperties.CalculateInertia);
                s.Set("explicitMass", Mathf.Max(1e-4f, rb.mass));
                s.Set("linearDamping", rb.linearDamping);
                s.Set("angularDampingFactor", rb.angularDamping);
                s.Set("maxAngularSpeed", rb.maxAngularVelocity);
                s.Set("maxLinearVelocity", Mathf.Min(rb.maxLinearVelocity, 1e5f));
                s.Set("gravityFactor", rb.useGravity ? 1f : 0f);

                if (surface is { } f)
                {
                    s.Set("friction", f.friction);
                    s.Set("restitution", f.bounce);
                }

                ApplyLayer(s, layer);
            }

            string target = $"Rigid Body ({motion}, {rb.mass:0.###} kg)";
            Add(rb, "Rigidbody", target, status, string.Join("; ", notes));
        }

        // Jolt friction lives on the body, so the first collider material of the body is used.
        private static (float, float)? FindBodySurface(Rigidbody rb)
        {
            foreach (Collider c in rb.GetComponentsInChildren<Collider>(true))
            {
                if (c.GetComponentInParent<Rigidbody>(true) != rb)
                    continue;

                if (c.sharedMaterial)
                    return (c.sharedMaterial.dynamicFriction, c.sharedMaterial.bounciness);
            }

            return null;
        }

        #endregion

        #region Colliders

        private void ConvertCollider(Collider collider, HashSet<GameObject> handledShapeObjects)
        {
            GameObject go = collider.gameObject;
            string source = collider.GetType().Name;

            // Shapes from an earlier conversion are already there. Do not add a second set.
            if (!handledShapeObjects.Contains(go) && go.GetComponent<PhysicsShape>())
            {
                Add(collider, source, "-", ConversionStatus.Skipped, "The GameObject already has Jolt shapes.");
                return;
            }

            handledShapeObjects.Add(go);

            List<string> notes = new();
            ConversionStatus status = ConversionStatus.Supported;
            Rigidbody owner = collider.GetComponentInParent<Rigidbody>(true);
            bool moving = owner;

            ShapePlan plan = PlanShape(collider, owner, notes, ref status);
            if (plan == null)
            {
                Add(collider, source, "-", ConversionStatus.Unsupported, string.Join("; ", notes));
                return;
            }

            // Triggers. Jolt sensors are per body.
            GameObject host = go;
            string bodyNote = null;
            MotionType? sensorBody = null;

            if (collider.isTrigger)
            {
                if (owner && AllCollidersOfBodyAreTriggers(owner))
                {
                    if (_apply && owner.TryGetComponent(out RigidPhysicsBody ownerBody))
                        using (JoltComponentSetup s = JoltComponentSetup.For(ownerBody))
                            s.Set("isSensor", true);

                    bodyNote = "body is a sensor (trigger)";
                }
                else if (!owner && OnlyTriggersHere(go))
                {
                    sensorBody = MotionType.Static;
                    bodyNote = "static sensor body (trigger)";
                }
                else
                {
                    sensorBody = owner ? MotionType.Kinematic : MotionType.Static;
                    host = null; // A child GameObject, created below.
                    bodyNote = $"trigger moved to child '{go.name} Trigger' with a {(owner ? "kinematic" : "static")} sensor body, " +
                               "because Jolt sensors are per body and this body also has solid colliders";

                    status = Worst(status, ConversionStatus.Partial);
                }
            }

            // A static collider on a Unity layer needs a static body to carry the object layer.
            uint? staticLayer = null;
            if (!owner && sensorBody == null && _options.MapLayers && go.layer != 0)
            {
                if (_staticLayerBodies.TryGetValue(go, out _) || HasStaticLayerBodyAbove(go))
                {
                    // An ancestor's static body gathers this shape, and it keeps that body's layer.
                }
                else
                {
                    staticLayer = MapLayer(go, moving: false, notes);
                    if (staticLayer != null)
                    {
                        _staticLayerBodies[go] = go.layer;
                        sensorBody = MotionType.Static;
                        bodyNote = $"static body on object layer '{LayerMask.LayerToName(go.layer)}'";
                    }
                }
            }
            else if (sensorBody != null && !owner)
            {
                staticLayer = MapLayer(go, moving: false, notes);
            }

            PhysicsMaterialAsset material = ConvertMaterial(collider.sharedMaterial, notes);
            if (material && plan.ShapeType == typeof(HeightFieldPhysicsShape))
            {
                notes.Add($"material '{material.name}' created, but Height Field shapes have no material slot, so the terrain uses its body's friction");
                status = Worst(status, ConversionStatus.Partial);
            }

            if (_apply)
            {
                if (!host)
                {
                    host = new GameObject(go.name + " Trigger") { layer = go.layer };
                    Undo.RegisterCreatedObjectUndo(host, "Convert PhysX to Jolt");
                    host.transform.SetParent(go.transform, false);
                }

                PhysicsShape shape = CreateShape(host, plan);
                shape.enabled = collider.enabled;
                AssignMaterial(shape, material);

                if (sensorBody is MotionType sensorMotion && !host.TryGetComponent(out RigidPhysicsBody _))
                {
                    RigidPhysicsBody body = Undo.AddComponent<RigidPhysicsBody>(host);
                    using JoltComponentSetup s = JoltComponentSetup.For(body);
                    s.SetEnum("motionType", sensorMotion);
                    s.Set("isSensor", collider.isTrigger);
                    s.Set("followTransform", true);
                    ApplyLayer(s, staticLayer ?? (owner ? MapLayer(owner.gameObject, true, null) : null));
                }
            }

            if (!collider.enabled)
                notes.Add("disabled, shape disabled too");

            if (bodyNote != null)
                notes.Insert(0, bodyNote);

            if (moving && plan.StaticOnly)
            {
                notes.Add(owner.isKinematic
                    ? "on a kinematic body: Jolt does not collide mesh and height field shapes with each other"
                    : "Terrain Collider on a non-kinematic Rigidbody, which Unity does not support either: a height field has " +
                      "no volume, so make the body kinematic or static");

                status = Worst(status, owner.isKinematic ? ConversionStatus.Partial : ConversionStatus.Unsupported);
            }

            Add(collider, source, plan.Description, Worst(status, plan.Status), string.Join("; ", notes.Concat(plan.Notes)));
        }

        private sealed class ShapePlan
        {
            /// <summary>The Jolt shape component to add.</summary>
            public Type ShapeType;

            /// <summary>Sets the shape's fields after it is added.</summary>
            public Action<JoltComponentSetup> Setup;

            /// <summary>
            /// Offset of the collider from its GameObject. A non-zero one adds a Rotated Translated shape.
            /// </summary>
            public Vector3 Center;

            /// <summary>Rotation of the shape on its GameObject, such as for a capsule direction.</summary>
            public Quaternion Rotation = Quaternion.identity;

            /// <summary>What the shape becomes, for the report.</summary>
            public string Description;

            /// <summary>True for shapes Jolt cannot simulate on a moving body, such as a mesh.</summary>
            public bool StaticOnly;

            /// <summary>How well the shape converts.</summary>
            public ConversionStatus Status = ConversionStatus.Supported;

            /// <summary>Report notes about the shape.</summary>
            public readonly List<string> Notes = new();

            /// <summary>True when the shape needs a Rotated Translated shape for its center or rotation.</summary>
            public bool NeedsOffset => Center.sqrMagnitude > 1e-12f || Quaternion.Angle(Rotation, Quaternion.identity) > 1e-3f;
        }

        private ShapePlan PlanShape(Collider collider, Rigidbody owner, List<string> notes, ref ConversionStatus status)
        {
            Vector3 scale = collider.transform.lossyScale;
            switch (collider)
            {
                case BoxCollider box:
                {
                    Vector3 half = new(Mathf.Abs(box.size.x) * 0.5f, Mathf.Abs(box.size.y) * 0.5f, Mathf.Abs(box.size.z) * 0.5f);
                    half = Vector3.Max(half, Vector3.one * 1e-3f);
                    float minHalf = Mathf.Min(half.x, Mathf.Min(half.y, half.z));
                    return new ShapePlan
                    {
                        ShapeType = typeof(BoxPhysicsShape),
                        Center = box.center,
                        Description = "Box Shape",
                        Setup = s => s.Set("halfExtent", half).Set("convexRadius", Mathf.Min(0.05f, minHalf * 0.5f)),
                    };
                }

                case SphereCollider sphere:
                {
                    ShapePlan plan = new()
                    {
                        ShapeType = typeof(SpherePhysicsShape),
                        Center = sphere.center,
                        Description = "Sphere Shape",
                        Setup = s => s.Set("radius", Mathf.Max(1e-3f, sphere.radius)),
                    };

                    NoteNonUniform(plan, scale, uniformAll: true);
                    return plan;
                }

                case CapsuleCollider capsule:
                {
                    float radius = Mathf.Max(1e-3f, capsule.radius);
                    float halfCylinder = capsule.height * 0.5f - radius;
                    Quaternion rotation = capsule.direction switch
                    {
                        0 => Quaternion.Euler(0f, 0f, 90f),
                        2 => Quaternion.Euler(90f, 0f, 0f),
                        _ => Quaternion.identity,
                    };

                    ShapePlan plan;
                    if (halfCylinder < 1e-3f)
                    {
                        plan = new ShapePlan
                        {
                            ShapeType = typeof(SpherePhysicsShape),
                            Center = capsule.center,
                            Description = "Sphere Shape (capsule shorter than its diameter)",
                            Setup = s => s.Set("radius", radius),
                        };
                    }
                    else
                    {
                        plan = new ShapePlan
                        {
                            ShapeType = typeof(CapsulePhysicsShape),
                            Center = capsule.center,
                            Rotation = rotation,
                            Description = "Capsule Shape" + (capsule.direction != 1 ? $" (along {"XYZ"[capsule.direction]})" : ""),
                            Setup = s => s.Set("radius", radius).Set("halfHeightOfCylinder", halfCylinder),
                        };
                    }

                    NoteNonUniform(plan, scale, uniformAll: true);
                    return plan;
                }

                case MeshCollider meshCollider:
                {
                    Mesh mesh = meshCollider.sharedMesh;
                    if (!mesh)
                    {
                        notes.Add("Mesh Collider has no mesh");
                        return null;
                    }

                    // Unity requires Convex on a non-kinematic Rigidbody. It reports an error and the collider does
                    // not simulate. So the hull is what the body needs to fall and tumble in Jolt too.
                    bool dynamicOwner = owner && !owner.isKinematic;
                    ShapePlan plan = meshCollider.convex || dynamicOwner
                        ? new ShapePlan
                        {
                            ShapeType = typeof(ConvexHullPhysicsShape),
                            Description = $"Convex Hull Shape ('{mesh.name}')",
                            Setup = s => s.Set("sourceMesh", mesh),
                        }
                        : new ShapePlan
                        {
                            ShapeType = typeof(MeshPhysicsShape),
                            Description = $"Mesh Shape ('{mesh.name}')",
                            StaticOnly = true,
                            Setup = s => s.Set("sourceMesh", mesh),
                        };

                    if (!meshCollider.convex && dynamicOwner)
                    {
                        plan.Notes.Add("Convex is off on a non-kinematic Rigidbody, which Unity does not support either: converted " +
                                       "to a convex hull of the mesh. For a concave moving shape, build a compound of convex shapes");

                        plan.Status = ConversionStatus.Partial;
                    }

                    if (!mesh.isReadable)
                    {
                        plan.Notes.Add($"mesh '{mesh.name}' is not Read/Write enabled: turn it on in the model import settings, or the shape is empty in builds");
                        plan.Status = ConversionStatus.Partial;
                    }

                    return plan;
                }

                case TerrainCollider terrain:
                {
                    TerrainData data = terrain.terrainData;
                    if (!data)
                    {
                        notes.Add("Terrain Collider has no Terrain Data");
                        return null;
                    }

                    return new ShapePlan
                    {
                        ShapeType = typeof(HeightFieldPhysicsShape),
                        Description = $"Height Field Shape ('{data.name}')",
                        StaticOnly = true,
                        Setup = s => s.Set("terrainData", data),
                    };
                }

                default:
                    notes.Add($"{collider.GetType().Name} has no Jolt counterpart");
                    return null;
            }
        }

        private static void NoteNonUniform(ShapePlan plan, Vector3 scale, bool uniformAll)
        {
            Vector3 a = new(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
            float max = Mathf.Max(a.x, Mathf.Max(a.y, a.z));
            float min = Mathf.Min(a.x, Mathf.Min(a.y, a.z));

            if (max - min <= 1e-4f * Mathf.Max(1f, max))
                return;

            plan.Notes.Add("non-uniform scale: Jolt scales spheres and capsules by the average axis, Unity by the largest");
            plan.Status = ConversionStatus.Partial;
        }

        // Creates the leaf shape. When the collider has a center or a capsule direction, the leaf is wrapped in a
        // Rotated Translated shape on the same GameObject, because the body or static collider gathers only the
        // outermost shape.
        private PhysicsShape CreateShape(GameObject host, ShapePlan plan)
        {
            PhysicsShape leaf = (PhysicsShape)Undo.AddComponent(host, plan.ShapeType);
            using (JoltComponentSetup s = JoltComponentSetup.For(leaf))
                plan.Setup?.Invoke(s);

            if (!plan.NeedsOffset)
                return leaf;

            RotatedTranslatedPhysicsShape decorator = Undo.AddComponent<RotatedTranslatedPhysicsShape>(host);
            using (JoltComponentSetup s = JoltComponentSetup.For(decorator))
            {
                s.Set("innerShape", leaf);
                s.Set("localPosition", plan.Center);
                s.Set("localRotation", plan.Rotation);
            }

            return decorator;
        }

        private static bool AllCollidersOfBodyAreTriggers(Rigidbody rb)
        {
            foreach (Collider c in rb.GetComponentsInChildren<Collider>(true))
            {
                if (c is CharacterController || c.GetComponentInParent<Rigidbody>(true) != rb)
                    continue;

                if (!c.isTrigger)
                    return false;
            }

            return true;
        }

        // True when a static sensor body on `go` would gather only trigger colliders.
        private static bool OnlyTriggersHere(GameObject go)
        {
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
            {
                if (c is CharacterController || c.GetComponentInParent<Rigidbody>(true))
                    continue;

                if (!c.isTrigger)
                    return false;
            }

            return true;
        }

        private bool HasStaticLayerBodyAbove(GameObject go)
        {
            for (Transform t = go.transform.parent; t; t = t.parent)
                if (_staticLayerBodies.ContainsKey(t.gameObject) || t.GetComponent<RigidPhysicsBody>())
                    return true;

            return false;
        }

        #endregion

        #region Materials

        private PhysicsMaterialAsset ConvertMaterial(U.PhysicsMaterial source, List<string> notes)
        {
            if (!source || !_options.CreateMaterials)
                return null;

            if (_materials.TryGetValue(source, out PhysicsMaterialAsset cached))
                return cached;

            string path = MaterialPathFor(source);
            PhysicsMaterialAsset asset = AssetDatabase.LoadAssetAtPath<PhysicsMaterialAsset>(path);

            if (!asset && _apply)
            {
                asset = ScriptableObject.CreateInstance<PhysicsMaterialAsset>();
                string dir = Path.GetDirectoryName(path);

                if (!AssetDatabase.IsValidFolder(dir))
                {
                    Directory.CreateDirectory(dir);
                    AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                }

                AssetDatabase.CreateAsset(asset, path);
            }

            if (asset && _apply)
            {
                using JoltComponentSetup s = JoltComponentSetup.For(asset);
                s.Set("friction", Mathf.Max(0f, source.dynamicFriction));
                s.Set("bounciness", Mathf.Clamp01(source.bounciness));
                s.Set("frictionCombine", (int)MapCombine(source.frictionCombine));
                s.Set("bounceCombine", (int)MapCombine(source.bounceCombine));
            }

            if (!Mathf.Approximately(source.staticFriction, source.dynamicFriction))
                notes?.Add($"'{source.name}': Jolt has one friction value; dynamic friction {source.dynamicFriction:0.##} used");

            _materials[source] = asset;
            return asset;
        }

        private string MaterialPathFor(U.PhysicsMaterial source)
        {
            string sourcePath = AssetDatabase.GetAssetPath(source);
            string fileName = MakeFileName(source.name) + " (Jolt).asset";

            if (!string.IsNullOrEmpty(sourcePath) && sourcePath.StartsWith("Assets/"))
                return Path.Combine(Path.GetDirectoryName(sourcePath), fileName).Replace('\\', '/');

            return $"{_options.MaterialFolder}/{fileName}";
        }

        private static string MakeFileName(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars())
                name = name.Replace(c, '_');

            return string.IsNullOrEmpty(name) ? "PhysicsMaterial" : name;
        }

        private static JoltMaterialCombine MapCombine(PhysicsMaterialCombine combine) => combine switch
        {
            PhysicsMaterialCombine.Minimum => JoltMaterialCombine.Minimum,
            PhysicsMaterialCombine.Multiply => JoltMaterialCombine.Multiply,
            PhysicsMaterialCombine.Maximum => JoltMaterialCombine.Maximum,
            _ => JoltMaterialCombine.Average,
        };

        // The material goes on the leaf shape inside the Rotated Translated wrapper. The body friction was already
        // set from it, and bodies and static colliders take their friction from the root shape's material anyway.
        private static void AssignMaterial(PhysicsShape shape, PhysicsMaterialAsset material)
        {
            if (!material)
                return;

            PhysicsShape leaf = shape is RotatedTranslatedPhysicsShape rt && rt.InnerShape ? rt.InnerShape : shape;
            if (!leaf.SupportsMaterial)
                return;

            using JoltComponentSetup s = JoltComponentSetup.For(leaf);
            s.Set("material", material);
        }

        #endregion

        #region Joints

        private void ConvertJoint(Joint joint)
        {
            string source = joint.GetType().Name;
            List<string> notes = new();
            ConversionStatus status = ConversionStatus.Supported;

            if (joint.connectedArticulationBody)
            {
                Add(joint, source, "-", ConversionStatus.Unsupported, "Connected to an ArticulationBody, which Jolt has no counterpart for.");
                return;
            }

            if (!_bodyObjects.Contains(joint.gameObject))
            {
                Add(joint, source, "-", ConversionStatus.Unsupported, "The joint's Rigidbody is not converted.");
                return;
            }

            GameObject connected = joint.connectedBody ? joint.connectedBody.gameObject : null;
            if (connected && !_bodyObjects.Contains(connected))
            {
                notes.Add($"connected body '{connected.name}' is not part of this conversion; convert it too, then set Body 2");
                status = ConversionStatus.Partial;
            }

            Type targetType;
            Action<JoltComponentSetup> setup;
            string target;
            bool explicitConnectedAnchor = false;

            switch (joint)
            {
                case FixedJoint:
                    targetType = typeof(FixedPhysicsConstraint);
                    target = "Fixed Constraint";
                    setup = null;
                    break;

                case HingeJoint hinge:
                    targetType = typeof(HingePhysicsConstraint);
                    target = "Hinge Constraint";
                    setup = PlanHinge(hinge, notes, ref status);
                    break;

                case SpringJoint spring:
                    targetType = typeof(DistancePhysicsConstraint);
                    target = "Distance Constraint (spring)";
                    explicitConnectedAnchor = true;
                    setup = PlanSpring(spring, notes);
                    break;

                case CharacterJoint character:
                    targetType = typeof(SwingTwistPhysicsConstraint);
                    target = "Swing Twist Constraint";
                    setup = PlanCharacterJoint(character, notes, ref status);
                    break;

                case ConfigurableJoint configurable:
                    targetType = typeof(SixDOFPhysicsConstraint);
                    target = "Six DOF Constraint";
                    setup = PlanConfigurable(configurable, notes, ref status);
                    break;

                default:
                    Add(joint, source, "-", ConversionStatus.Unsupported, $"{source} has no Jolt counterpart.");
                    return;
            }

            if (_apply)
            {
                Component constraint = Undo.AddComponent(joint.gameObject, targetType);
                using JoltComponentSetup s = JoltComponentSetup.For(constraint);
                RigidPhysicsBody body2 = connected ? connected.GetComponent<RigidPhysicsBody>() : null;

                if (body2)
                    s.Set("body2", body2);

                s.Set("enableCollision", joint.enableCollision);

                Vector3 axis = joint.axis.sqrMagnitude > 1e-12f ? joint.axis.normalized : Vector3.right;
                s.Set("anchor", joint.anchor);
                s.Set("axis", axis);
                s.Set("secondaryAxis", Perpendicular(axis, joint is ConfigurableJoint cj ? cj.secondaryAxis
                                                          : joint is CharacterJoint chj ? chj.swingAxis : Vector3.up));

                if (explicitConnectedAnchor || !joint.autoConfigureConnectedAnchor)
                {
                    s.Set("autoConfigureConnectedAnchor", false);
                    s.Set("connectedAnchor", ConnectedAnchor(joint));
                }
                else
                {
                    s.Set("autoConfigureConnectedAnchor", true);
                }

                s.Set("breakForce", joint.breakForce);
                s.Set("breakTorque", joint.breakTorque);
                setup?.Invoke(s);
            }

            Add(joint, source, target, status, string.Join("; ", notes));
        }

        private static Vector3 ConnectedAnchor(Joint joint)
        {
            if (!joint.autoConfigureConnectedAnchor)
                return joint.connectedAnchor;

            Vector3 world = joint.transform.TransformPoint(joint.anchor);
            return joint.connectedBody ? joint.connectedBody.transform.InverseTransformPoint(world) : world;
        }

        private static Vector3 Perpendicular(Vector3 axis, Vector3 preferred)
        {
            Vector3 p = preferred - Vector3.Dot(preferred, axis) * axis;
            if (p.sqrMagnitude < 1e-6f)
            {
                Vector3 fallback = Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.forward;
                p = fallback - Vector3.Dot(fallback, axis) * axis;
            }

            return p.normalized;
        }

        private static Action<JoltComponentSetup> PlanHinge(HingeJoint hinge, List<string> notes, ref ConversionStatus status)
        {
            JointLimits limits = hinge.limits;
            float min = Mathf.Clamp(limits.min, -180f, 0f);
            float max = Mathf.Clamp(limits.max, 0f, 180f);

            if (hinge.useLimits && (!Mathf.Approximately(min, limits.min) || !Mathf.Approximately(max, limits.max)))
            {
                notes.Add($"limits [{limits.min:0.#}, {limits.max:0.#}] clamped to [{min:0.#}, {max:0.#}] (Jolt hinge limits must include 0)");
                status = Worst(status, ConversionStatus.Partial);
            }

            if (hinge.useLimits && limits.bounciness > 0f)
            {
                notes.Add("limit bounciness is not supported");
                status = Worst(status, ConversionStatus.Partial);
            }

            MotorState state = MotorState.Off;
            if (hinge.useMotor)
                state = MotorState.Velocity;
            else if (hinge.useSpring)
                state = MotorState.Position;

            if (hinge.useMotor && hinge.useSpring)
            {
                notes.Add("motor and spring both on: the motor is used");
                status = Worst(status, ConversionStatus.Partial);
            }

            if (hinge.useSpring && !hinge.useMotor)
                notes.Add("spring becomes a position motor (stiffness N m/rad); check the strength in play mode");

            if (hinge.useMotor && hinge.motor.freeSpin)
            {
                notes.Add("Free Spin is not supported (the motor also brakes)");
                status = Worst(status, ConversionStatus.Partial);
            }

            JointMotor motor = hinge.motor;
            JointSpring spring = hinge.spring;

            return s =>
            {
                s.Set("useLimits", hinge.useLimits);
                s.Set("minLimit", min);
                s.Set("maxLimit", max);
                s.SetEnum("motorState", state);

                if (hinge.useMotor)
                {
                    s.Set("targetAngularVelocity", motor.targetVelocity);
                    s.Set("motor.minTorqueLimit", -Mathf.Abs(motor.force));
                    s.Set("motor.maxTorqueLimit", Mathf.Abs(motor.force));
                }
                else if (hinge.useSpring)
                {
                    s.Set("targetAngle", Mathf.Clamp(spring.targetPosition, -180f, 180f));
                    s.SetEnum("motor.springSettings.springMode", SpringMode.StiffnessAndDamping);
                    s.Set("motor.springSettings.frequencyOrStiffness", spring.spring);
                    s.Set("motor.springSettings.damping", spring.damper);
                }
            };
        }

        private static Action<JoltComponentSetup> PlanSpring(SpringJoint spring, List<string> notes)
        {
            float min = Mathf.Max(0f, Mathf.Min(spring.minDistance, spring.maxDistance));
            float max = Mathf.Max(min, Mathf.Max(spring.minDistance, spring.maxDistance));

            if (spring.tolerance > 0.025f + 1e-4f)
                notes.Add("Tolerance is not used");

            return s =>
            {
                s.Set("minDistance", min);
                s.Set("maxDistance", max);
                s.SetEnum("limitsSpring.springMode", SpringMode.StiffnessAndDamping);
                s.Set("limitsSpring.frequencyOrStiffness", spring.spring);
                s.Set("limitsSpring.damping", spring.damper);
            };
        }

        private static Action<JoltComponentSetup> PlanCharacterJoint(CharacterJoint joint, List<string> notes, ref ConversionStatus status)
        {
            float twistMin = joint.lowTwistLimit.limit;
            float twistMax = joint.highTwistLimit.limit;
            float plane = Mathf.Clamp(joint.swing1Limit.limit, 0f, 180f);
            float normal = Mathf.Clamp(joint.swing2Limit.limit, 0f, 180f);

            if (joint.twistLimitSpring.spring > 0f || joint.swingLimitSpring.spring > 0f
                || joint.lowTwistLimit.bounciness > 0f || joint.swing1Limit.bounciness > 0f)
            {
                notes.Add("soft (spring) limits and limit bounciness are not converted");
                status = Worst(status, ConversionStatus.Partial);
            }

            return s =>
            {
                s.SetEnum("swingType", SwingType.Cone);
                s.Set("twistMinAngle", Mathf.Min(twistMin, twistMax));
                s.Set("twistMaxAngle", Mathf.Max(twistMin, twistMax));
                s.Set("planeHalfConeAngle", plane);
                s.Set("normalHalfConeAngle", normal);
            };
        }

        private static Action<JoltComponentSetup> PlanConfigurable(ConfigurableJoint joint, List<string> notes, ref ConversionStatus status)
        {
            if (HasDrive(joint.xDrive) || HasDrive(joint.yDrive) || HasDrive(joint.zDrive) || HasDrive(joint.angularXDrive)
                || HasDrive(joint.angularYZDrive) || HasDrive(joint.slerpDrive))
            {
                notes.Add("drives (target position / rotation springs) are not converted; set the axis motors on the Six DOF Constraint");
                status = Worst(status, ConversionStatus.Partial);
            }

            if (joint.configuredInWorldSpace || joint.swapBodies)
            {
                notes.Add("Configured In World Space / Swap Bodies are not supported");
                status = Worst(status, ConversionStatus.Partial);
            }

            if (joint.angularXLimitSpring.spring > 0f || joint.angularYZLimitSpring.spring > 0f)
            {
                notes.Add("soft angular limits are not converted");
                status = Worst(status, ConversionStatus.Partial);
            }

            float linear = joint.linearLimit.limit;
            SoftJointLimitSpring linearSpring = joint.linearLimitSpring;
            SwingType swing = joint.angularYMotion == joint.angularZMotion ? SwingType.Cone : SwingType.Pyramid;

            return s =>
            {
                s.SetEnum("swingType", swing);
                SetAxis(s, "translationX", joint.xMotion, -linear, linear, linearSpring);
                SetAxis(s, "translationY", joint.yMotion, -linear, linear, linearSpring);
                SetAxis(s, "translationZ", joint.zMotion, -linear, linear, linearSpring);
                SetAxis(s, "rotationX", joint.angularXMotion, joint.lowAngularXLimit.limit, joint.highAngularXLimit.limit, default);
                SetAxis(s, "rotationY", joint.angularYMotion, -joint.angularYLimit.limit, joint.angularYLimit.limit, default);
                SetAxis(s, "rotationZ", joint.angularZMotion, -joint.angularZLimit.limit, joint.angularZLimit.limit, default);
            };
        }

        private static bool HasDrive(JointDrive drive) => drive.positionSpring > 0f || drive.positionDamper > 0f;

        private static void SetAxis(JoltComponentSetup s, string axis, ConfigurableJointMotion motion, float min, float max, SoftJointLimitSpring spring)
        {
            SixDOFAxisMode mode = motion switch
            {
                ConfigurableJointMotion.Locked => SixDOFAxisMode.Locked,
                ConfigurableJointMotion.Limited => SixDOFAxisMode.Limited,
                _ => SixDOFAxisMode.Free,
            };

            s.SetEnum(axis + ".mode", mode);
            s.Set(axis + ".min", Mathf.Min(min, max));
            s.Set(axis + ".max", Mathf.Max(min, max));

            if (spring.spring > 0f && s.Has(axis + ".limitsSpring.springMode"))
            {
                s.SetEnum(axis + ".limitsSpring.springMode", SpringMode.StiffnessAndDamping);
                s.Set(axis + ".limitsSpring.frequencyOrStiffness", spring.spring);
                s.Set(axis + ".limitsSpring.damping", spring.damper);
            }
        }

        #endregion

        #region Character controller

        private void ConvertCharacterController(CharacterController cc)
        {
            GameObject go = cc.gameObject;
            if (go.TryGetComponent(out PhysicsCharacterBase _))
            {
                Add(cc, "CharacterController", "-", ConversionStatus.Skipped, "Already has a Jolt character.");
                return;
            }

            List<string> notes = new() { "scripts calling CharacterController.Move must call PhysicsCharacterVirtual.Move" };
            uint? layer = MapLayer(go, moving: true, notes);

            if (go.GetComponent<Rigidbody>())
                notes.Add("the GameObject also has a Rigidbody; remove one of the two Jolt components");

            if (_apply)
            {
                PhysicsCharacterVirtual character = Undo.AddComponent<PhysicsCharacterVirtual>(go);
                using JoltComponentSetup s = JoltComponentSetup.For(character);
                s.Set("capsuleHeight", cc.height);
                s.Set("capsuleRadius", cc.radius);
                s.Set("shapeOffset", cc.center);
                s.Set("maxSlopeAngle", Mathf.Clamp(cc.slopeLimit, 0f, 90f));
                s.Set("stairStepHeight", cc.stepOffset);
                s.Set("characterPadding", cc.skinWidth);
                s.Set("minMoveLength", cc.minMoveDistance);

                if (layer is uint l && s.Has("overrideObjectLayer"))
                {
                    s.Set("overrideObjectLayer", true);
                    s.Set("objectLayer", l);
                    s.Set("innerBodyLayer", l);
                }
            }

            Add(cc, "CharacterController", "Character Virtual", ConversionStatus.Supported, string.Join("; ", notes));
        }

        #endregion

        #region Layers

        private uint? MapLayer(GameObject go, bool moving, List<string> notes)
        {
            if (!_options.MapLayers || go.layer == 0)
                return null;

            string name = LayerMask.LayerToName(go.layer);
            if (string.IsNullOrEmpty(name))
                name = $"Layer {go.layer}";

            if (!_apply)
            {
                bool exists = _config && Array.FindIndex(_config.PhysicsLayers.objectLayers, l => l.Name == name) >= 0;
                if (!exists && _plannedLayers.Add(name))
                    notes?.Add($"adds object layer '{name}' (collisions copied from Unity's layer matrix)");

                return 0; // A placeholder. The layer is only created when applying.
            }

            uint? layer = JoltLayerMapping.GetOrAddLayer(_config, go.layer, moving);
            if (layer == null)
                notes?.Add($"no object layer for Unity layer '{name}' (the configuration is full); default layer used");

            return layer;
        }

        private static void ApplyLayer(JoltComponentSetup s, uint? layer)
        {
            if (layer is not uint l)
                return;

            s.Set("overrideObjectLayer", true);
            s.Set("objectLayer", l);

            if (s.Has("objectLayerMigrated"))
                s.Set("objectLayerMigrated", true);
        }

        #endregion

        #region Other components and clean-up

        private void ReportOtherComponents(List<GameObject> roots)
        {
            foreach (ArticulationBody a in Collect<ArticulationBody>(roots))
                Add(a, "ArticulationBody", "-", ConversionStatus.Unsupported, "Rebuild it with Rigid Bodies and constraints (or GameObject > Jolt > Ragdoll).");

            foreach (ConstantForce f in Collect<ConstantForce>(roots))
                Add(f, "ConstantForce", "-", ConversionStatus.Unsupported, "Call RigidPhysicsBody.AddForce from a script's FixedUpdate.");

            foreach (Cloth c in Collect<Cloth>(roots))
                Add(c, "Cloth", "-", ConversionStatus.Unsupported, "Use a Soft Body (menu Tools > Jolt > Soft Body Primitives > Cloth).");
        }

        private void HandlePhysXComponents(List<Joint> joints, List<Collider> colliders, List<Rigidbody> bodies)
        {
            bool Converted(Component c) => _entries.Any(e => e.Status is ConversionStatus.Supported or ConversionStatus.Partial && e.GameObject == c.gameObject && e.Source == SourceName(c));

            switch (_options.Handling)
            {
                case PhysXComponentHandling.Keep:
                    return;

                case PhysXComponentHandling.Remove:
                    // Joints go first because they require their Rigidbody.
                    foreach (Joint j in joints.Where(j => j && Converted(j)))
                        Remove(j);

                    foreach (Collider c in colliders.Where(c => c && Converted(c)))
                        Remove(c);

                    foreach (Rigidbody rb in bodies.Where(rb => rb && Converted(rb)))
                    {
                        // Unconverted components that need the Rigidbody keep it, but PhysX must not move it.
                        // Jolt would treat those moves as teleports.
                        Component dependent = null;
                        if (rb.TryGetComponent(out Joint keptJoint)) dependent = keptJoint;
                        else if (rb.TryGetComponent(out ConstantForce keptForce)) dependent = keptForce;
                        else if (rb.TryGetComponent(out WheelCollider keptWheel)) dependent = keptWheel;

                        if (dependent)
                        {
                            DisableRigidbody(rb);
                            Add(rb, "Rigidbody", "kept, disabled", ConversionStatus.Partial,
                                $"kept (made kinematic, no gravity) because {dependent.GetType().Name} needs it; remove both once replaced");
                        }
                        else
                        {
                            Remove(rb);
                        }
                    }

                    return;

                case PhysXComponentHandling.Disable:
                    foreach (Collider c in colliders.Where(c => c && Converted(c)))
                    {
                        Undo.RecordObject(c, "Convert PhysX to Jolt");
                        c.enabled = false;
                    }

                    foreach (Rigidbody rb in bodies.Where(rb => rb && Converted(rb)))
                        DisableRigidbody(rb);

                    return;
            }
        }

        private static void DisableRigidbody(Rigidbody rb)
        {
            Undo.RecordObject(rb, "Convert PhysX to Jolt");
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        private void Remove(Component c)
        {
            try
            {
                Undo.DestroyObjectImmediate(c);
            }
            catch (Exception ex)
            {
                Add(c, SourceName(c), "-", ConversionStatus.Partial, $"could not remove the PhysX component ({ex.Message}); remove it by hand");
            }
        }

        private static string SourceName(Component c) => c switch
        {
            Rigidbody => "Rigidbody",
            CharacterController => "CharacterController",
            _ => c.GetType().Name,
        };

        #endregion

        #region Report

        private void Add(Component source, string sourceName, string target, ConversionStatus status, string note)
        {
            _entries.Add(new ConversionEntry
            {
                GameObject = source ? source.gameObject : null,
                ObjectPath = source ? GetPath(source.transform) : "?",
                Source = sourceName,
                Target = target,
                Status = status,
                Note = note ?? "",
            });
        }

        private static string GetPath(Transform t)
        {
            string path = t.name;
            for (Transform p = t.parent; p; p = p.parent)
                path = p.name + "/" + path;

            return path;
        }

        private static ConversionStatus Worst(ConversionStatus a, ConversionStatus b) => (ConversionStatus)Mathf.Max((int)a, (int)b);

        #endregion
    }
}
