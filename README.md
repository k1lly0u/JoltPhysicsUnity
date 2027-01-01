# Jolt Physics for Unity

`com.blackout.joltphysics` puts [Jolt Physics](https://github.com/jrouwe/JoltPhysics) 5.7.0 behind MonoBehaviour
components that work like Unity's built-in physics (PhysX): bodies, colliders, joints, a CharacterController-style
character, `Physics.Raycast`-style queries and `OnCollisionEnter`-style messages. It also gives you the Jolt features
PhysX does not have: soft bodies, hair, wheeled and tracked vehicles, ragdolls, double precision.

Requires Unity 6000.3 or later.

## Install

Pick one of these routes. [Installation](Documentation~/installation.md) has every step, plus updating, removing the
package and importing the samples. The first three install Burst, Collections and Mathematics for you.

- **Git URL.** Open Window > Package Manager, click + and choose Install package from git URL, then enter
  `https://github.com/k1lly0u/JoltPhysicsUnity.git#v1.0.0`.
- **Tarball.** Download `com.blackout.joltphysics-1.0.0.tgz` from
  [Releases](https://github.com/k1lly0u/JoltPhysicsUnity/releases), then choose + > Install package from tarball in
  the Package Manager.
- **OpenUPM.** Run `openupm add com.blackout.joltphysics` in the project folder, or add the scoped registry
  `https://package.openupm.com` with the scope `com.blackout` and install it from My Registries.
- **Unity Asset Store.** The listing is not live yet. The Asset Store copy goes to `Assets/Plugins/JoltPhysics`, so
  install Burst, Collections and Mathematics yourself first.

## Quick start

1. Open Project Settings > Jolt Physics. It creates `Assets/Resources/JoltConfiguration.asset` (gravity, object
   layers and the collision matrix, solver settings).
2. Add shapes and bodies:
   - A shape component (`BoxPhysicsShape`, `SpherePhysicsShape`, `MeshPhysicsShape`, ...) with no body is a static
     collider, like a Collider without a Rigidbody.
   - Add `RigidPhysicsBody` to make it move. Shapes on child GameObjects become part of the same body.
   - Or use GameObject > Jolt > Static Floor / Dynamic Box / Kinematic Platform / Trigger Volume / Character (Virtual).
3. Press Play. The physics world starts by itself and steps in `FixedUpdate`.
4. From scripts, use `JoltPhysics` where you used `Physics`: `JoltPhysics.Raycast`, `JoltPhysics.OverlapSphere`,
   `JoltPhysics.gravity`, `JoltPhysics.IsInitialized`, ... Query layer masks are a `JoltLayerMask` over Jolt object
   layers: build one with `JoltLayerMask.GetMask("Default", "Debris")`, or use a `public JoltLayerMask` field (the
   inspector shows a layer dropdown). A Unity `LayerMask` does not compile there; convert it with
   `JoltLayerMask.FromLayerMask(mask)`.

To see what Jolt can do, import the samples. Select Jolt Physics for Unity in the Package Manager, open its Samples
tab and import **Common** first, then any groups. Open `Common/Scenes/ExampleMenu.unity` and press Play. The menu
lists every example scene you imported. Click one to open it, and press Esc to come back. The example scenes work in
URP, HDRP and the built-in render pipeline. See [Examples](Documentation~/examples.md).

To convert an existing PhysX scene: Tools > Jolt > Convert Scene (PhysX to Jolt). It shows a report first and
converts on confirm (undoable).

## Documentation

The full manual, a page for every component and the scripting API are at
[k1lly0u.github.io/JoltPhysicsUnityDocs](https://k1lly0u.github.io/JoltPhysicsUnityDocs/). The guide pages are also
in `Documentation~`.

- [Installation](Documentation~/installation.md): the four install routes, samples, updating and removing.
- [Getting started](Documentation~/getting-started.md): world start-up, settings, bodies, shapes, the converter.
- [Coming from PhysX](Documentation~/physx-to-jolt.md): what maps to what, the differences that bite, name clashes.
- [Features](Documentation~/features.md): soft bodies, hair, vehicles, ragdolls, characters, double precision,
  platforms, IL2CPP.
- [Examples](Documentation~/examples.md): the example scenes and how to open them.

## License

MIT, see [LICENSE.md](LICENSE.md). Jolt Physics is MIT licensed too; its notice is in
[Third Party Notices.md](Third%20Party%20Notices.md).
