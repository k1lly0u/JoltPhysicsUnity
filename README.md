# Jolt Physics for Unity

[![Unity 6000.3+](https://img.shields.io/badge/Unity-6000.3%2B-black?logo=unity)](https://unity.com/releases/editor/archive)
[![Jolt Physics 5.7.0](https://img.shields.io/badge/Jolt%20Physics-5.7.0-orange)](https://github.com/jrouwe/JoltPhysics)
[![Release](https://img.shields.io/github/v/release/k1lly0u/JoltPhysicsUnity)](https://github.com/k1lly0u/JoltPhysicsUnity/releases)
[![openupm](https://img.shields.io/npm/v/com.blackout.joltphysics?label=openupm&registry_uri=https://package.openupm.com)](https://openupm.com/packages/com.blackout.joltphysics/)
[![License: MIT](https://img.shields.io/badge/License-MIT-blue.svg)](LICENSE.md)
[![Docs](https://img.shields.io/badge/docs-online-brightgreen)](https://k1lly0u.github.io/JoltPhysicsUnityDocs/)

![Dozens of vehicles driving over a height field terrain](https://k1lly0u.github.io/JoltPhysicsUnityDocs/images/readme/hero.png)

[Jolt Physics](https://github.com/jrouwe/JoltPhysics) is the fast, multi-threaded physics engine behind Horizon
Forbidden West and Death Stranding 2. This package brings it to Unity as plain MonoBehaviour components that work the
way Unity's built-in physics does. If you know `Rigidbody`, `BoxCollider`, `Physics.Raycast` and `OnCollisionEnter`,
you already know most of it.

On top of the usual bodies, colliders and joints you also get the things PhysX in Unity does not give you. Soft
bodies, strand hair, wheeled, tracked and motorcycle vehicles, ragdolls, a proper character controller and double
precision for very large worlds.

**[Documentation](https://k1lly0u.github.io/JoltPhysicsUnityDocs/)** |
**[Install](#install)** |
**[Quick start](#quick-start)** |
**[Coming from PhysX](https://k1lly0u.github.io/JoltPhysicsUnityDocs/manual/physx-to-jolt.html)** |
**[Changelog](CHANGELOG.md)**

| | | |
|---|---|---|
| ![A pile of ragdolls](https://k1lly0u.github.io/JoltPhysicsUnityDocs/images/readme/ragdoll-pile.png) | ![Cloth draped over shapes](https://k1lly0u.github.io/JoltPhysicsUnityDocs/images/readme/cloth.png) | ![Soft bodies and boxes in a bin](https://k1lly0u.github.io/JoltPhysicsUnityDocs/images/readme/soft-bodies.png) |
| Ragdolls | Cloth | Soft bodies |
| ![A box wall and pyramid mid collapse](https://k1lly0u.github.io/JoltPhysicsUnityDocs/images/readme/stacking.png) | ![Shapes pouring through a funnel](https://k1lly0u.github.io/JoltPhysicsUnityDocs/images/readme/funnels.png) | ![Pressure balloons with different pressures](https://k1lly0u.github.io/JoltPhysicsUnityDocs/images/readme/pressure-balloons.png) |
| Stacking | Funnels | Pressure balloons |

## Why use it

- **Familiar.** Components, fields and method names follow Unity's physics API, so moving a project over is mostly
  swapping component types. A converter does most of that for you.
- **Fast.** Jolt runs its simulation on all your cores. Collision callbacks cost about 60 to 70 ns each in an IL2CPP
  build and make no garbage per step.
- **Stable.** Tall stacks stay up, joints stay together and fast objects do not tunnel when you turn on continuous
  collision.
- **More features.** Everything Jolt 5.7 has is exposed, not just the basics.
- **Smooth.** Bodies, characters and ragdolls interpolate between physics steps, so motion looks smooth on any refresh
  rate.
- **Works everywhere.** Windows, macOS, Linux, Android and iOS, with Mono or IL2CPP, in URP, HDRP and the built-in
  render pipeline.

## Features

| | |
|---|---|
| **Rigid bodies** | Static, kinematic and dynamic bodies with forces, impulses, velocities, mass and center of mass, locked axes, sleeping, continuous collision and interpolation. |
| **Shapes** | Box, sphere, capsule, cylinder, tapered capsule and cylinder, convex hull, triangle mesh, height field, plane, static and mutable compounds, and scale, offset and center of mass decorators. Child shapes merge into one body on their own. |
| **Constraints** | Fixed, point, distance, hinge, cone, slider, swing twist, six DOF, path, gear, rack and pinion and pulley. Motors, limits, springs and breaking. |
| **Characters** | A virtual character that works like `CharacterController` (`Move`, `isGrounded`, steps, slopes, moving platforms) and a rigid body character that pushes things around. |
| **Vehicles** | Wheeled cars with engine, gearbox and differentials, tracked vehicles and motorcycles that lean. |
| **Ragdolls** | Build a ragdoll on a character's bones like Unity's Ragdoll Wizard, and let it follow an animation or go fully limp. |
| **Soft bodies** | Cloth, skinned cloth that follows a character, pressure balloons and volume soft bodies. |
| **Hair** | Jolt's strand hair, simulated on the CPU. |
| **Queries** | Raycasts, shape casts and overlaps with the same shape as `Physics.Raycast`, `SphereCast` and `OverlapSphere`, with `All` and `NonAlloc` versions. |
| **Events** | `OnJoltCollisionEnter`, `OnJoltTriggerEnter` and the rest as messages, interfaces or C# events. |
| **Filtering** | Object layers with a collision matrix in Project Settings, collision groups and per-pair ignores. |
| **Materials** | Friction and bounce with combine modes, like Unity's `PhysicsMaterial`. |
| **Double precision** | An optional build that keeps physics stable far from the origin, tested at 100 km. |
| **Editor tools** | Scene view gizmos for every shape and constraint, a live debug view, a PhysX scene converter and help links to the docs from every component. |

## Install

Requires **Unity 6000.3** or later. Burst, Collections and Mathematics are installed with the package.

**Git URL (recommended).** Open Window > Package Manager, click **+**, choose **Install package from git URL** and enter

```
https://github.com/k1lly0u/JoltPhysicsUnity.git#v1.0.3
```

**Tarball.** Download `com.blackout.joltphysics-1.0.3.tgz` from
[Releases](https://github.com/k1lly0u/JoltPhysicsUnity/releases) and choose **+ > Install package from tarball**.

**OpenUPM.** With the [openupm command line tool](https://openupm.com/docs/getting-started-cli.html), run this in your project folder:

```
openupm add com.blackout.joltphysics
```

The **Unity Asset Store** listing is coming soon.

The [installation guide](https://k1lly0u.github.io/JoltPhysicsUnityDocs/manual/installation.html) covers each route,
updating, removing the package and importing the samples.

## Quick start

1. Open **Project Settings > Jolt Physics**. This makes `Assets/Resources/JoltConfiguration.asset`, which holds
   gravity, object layers and the collision matrix.
2. Add a shape component to a GameObject, for example `BoxPhysicsShape`. A shape with no body is a static collider,
   just like a Collider without a Rigidbody.
3. Add `RigidPhysicsBody` to make it move.
4. Press Play. The physics world starts by itself and steps in `FixedUpdate`.

You can also use **GameObject > Jolt** to make a floor, a dynamic box, a kinematic platform, a trigger or a character
in one click.

From scripts, use `JoltPhysics` where you used `Physics`.

```csharp
using Jolt.Physics;
using UnityEngine;

public class Launcher : MonoBehaviour
{
    public JoltLayerMask hitLayers;

    RigidPhysicsBody body;

    void Awake()
    {
        body = GetComponent<RigidPhysicsBody>();
    }

    void FixedUpdate()
    {
        if (JoltPhysics.Raycast(transform.position, Vector3.down, out JoltRaycastHit hit, 1.1f, hitLayers))
            body.AddForce(Vector3.up * 20f, ForceMode.Impulse);
    }

    void OnJoltCollisionEnter(JoltCollision collision)
    {
        Debug.Log($"Hit {collision.gameObject.name} at {collision.relativeVelocity.magnitude:F1} m/s");
    }
}
```

## Coming from PhysX

Most types have a direct match. The full table is in
[Coming from PhysX](https://k1lly0u.github.io/JoltPhysicsUnityDocs/manual/physx-to-jolt.html).

| Unity (PhysX) | Jolt Physics for Unity |
|---|---|
| `Rigidbody` | `RigidPhysicsBody` |
| `BoxCollider`, `SphereCollider`, `MeshCollider`, ... | `BoxPhysicsShape`, `SpherePhysicsShape`, `MeshPhysicsShape`, ... |
| `TerrainCollider` | `HeightFieldPhysicsShape` |
| `HingeJoint`, `ConfigurableJoint`, ... | `HingePhysicsConstraint`, `SixDOFPhysicsConstraint`, ... |
| `CharacterController` | `PhysicsCharacterVirtual` |
| `Physics.Raycast`, `OverlapSphere`, ... | `JoltPhysics.Raycast`, `OverlapSphere`, ... |
| `OnCollisionEnter(Collision)` | `OnJoltCollisionEnter(JoltCollision)` |
| `LayerMask` in queries | `JoltLayerMask` |
| `PhysicsMaterial` | `PhysicsMaterialAsset` |

Have a scene built with PhysX already? **Tools > Jolt > Convert Scene (PhysX to Jolt)** shows you what it will change
first, and you can undo it.

## Samples

The package comes with about 70 example scenes, one for each feature. In the Package Manager, select
**Jolt Physics for Unity**, open the **Samples** tab and import **Common** first, then any groups you like.

Open `Common/Scenes/ExampleMenu.unity` and press Play. The menu lists every scene you imported. Click one to open it
and press Esc to come back.

| Group | What is in it |
|---|---|
| Basics | Hello world, stacking, funnels, many bodies, friction, restitution, mass, locked axes, motion quality, saving and restoring state |
| Shapes | Every shape type, compounds, decorators, scaled shapes, mesh and height field terrain |
| Constraints | Hinges, sliders, springs, swing twist, six DOF, paths, gears and pulleys, breakable joints |
| Characters | Virtual and rigid character courses, a `CharacterController` style setup, planet gravity |
| Vehicles | A car, a tank and a motorcycle you can drive, plus wheel alignment and a stress test |
| Ragdolls | Ragdoll drops and piles, and a ragdoll that follows an animation |
| Soft Bodies | Cloth, skinned cloth, pressure balloons and soft bodies against shapes |
| Hair | Hair from a mesh, from guide curves and on a moving sphere |
| Queries, Events and Materials | Raycasts, shape casts, overlaps, collision events, triggers, layers, materials and water buoyancy |

## Platforms

| Platform | Architectures |
|---|---|
| Windows | x64, ARM64 |
| macOS | Apple silicon and Intel (universal) |
| Linux | x64, ARM64 |
| Android | ARM64, x86_64 |
| iOS | ARM64 |

Both Mono and IL2CPP are supported. WebGL and consoles are not supported yet.

## Documentation

Everything is at **[k1lly0u.github.io/JoltPhysicsUnityDocs](https://k1lly0u.github.io/JoltPhysicsUnityDocs/)**.

- [Installation](https://k1lly0u.github.io/JoltPhysicsUnityDocs/manual/installation.html)
- [Your first scene](https://k1lly0u.github.io/JoltPhysicsUnityDocs/manual/first-scene.html)
- [Getting started](https://k1lly0u.github.io/JoltPhysicsUnityDocs/manual/getting-started.html)
- [Coming from PhysX](https://k1lly0u.github.io/JoltPhysicsUnityDocs/manual/physx-to-jolt.html)
- [Features](https://k1lly0u.github.io/JoltPhysicsUnityDocs/manual/features.html)
- [Component reference](https://k1lly0u.github.io/JoltPhysicsUnityDocs/components/)
- [Scripting API](https://k1lly0u.github.io/JoltPhysicsUnityDocs/api/)

The guide pages also ship with the package in `Documentation~`.

## Support

Found a bug or have an idea? Open an [issue](https://github.com/k1lly0u/JoltPhysicsUnity/issues). Please include
your Unity version, the platform and, if you can, a small scene that shows the problem.

## License

MIT, see [LICENSE.md](LICENSE.md).

Jolt Physics is made by Jorrit Rouwe and is also MIT licensed. Its notice is in
[Third Party Notices.md](Third%20Party%20Notices.md).
