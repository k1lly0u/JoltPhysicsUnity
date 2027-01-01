# Coming from PhysX

All types are in the `Jolt.Physics` namespace (characters in `Jolt.Physics.Characters`).

## What maps to what

| Unity (PhysX) | Jolt package |
|---|---|
| `Rigidbody` | `RigidPhysicsBody` (Motion Type Static, Kinematic or Dynamic) |
| `Rigidbody.isKinematic` | `MotionType = MotionType.Kinematic` |
| `Collider` | `PhysicsShape` and its subclasses (`BoxPhysicsShape`, `MeshPhysicsShape`, ...) |
| Collider without a Rigidbody | Shape without a body (implicit static collider) |
| `Collider.attachedRigidbody` | `PhysicsShape.attachedBody` |
| `Collider.isTrigger` | `RigidPhysicsBody` Is Sensor (per body, see below) |
| `Collider.center` | `RotatedTranslatedPhysicsShape` on the same GameObject wrapping the shape |
| `MeshCollider` convex / not convex | `ConvexHullPhysicsShape` / `MeshPhysicsShape` (a moving body that must tumble needs a convex hull, as in Unity) |
| `TerrainCollider` | `HeightFieldPhysicsShape` |
| `PhysicsMaterial` | `PhysicsMaterialAsset` (Jolt > Physics Material), assigned to `PhysicsShape.Material` |
| `PhysicsMaterialCombine` | `JoltMaterialCombine` |
| `FixedJoint`, `HingeJoint`, `SpringJoint`, `CharacterJoint`, `ConfigurableJoint` | `FixedPhysicsConstraint`, `HingePhysicsConstraint`, `DistancePhysicsConstraint`, `SwingTwistPhysicsConstraint`, `SixDOFPhysicsConstraint` |
| `Joint.connectedBody`, `anchor`, `connectedAnchor`, `enableCollision`, `breakForce`, `OnJointBreak` | Same names on the two-body constraints (Body 2 is the connected body), plus the `OnBreak` event |
| (no PhysX joint) | `PointPhysicsConstraint`, `ConePhysicsConstraint`, `SliderPhysicsConstraint`, `PathPhysicsConstraint`, `GearPhysicsConstraint`, `RackAndPinionPhysicsConstraint`, `PulleyPhysicsConstraint` |
| `CharacterController` | `PhysicsCharacterVirtual`: `Move`, `SimpleMove`, `isGrounded`, `collisionFlags`, `slopeLimit`, `stepOffset`, `skinWidth`, `minMoveDistance`, `center`, `height`, `radius` |
| `OnControllerColliderHit` | `OnJoltControllerColliderHit(JoltControllerColliderHit hit)` |
| `Physics.Raycast`, `RaycastAll`, `RaycastNonAlloc`, `Linecast` | `JoltPhysics.Raycast`, ... (same parameters) |
| `Physics.SphereCast`, `BoxCast`, `CapsuleCast` (+ `All`, `NonAlloc`) | `JoltPhysics.SphereCast`, ... |
| `Physics.OverlapSphere`, `OverlapBox`, `OverlapCapsule` (+ `NonAlloc`), `CheckSphere`, `CheckBox`, `CheckCapsule` | `JoltPhysics.OverlapSphere`, ... |
| `RaycastHit` | `JoltRaycastHit` (`point`, `normal`, `distance`, `collider`, `rigidbody` / `body`, `transform`, `gameObject`, `triangleIndex`) |
| `QueryTriggerInteraction` | `JoltQueryTriggerInteraction` |
| `Physics.queriesHitTriggers`, `queriesHitBackfaces` | `JoltPhysics.queriesHitTriggers`, `queriesHitBackfaces` |
| `OnCollisionEnter/Stay/Exit(Collision)` | `OnJoltCollisionEnter/Stay/Exit(JoltCollision)` |
| `OnTriggerEnter/Stay/Exit(Collider)` | `OnJoltTriggerEnter/Stay/Exit(JoltCollision)` or `(PhysicsShape)` |
| `Physics.gravity` | `JoltPhysics.gravity` (the starting value is Gravity in the configuration) |
| `Physics.simulationMode`, `Physics.Simulate` | None: the world always steps in `FixedUpdate` with `Time.fixedDeltaTime` |
| (world start / stop) | `JoltPhysics.IsInitialized`, `Initialize`, `Shutdown`, `Reinitialize`, `OnInitialized`, `OnShutdown` |
| `LayerMask` (query parameter or serialized field) | `JoltLayerMask` (bits are object layers; the field shows a dropdown of object layers) |
| `LayerMask.GetMask("A", "B")` for a query | `JoltLayerMask.GetMask("A", "B")` (object layer names; Unity layer names map by name) |
| `LayerMask.NameToLayer`, `LayerToName` | `JoltLayerMask.NameToLayer`, `LayerToName` (object layers) |
| A `LayerMask` field passed to a query | Make it a `JoltLayerMask` field, or convert with `JoltLayerMask.FromLayerMask(mask)` |
| Layer Collision Matrix | Object layers and their matrix in Project Settings > Jolt Physics |
| `Physics.IgnoreCollision` | `JointCollisionFilter.Ignore(bodyA, bodyB)` for a pair of bodies, or collision groups (`PhysicsBody.SetCollisionGroup`, see the LayersAndFiltering example) |

