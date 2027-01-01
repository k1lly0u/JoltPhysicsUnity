# Features

## Characters

- `PhysicsCharacterVirtual` wraps Jolt's CharacterVirtual: a kinematic capsule that slides along what it hits, walks
  stairs, sticks to the floor and pushes dynamic bodies. Drive it like a CharacterController (`Move`, `SimpleMove`)
  or set `DesiredVelocity` and let it update each fixed step. `Up` sets its up direction for custom gravity (see
  the PlanetGravity example). Hits are reported through `OnJoltControllerColliderHit`.
- `PhysicsCharacter` wraps Jolt's Character: a character that is a rigid body in the world.
- GameObject > Jolt > Character (Virtual) creates one.

## Vehicles

- `WheeledVehiclePhysicsConstraint` with `WheeledVehicleWheel` children (engine, transmission, differentials,
  anti-roll bars, Jolt's tire friction), `MotorcycleVehiclePhysicsConstraint` (two wheels with a lean controller) and
  `TrackedVehiclePhysicsConstraint` with `TrackedVehicleTrack` / `TrackedVehicleWheel`.
- Steering follows Unity's axes: `SetDriverInput(forward, right, brake, handbrake)` and `RightInput` turn right
  (towards +X of the chassis) for +1. `VehicleWheel.SteerAngle` is positive to the right.
- Wheel alignment on `WheeledVehicleWheel`: caster, king-pin, camber and toe in degrees. They are set for a wheel on
  the right (+X) side; wheels on the left (-X) side are mirrored, so camber leans both tops outward and positive toe
  is toe-in on both sides. The wheel's Wheel Up, Wheel Forward and Steering Axis are computed from these angles, so
  the inspector hides them for wheeled vehicles.
- Place each wheel GameObject at the top of its suspension; the wheel hangs Suspension Max Length below it.

## Ragdolls

- `PhysicsRagdoll` on the root and a `PhysicsRagdollPart` with a shape on each bone; each part becomes its own
  body. A part's parent is the nearest ancestor with a part.
- Tools > Jolt > Ragdoll > Create Ragdoll From Humanoid (also under GameObject > Jolt) builds the parts for a humanoid
  Animator: capsule limbs, box pelvis and chest, sphere head, swing-twist joints with human limits.
- Follow Animation drives the bodies toward the animated pose (Kinematic or Motors) and blends the visual pose
  between animation and physics. `GoLimp()` falls over, `BlendToAnimation()` recovers. Use the Animator's Normal
  update mode.

## Soft bodies

- `SoftPhysicsBody` simulates a triangle mesh as particles held by edge, shear, bend, long range attachment, volume
  and skin constraints: cloth, flags, soft volumes, balloons (Pressure).
- Soft bodies collide with rigid bodies only. Jolt 5.7 has no soft body vs soft body collision, so two soft bodies
  pass through each other.
- A cloth pinned on all sides needs edge and shear compliance above 0 (for example 1e-4), or it cannot sag and
  throws back what lands on it.
- The mesh must be Read/Write enabled. Vertices that share a position are welded into one particle.
- Pin vertices by vertex color alpha, boxes or indices; a Pin Anchor makes the pinned vertices follow a Transform.
  With a Skin Source (an animated SkinnedMeshRenderer) each vertex stays within Skin Max Distance of the skinned pose.
- Contacts with rigid bodies are sent as the usual `OnJolt...` messages and the `ContactsUpdated` event.
- Tools > Jolt > Soft Body Primitives creates a plane, box, sphere, cylinder, torus, pinned cloth or pressure balloon.

## Hair

- `PhysicsHair` simulates strands (Jolt Hair, Cosserat rods) from a grid patch, a mesh's vertices or hand-authored
  guide curves. The roots follow Attach To (this Transform by default; a body when it has one).
- It runs on Jolt's CPU compute backend after the rigid bodies each step, with no GPU. The libraries in the package
  are built with CPU compute on every platform.
- Jolt 5.7 hair collides **only with `ConvexHullPhysicsShape`** shapes of bodies whose object layer collides with
  the hair's layer. Every other shape type is ignored, so give heads and shoulders a convex hull.
- Jolt marks Hair as work in progress: no level of detail, no wind. Scalp skinning is not wrapped by this package.
- The strands are drawn as a line mesh; `GetPositions` returns them for your own rendering.

## Double precision

Add `JOLT_DOUBLE_PRECISION` to Player Settings > Scripting Define Symbols. Jolt then uses doubles for world positions
(`RVec3`) and the package loads `joltc_double` (`joltc_doubled` with `JOLT_NATIVE_DEBUG`). Only Windows x64 and Windows
ARM64 have the double precision libraries.

## Platforms

| Platform | Libraries in `Native/` |
|---|---|
| Windows x64 | `win-x64`: `joltc`, debug `joltcd`, double `joltc_double` / `joltc_doubled` |
| Windows ARM64 | `win-arm64`: `joltc`, debug `joltcd`, double `joltc_double` / `joltc_doubled` |
| macOS (Apple silicon and Intel) | `osx`: one universal `libjoltc.dylib` |
| Linux x64, ARM64 | `linux-x64`, `linux-arm64` |
| Android ARM64, x86_64 | `android-arm64`, `android-x64` (32-bit ARM is not supported) |
| iOS | `ios-arm64`, linked statically |

The debug and double precision libraries exist for Windows only. The import settings of each library are set from its
folder name when it is imported. See [Platforms and builds](platforms.md) for what each build gets and what was tested.

## IL2CPP

The package works with Mono and IL2CPP. Native callbacks carry `[MonoPInvokeCallback]`, and a link.xml generated at
build keeps the `OnJolt...` message methods through code stripping. The handler interfaces need no link.xml.
