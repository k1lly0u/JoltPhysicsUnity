# Getting started

This page is a short tour of how the package works. To build a scene step by step instead, follow
[Your first scene](first-scene.md). To install the package, see [Installation](installation.md).

## The physics world

There is one Jolt world at a time. It starts in one of three ways:

- **Automatically.** When the first scene has no `Jolt` component, the world starts before any `Awake` from the
  project configuration. Turn this off with Auto Create World in Project Settings > Jolt Physics.
- **From a `Jolt` component** (GameObject > Jolt > Jolt World). It can point at a different configuration asset.
  It runs before every other script (execution order -32000).
- **From code:** `JoltPhysics.Initialize(config)`, `JoltPhysics.Shutdown()`, `JoltPhysics.Reinitialize(config)`.

The world steps once per `FixedUpdate` with `Time.fixedDeltaTime` (there is no manual `Simulate`; change the step
with Project Settings > Time). It shuts down when play mode ends. From your scripts use the `JoltPhysics` class, the
counterpart of Unity's `Physics`:

| `JoltPhysics.` | What |
|---|---|
| `IsInitialized` | Whether the world is running |
| `Initialize`, `Shutdown`, `Reinitialize` | Start, stop or restart the world |
| `OnInitialized`, `OnShutdown` | Raised after a world starts, and before it is destroyed |
| `gravity` | Like `Physics.gravity`. Setting it changes the running world; a new world starts from the configuration's Gravity |
| `Configuration`, `World`, `PhysicsSystem` | The configuration asset, the running world (`PhysicsWorld`), and the native Jolt system |

