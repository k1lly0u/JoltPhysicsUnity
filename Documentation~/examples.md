# Examples

The package comes with 70 example scenes, each showing one part of Jolt with a short description and its controls on
screen. Play with them and read the scripts next to the scenes to see how they are set up.

## Opening them

1. Open Window > Package Manager, select Jolt Physics for Unity and open its Samples tab.
2. Import **Common** first. It has the camera, the on-screen info and the example menu, and every other sample needs
   it.
3. Import the groups you want, such as Basics or Vehicles.
4. Open `Common/Scenes/ExampleMenu.unity` in the imported samples, under `Assets/Samples/Jolt Physics for Unity/`, and
   press Play.

The Asset Store copy of the package has the samples already, in `Assets/Plugins/JoltPhysics/Samples`. See
[Installation](installation.md#import-the-samples) for details. The scenes work in URP, HDRP and the built-in render
pipeline. They switch to the default material of the pipeline in use when they open.

### The menu scene

The menu lists every example scene you imported, by group, with its title and first sentence. The panel at the bottom
shows the full description of the highlighted one. Click a scene, or move with the arrow keys, Page Up, Page Down, Home
and End, and press Enter. In an example, Esc or the **< Menu** button at the top of the info panel goes back to the
menu. When the panel is hidden with H, the Menu button stays as a small button. Each switch replaces the scene, and the
next scene starts a fresh physics world.

The menu updates its list by itself when you import, move or delete sample scenes. Tools > Jolt > Examples > Refresh Example
Menu does it by hand. Each example scene can also be opened and played on its own.

For a player build, run Tools > Jolt > Examples > Add Example Scenes To Build Settings. It puts the menu first and the example
scenes after it, and keeps the scenes already listed.

### Controls

Right drag orbits, middle drag pans, the wheel zooms and WASD and QE move the camera. R reloads the scene, F1 toggles
Jolt's [debug renderer](debug-renderer.md), H hides the on-screen info and Esc goes back to the menu. Scenes with a
car, a character or a ragdoll list their own keys on screen. Vehicles start on an autopilot that any drive key turns
off.

The examples read input through the Input System package when it is installed and through the old Input Manager
otherwise.

## Groups

| Group | Scenes |
|---|---|
| Basics | AllowedDOFs, DampingAndGravity, DynamicMesh, EdgesAndManifolds, FrictionRamp, Funnels, Gyroscopic, HelloWorld, KinematicAndRuntimeChanges, ManyBodies, MassAndCenterOfMass, MotionQuality, Restitution, SaveRestoreState, Stacking |
| Shapes | ConvexHull, ConvexPrimitives, Decorators, DynamicScaledShape, HeightField, MeshShape, MutableCompound, PlaneShape, ScaledShapes, StaticCompound |
| Constraints | BasicJoints, BreakForce, Hinge, Mechanisms, PathConstraint, SixDOF, Slider, SolverSettings, Springs, SwingTwist |
| Characters | CharacterControllerStyle, CharacterVsCharacter, PlanetGravity, RigidCharacterCourse, VirtualCharacterCourse |
| Ragdolls | AnimatedRagdoll, RagdollDrop, RagdollPile |
| Vehicles | Car, Motorcycle, SixDOFCar, Tank, VehicleStress, WheelAlignment |
| SoftBodies | Cloth, LRA, PressureBalloons, SkinnedCloth, SoftBodyContacts, SoftBodyProperties, SoftBodyStress, SoftVsShapes, UpdatePositionAndForce |
| Hair | HairFromMesh, HairGuideCurves, HairOnSphere |
| Queries | CollisionEvents, ContactModification, LayersAndFiltering, Overlaps, PhysicsMaterials, QueryFiltering, RayAndShapeCasts, SensorsAndTriggers, WaterBuoyancy |

QueryFiltering shows `PhysicsTraceBuilder.WithShapeFilter` and `IgnoreShape` on rays, casts and overlaps.