`PhysicsTrace` is a fluent query API with ignore lists and more shapes, for example
`PhysicsTrace.Ray(start, end).IgnoreGameObject(gameObject).Run()`. It also has a cylinder cast and overlap.

## Differences that bite

**Implicit static colliders.** A shape with no `RigidPhysicsBody` (on itself or a parent), character or ragdoll gets a
static body of its own at Start, on the Default Static Layer. Moving its Transform from script moves it; changing its
scale rebuilds its shape before the next step; disabling it removes it. To give it another object layer or make it
a trigger, add a `RigidPhysicsBody` with Motion Type Static. Only the shape's own Transform is watched: a
`CompoundPhysicsShape` bakes its children's placement when it is built.

**Layers.** `GameObject.layer` is not used at runtime. Each body has an object layer: the configuration's default for
its motion type, or its own with Override Object Layer. The `layerMask` of the queries (and `PhysicsTrace`'s
`WithLayerMask`, a vehicle's Wheel Collision Mask) is a `JoltLayerMask`, which selects object layers (bit N = object
layer N). Build it with `JoltLayerMask.GetMask("Moving", "Debris")`, or declare a `public JoltLayerMask` field: the
inspector shows it as a dropdown of the configuration's object layers, like a `LayerMask` field. An `int` still works
(`1 << layer`, `~0`). A Unity layer maps to the object layer with the same name (Add Object Layers From Unity Physics
Layers and the converter create those), and Unity's Default layer maps to the Default Static and Default Moving layers;
a Unity layer with no object layer of its name selects nothing. **A Unity `LayerMask` does not compile as a
`JoltLayerMask`: its bits are Unity layer numbers, not object layers.** Convert it:
`JoltPhysics.Raycast(ray, out hit, 100f, JoltLayerMask.FromLayerMask(mask))`. Everything (~0) stays every layer. Build
masks once (in `Awake`), not per query. There is no Ignore Raycast layer: an omitted mask (and `default(JoltLayerMask)`)
is every layer, so use `JoltLayerMask.Nothing` for none. Layer and matrix changes apply the next time the world starts.

**Events.** The messages are named `OnJolt...` so they do not clash with PhysX. They go to scripts on the body's
GameObject and on the collider's GameObject, after the step, on the main thread, and also to disabled scripts.
Stay comes once per touching body pair per step. A body going to sleep does not cause Exit. The `JoltCollision`
passed in is reused after the call (`JoltContactEvents.ReuseCollisionObjects`); call `Clone()` to keep it. Triggers
are per body: Is Sensor is a body setting, not a collider setting. With high code stripping, prefer the handler
interfaces (`IJoltCollisionEnterHandler`, ...); the package also adds a link.xml for the message methods at build.

**Materials and combine modes.** Jolt has one friction value (no static/dynamic split) and calls bounciness
restitution. Combine modes work like Unity's, and when the two surfaces use different modes the higher one wins
(Average < Minimum < Multiply < Maximum). A shape without a material uses its body's Friction (default 0.2, Unity's
default material is 0.6) and Restitution (0). A body takes friction and restitution from its root shape's material.
Height field shapes have no material slot.