The same members exist on the `Jolt` component class, but in scripts outside the `Jolt` namespaces `Jolt.` means the
namespace (see [name clashes](physx-to-jolt.md#name-clashes)), so use `JoltPhysics.` there.

## Project Settings > Jolt Physics

Opening the page creates `Assets/Resources/JoltConfiguration.asset` if there is none.

| Section | What is there |
|---|---|
| World | Auto Create World, Gravity, Default Static Layer, Default Moving Layer |
| Layers and Collision Matrix | Object layers, which pairs collide, which broad phase layer each uses. "Add Object Layers From Unity Physics Layers" adds one object layer per named Unity layer and copies Unity's collision matrix. Changes apply the next time the world starts. |
| Simulation and Limits | Max bodies, body pairs, contact constraints, solver iterations, sleep settings, collision steps, temp allocator size |
| Native Library | Use Debug Jolt Library (sets `JOLT_NATIVE_DEBUG`, loads `joltcd`, Jolt asserts are logged, much slower). Double Precision shows whether `JOLT_DOUBLE_PRECISION` is set. |

The default object layers are NonMoving (0), Moving (1), Sensor and Debris. Queries select object layers, not Unity
layers: their `layerMask` is a `JoltLayerMask`. Build it with `JoltLayerMask.GetMask("Debris", ...)`, or serialize a
`JoltLayerMask` field, which the inspector shows as a dropdown of these object layers (see
[Layers](physx-to-jolt.md#differences-that-bite)).

## Shapes and bodies

- **Shapes** are components: `BoxPhysicsShape`, `SpherePhysicsShape`, `CapsulePhysicsShape`, `CylinderPhysicsShape`,
  `TaperedCapsulePhysicsShape`, `TaperedCylinderPhysicsShape`, `TrianglePhysicsShape`, `ConvexHullPhysicsShape`,
  `MeshPhysicsShape`, `HeightFieldPhysicsShape`, `PlanePhysicsShape`, `EmptyPhysicsShape`, the compounds
  `StaticCompoundPhysicsShape` and `MutableCompoundPhysicsShape`, and the decorators `RotatedTranslatedPhysicsShape`,
  `ScaledPhysicsShape` and `OffsetCenterOfMassPhysicsShape`. `PhysicsShape`, `ConvexPhysicsShape` and
  `CompoundPhysicsShape` are abstract base classes that you do not add yourself. The Transform scale is applied to the
  shape.
- **A shape with no body is a static collider** (an implicit static body on the Default Static Layer). Moving its
  Transform moves it; changing its scale rebuilds it before the next step; disabling it removes it.
- **`RigidPhysicsBody`** makes a body: Static, Kinematic or Dynamic. It uses the shapes on its GameObject and on
  child GameObjects (stopping at children with their own body), building a compound when there is more than one.
  A changed Transform scale rebuilds the shape before the next step (Rebuild On Scale Change, on by default).
- **Mass.** By default the mass comes from the shapes' volume at Jolt's density of 1000 kg/m3 (a 1 m box weighs
  1000 kg). To set the mass yourself, set Override Mass Properties to Calculate Inertia and fill in Explicit Mass, or
  set `mass` from a script.
- **Materials.** Create a physics material with Assets > Create > Jolt > Physics Material (friction, bounciness,
  combine modes) and assign it to a shape's Material slot. Without one, the body's Friction and Restitution are used.

The Rigidbody-style API is on `RigidPhysicsBody`: `AddForce(force, ForceMode)`, `AddTorque`, `AddForceAtPosition`,
`AddExplosionForce`, `MovePosition`, `MoveRotation`, `linearVelocity`, `angularVelocity`, `mass`, `useGravity`,
`constraints`, `interpolation`, `Sleep`, `WakeUp`, `IsSleeping`.

## Collision and trigger messages

Scripts on the body's GameObject or on the shape's GameObject receive, on the main thread after each step:

```csharp
void OnJoltCollisionEnter(JoltCollision collision) { }
void OnJoltCollisionStay(JoltCollision collision) { }
void OnJoltCollisionExit(JoltCollision collision) { }
void OnJoltTriggerEnter(JoltCollision other) { }   // or (PhysicsShape other), or ()
void OnJoltTriggerStay(JoltCollision other) { }
void OnJoltTriggerExit(JoltCollision other) { }
```

Or implement `IJoltCollisionEnterHandler` and the other handler interfaces, or subscribe with
`JoltContactEvents.For(gameObject).CollisionEnter += ...`. A trigger is a body with Is Sensor on.

## Running code every physics step

`FixedUpdate` runs before the Jolt step. To run code at fixed points of the step, inherit from `PhysicsTickBehaviour`
and override what you need. It is called while the component is enabled, in `[DefaultExecutionOrder]` order.

```csharp
public class Thruster : PhysicsTickBehaviour
{
    [SerializeField] RigidPhysicsBody body;

    // Before the step. Forces set here are used by this step.
    protected override void OnPrePhysicsTick(float deltaTime) => body.AddForce(transform.forward * 500f);

    // Right after Jolt steps, before the Transforms are written.
    protected override void OnPhysicsTick(float deltaTime) { }

    // At the end of the step, after the Transforms and the collision messages.
    protected override void OnPostPhysicsTick(float deltaTime) { }
}
```

Other classes implement `IPhysicsTick` and call `PhysicsWorld.RegisterTick(this)` in `OnEnable` and
`PhysicsWorld.UnregisterTick(this)` in `OnDisable`. Registrations survive `JoltPhysics.Reinitialize`.

## Converting a PhysX scene

Tools > Jolt has Convert Scene, Convert Selected GameObjects and Convert Selected Prefabs (PhysX to Jolt). The window
lists every component and what it becomes (supported, partial with notes, unsupported) before anything changes.
Options: what to do with the PhysX components (remove, disable, keep), map Unity layers to object layers, create
Jolt materials. The conversion is one undo step.

| PhysX | Jolt |
|---|---|
| Rigidbody | RigidPhysicsBody: kinematic flag, mass (as an explicit mass), damping, max velocities, gravity, frozen axes (Allowed DOFs), interpolation, continuous detection (LinearCast) |
| BoxCollider, SphereCollider, CapsuleCollider | Box, Sphere, Capsule shapes. A center or capsule direction adds a Rotated Translated shape. |
| MeshCollider | Convex: Convex Hull shape. Not convex: Mesh shape, except on a non-kinematic Rigidbody (which Unity does not support either), where it becomes a Convex Hull shape with a warning. The mesh must be Read/Write enabled. |
| TerrainCollider | Height Field shape |
| Trigger colliders | A sensor body (Jolt sensors are per body, so a trigger next to solid colliders moves to a child GameObject) |
| PhysicsMaterial | A Jolt Physics Material asset next to the original, assigned to the shape |
| FixedJoint, HingeJoint, SpringJoint, CharacterJoint, ConfigurableJoint | Fixed, Hinge, Distance (spring), Swing Twist, Six DOF constraints |
| CharacterController | PhysicsCharacterVirtual (scripts must call its `Move`) |
| Unity layers | Object layers with the same name, collisions copied from Unity's matrix |

Not converted (listed in the report): WheelCollider (rebuild with the vehicle components), ArticulationBody,
ConstantForce, Cloth (use a soft body), custom center of mass or inertia tensor. Scripts are not changed: see
[Coming from PhysX](physx-to-jolt.md) for the API names.
