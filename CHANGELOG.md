# Changelog

All notable changes to this package are listed in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this package follows
[Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [1.0.3] - 2027-01-02

### Fixed

- Making and disposing native objects on several threads at once could crash. A disposed wrapper stayed in the handle
  cache until after its native object was freed, so another thread that got the same address received that wrapper.

## [1.0.2] - 2027-01-01

### Changed

- The Jolt menu moved to Tools > Jolt (Examples, Ragdoll and Soft Body Primitives), next to the PhysX converter.
  The Asset Store only allows menus under Unity's own top menus.

### Fixed

- The .unitypackage lists Burst, Collections and Mathematics, so Unity installs them when it is imported into a
  fresh project.
- Some generated math scripts mixed two kinds of line breaks. They now use one.

## [1.0.1] - 2027-01-01

### Fixed

- The Windows arm64 libraries are built with Jolt's floating point exceptions off, so a NaN can no longer crash the
  Editor or the player.
- The macOS, iOS and Windows arm64 libraries attach IL2CPP worker threads once, so contact and filter callbacks make
  no garbage on worker threads.
- The example menu registry stores scenes by GUID, so it reads the same wherever the package is installed. The Editor
  only updates a registry under Assets and never writes into an installed package.

## [1.0.0] - 2026-12-24

First release, built on Jolt Physics 5.7.0.

### Added

- Rigid bodies with `RigidPhysicsBody`, in Static, Kinematic and Dynamic modes, with a Rigidbody style API for forces,
  velocities, mass, center of mass, allowed degrees of freedom, motion quality, sleeping and interpolation.
- Shape components for every Jolt shape. Box, sphere, capsule, cylinder, tapered capsule and cylinder, triangle,
  convex hull, mesh, height field, plane and empty shapes, the static and mutable compounds, and the rotated,
  scaled and offset center of mass decorators. The Transform scale is applied to the shape.
- A shape without a body becomes a static collider, like a Collider without a Rigidbody. Shapes on child GameObjects
  are gathered into a compound automatically.
- `JoltPhysics`, the counterpart of Unity's `Physics` class, with raycasts, shape casts, overlaps and gravity.
  `PhysicsTraceBuilder` gives full control over query filters. `JoltLayerMask` selects Jolt object layers.
- Collision and trigger messages on the main thread (`OnJoltCollisionEnter`, `OnJoltTriggerEnter` and the others),
  plus events for contact modification.
- Physics materials with friction, bounciness and combine modes, assigned per shape.
- Joints for every Jolt constraint. Point, distance, fixed, cone, hinge, slider, swing twist, six DOF, path, gear,
  rack and pinion and pulley, with motors, springs, limits and break force. Joint angles and motors follow Unity's
  directions.
- Characters. `PhysicsCharacterVirtual` with a CharacterController style `Move` and `SimpleMove`, stairs, slopes,
  moving platforms and custom up directions. `PhysicsCharacter` for a character that is a rigid body. Both
  interpolate between physics steps by default, and a teleport from a script snaps instead of being blended.
- `IPhysicsTick` and `PhysicsTickBehaviour` for code that runs before, during and after every physics step, like
  FixedUpdate tied to the Jolt step. Other classes register with `PhysicsWorld.RegisterTick`.
- Vehicles. Wheeled cars with engine, transmission, differentials, anti-roll bars and wheel alignment, motorcycles
  with a lean controller, and tracked vehicles.
- Ragdolls built from a humanoid Animator, with swing twist joints, human limits and an animation drive that blends
  between the animated pose and physics. Each ragdoll gets its own collision group by default, so ragdolls collide
  with each other. Ragdoll parts interpolate between physics steps by default (`PhysicsRagdoll.interpolation`),
  animation driven parts show the current Animator pose, mode changes ease in without a jump, and `Teleport`,
  `SetPose` and `TeleportToAnimation` snap.
- Soft bodies for cloth, soft volumes and pressure balloons, with pinning, skinning to an animated mesh and contacts
  with rigid bodies.
- Hair with Jolt's Cosserat rod strands on the CPU compute backend, grown from a grid, a mesh or guide curves.
- Project Settings > Jolt Physics for gravity, object layers, the collision matrix, solver settings and limits. The
  physics world starts by itself, or from a `Jolt` component, or from code.
- Saving and restoring the physics state.
- A debug renderer that draws Jolt's view of the world in the Scene and Game views. It reads Jolt's line and
  triangle buffers in batches, and the overlay follows interpolated bodies, joints and wheels every frame.
- A PhysX converter under Tools > Jolt for scenes, selected GameObjects and prefabs. It turns colliders,
  rigidbodies, joints and physics materials into their Jolt versions and shows a report before it changes anything.
- GameObject > Jolt menu presets for floors, boxes, platforms, triggers, characters, soft bodies and ragdolls.
- Help buttons on every Jolt inspector that open its page on the documentation site.
- Double precision world positions with the `JOLT_DOUBLE_PRECISION` define, on Windows x64 and arm64.
- Native libraries for Windows x64 and arm64, macOS, Linux x64 and arm64, Android arm64 and x86_64, and iOS arm64.
  Mono and IL2CPP are supported.
- Samples with an example menu scene and 70 showcase scenes in nine groups, from rigid body basics and shapes to
  vehicles, soft bodies and hair. Esc in any scene goes back to the menu. The scenes work in URP, HDRP and the
  built-in render pipeline, and switch to the active pipeline's default materials when they load.

### Changed

- Contact callbacks reach scripts through a faster dispatch that allocates no garbage per step.
- With IL2CPP, Jolt's worker threads attach to the runtime once for their lifetime, so contact and filter callbacks
  make no garbage. Physics steps ran about 2.4 times faster in an IL2CPP benchmark. This is in the Windows x64,
  Linux and Android libraries.
- The native libraries are built with Jolt's floating point exceptions off, so a NaN in a scene no longer crashes the
  Editor or the player.
- The temporary allocator falls back to heap memory when a step needs more than its configured size, instead of
  aborting.
- Queries and vehicle wheel filters take a `JoltLayerMask`. A Unity `LayerMask` no longer converts to it silently.

### Fixed

- Double precision builds compile, double matrices keep a valid translation row, and bodies far from the origin
  simulate correctly.
- Vehicle wheels stay on the interpolated chassis instead of jittering, and camera follow targets use interpolation.
- Turning `JoltContactEvents` back on, or adding a body back to the world, sends Enter again for pairs that are still
  touching, followed by Stay.
- The Stacking sample's tower settles the same in single and double precision.

### Known issues

- The Windows arm64 libraries still have Jolt's floating point exceptions on, so a NaN there can crash the Editor or
  the player. The next native build turns them off.
- The macOS, iOS and Windows arm64 libraries do not yet attach IL2CPP worker threads once, so contact and filter
  callbacks there still make a little garbage on worker threads. The next native build adds it.

[Unreleased]: https://github.com/k1lly0u/JoltPhysicsUnity/compare/v1.0.3...HEAD
[1.0.3]: https://github.com/k1lly0u/JoltPhysicsUnity/compare/v1.0.2...v1.0.3
[1.0.2]: https://github.com/k1lly0u/JoltPhysicsUnity/compare/v1.0.1...v1.0.2
[1.0.1]: https://github.com/k1lly0u/JoltPhysicsUnity/compare/v1.0.0...v1.0.1
[1.0.0]: https://github.com/k1lly0u/JoltPhysicsUnity/releases/tag/v1.0.0