**Mass.** Mass comes from volume at 1000 kg/m3 unless you set it (see [Getting started](getting-started.md)). A 1 m
cube weighs 1000 kg, not Unity's default of 1 kg, so forces written for PhysX need scaling or an explicit mass.

**Sleeping.** A body sleeps after 0.5 s with every point moving slower than 0.03 m/s (configuration: Time Before
Sleep, Point Velocity Sleep Threshold). Allow Sleeping is per body. `Sleep()`, `WakeUp()` and `IsSleeping()` work
like Rigidbody's. Moving or rescaling a static collider wakes the bodies around it.

**Scale changes.** Like Unity, a changed Transform scale applies by itself: bodies and implicit static colliders
rebuild their shape before the next physics step. For a body you scale every step, turn Rebuild On Scale Change off
and call `RebuildShape()` when you want. Spheres and capsules need a uniform scale; Jolt makes the scale valid and
logs one warning (Unity uses the largest axis, Jolt the average).

**IgnoreShape.** `PhysicsTraceBuilder.IgnoreShape(shape)` skips that shape and everything under it through Jolt's
shape filter. On a compound only that child is skipped and the other children can still be hit. Passing the body's
outermost shape skips the whole body. To skip whole bodies, `IgnoreBody` / `IgnoreGameObject` are cheaper (filtered
natively, no callback). `WithShapeFilter(predicate)` sees the outermost shape first, then each compound child.

**Overlap results.** `JoltPhysics.OverlapSphere/Box/Capsule` with `PhysicsShape[]` return one entry per collider, like
Unity: a compound body's child colliders are listed separately. The `PhysicsBody[]` overloads of the NonAlloc methods
list each body once (bodies without a `PhysicsBody` component, such as implicit static colliders, are not listed).
The `JoltRaycastHit[]` overloads give one hit per collider with point, normal and penetration depth.

**Meshes.** A dynamic body can use a `MeshPhysicsShape`, but a mesh has no volume, so set the mass yourself
(Mass And Inertia Provided). Jolt does not collide two mesh shapes with each other. Meshes must be Read/Write enabled.

**Interpolation.** None and Interpolate; there is no Extrapolate.

**CharacterController.** `PhysicsCharacterVirtual.Move` adds no gravity, like Unity. The first `Move` call turns off
the character's own fixed-step update, so drive it from one place.

## Name clashes

Three names exist in both `UnityEngine` and this package. A file with `using UnityEngine;` and `using Jolt.Physics;`
fails to compile (CS0104) when it writes them unqualified:

| Name | Unity | Jolt package | How to write it |
|---|---|---|---|
| `PhysicsMaterial` | PhysX material | Jolt's native material (generated binding) | Gameplay code uses `PhysicsMaterialAsset`. For the native one write `Jolt.Physics.PhysicsMaterial` or add `using JoltMaterial = Jolt.Physics.PhysicsMaterial;` |
| `PhysicsScene` | PhysX scene | Jolt's saved set of bodies and constraints (generated binding) | `UnityEngine.PhysicsScene` or `Jolt.Physics.PhysicsScene`, or an alias as above |

`PhysicsMaterialCombine` is not a clash: the Jolt one is called `JoltMaterialCombine`.

**`Jolt` the class.** The world class is `Jolt.Physics.Jolt`. In a script outside the `Jolt` namespaces, `Jolt` means
the namespace, so `Jolt.IsInitialized` does not compile even with `using Jolt.Physics;`. Use `JoltPhysics` instead:
`JoltPhysics.IsInitialized`, `Initialize`, `Shutdown`, `Reinitialize`, `OnInitialized`, `OnShutdown`, `gravity`,
`Configuration`, `World` and `PhysicsSystem` forward to the `Jolt` class. (`Jolt.Physics.Jolt.IsInitialized` also
works.) Code inside `namespace Jolt.Physics...` can write `Jolt.IsInitialized`.

Inside `namespace Jolt.Physics...`, `Physics` means the `Jolt.Physics` namespace; write `UnityEngine.Physics` there.
