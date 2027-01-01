# Installation

Jolt Physics for Unity can be installed four ways. Three of them go through the Package Manager and install the
package into the `Packages` folder: a Git URL, a tarball from GitHub Releases, and the OpenUPM registry. The fourth is
the Unity Asset Store, which imports the package into your `Assets` folder. Pick one route per project. The routes
share the same files and GUIDs, so two copies in one project clash.

## Requirements

| What | Needs |
|---|---|
| Unity | 6000.3 or later |
| Packages | Burst 1.8.28, Collections 2.6.2 and Mathematics 1.3.3 or later. The Package Manager routes install them for you. |
| Platforms | Windows x64 and arm64, macOS, Linux x64 and arm64, Android arm64 and x86_64, iOS arm64 |
| Scripting backends | Mono and IL2CPP |
| Render pipeline | Any. The example scenes work in URP, HDRP and the built-in render pipeline. |

Double precision builds (`JOLT_DOUBLE_PRECISION`) have native libraries for Windows only. See
[Features](features.md#platforms) for the library of each platform.

## Install from a Git URL

This route needs [Git](https://git-scm.com/) installed and on your PATH, because the Package Manager clones the
repository.

1. In Unity, open Window > Package Manager.
2. Click the + button at the top left and choose Install package from git URL.
3. Enter `https://github.com/k1lly0u/JoltPhysicsUnity.git#v1.0.2` and click Install.

The part after `#` is the release tag. Without it you get the newest commit of the default branch, which may not be a
release. You can also add the line to `Packages/manifest.json` yourself:

```json
{
  "dependencies": {
    "com.blackout.joltphysics": "https://github.com/k1lly0u/JoltPhysicsUnity.git#v1.0.2"
  }
}
```

## Install from a tarball

1. Open the [Releases page](https://github.com/k1lly0u/JoltPhysicsUnity/releases) and download
   `com.blackout.joltphysics-1.0.2.tgz` from the release you want.
2. Put the file where it can stay. Unity reads it from that path every time the project resolves its packages.
3. In Unity, open Window > Package Manager, click + and choose Install package from tarball, then pick the file.

To share the project with a team, keep the tarball inside the project folder and commit it. Unity writes the path to
`Packages/manifest.json`. A relative path there is relative to the `Packages` folder, for example
`"com.blackout.joltphysics": "file:../Tarballs/com.blackout.joltphysics-1.0.2.tgz"`.

## Install from OpenUPM

[OpenUPM](https://openupm.com/) is a public package registry. Install the package with the openupm command line tool
or by adding the registry by hand.

With the command line tool, which needs [Node.js](https://nodejs.org/), run these in your project folder:

```
npm install -g openupm-cli
openupm add com.blackout.joltphysics
```

By hand:

1. Open Edit > Project Settings > Package Manager.
2. Under Scoped Registries, click + and fill in Name `package.openupm.com`, URL `https://package.openupm.com` and
   Scope(s) `com.blackout`. Click Save.
3. Open Window > Package Manager, choose My Registries in the list on the left, select Jolt Physics for Unity and click
   Install.

Both ways leave this in `Packages/manifest.json`:

```json
{
  "scopedRegistries": [
    {
      "name": "package.openupm.com",
      "url": "https://package.openupm.com",
      "scopes": [ "com.blackout" ]
    }
  ],
  "dependencies": {
    "com.blackout.joltphysics": "1.0.2"
  }
}
```

## Install from the Unity Asset Store

The Asset Store listing is not live yet. This section describes how it will work.

1. Install the dependencies first, so the package compiles as soon as it is imported. In Window > Package Manager,
   click + and choose Install package by name, then install `com.unity.burst`, `com.unity.collections` and
   `com.unity.mathematics` one at a time. Leave the version empty to get the newest one.
2. Add Jolt Physics for Unity to your assets on the Asset Store.
3. In Unity, open Window > Package Manager, choose My Assets on the left, select Jolt Physics for Unity, click Download
   and then Import. Import every file in the list.

The package goes to `Assets/Plugins/JoltPhysics`. The example scenes come with it in
`Assets/Plugins/JoltPhysics/Samples`, already imported. Delete that Samples folder if you do not want them. If you keep
any group, keep `Samples/Common` too.

## After installing

Open Edit > Project Settings > Jolt Physics once. It creates `Assets/Resources/JoltConfiguration.asset`, which holds
gravity, the object layers, the collision matrix and the solver settings. Then continue with
[Getting started](getting-started.md).

## Import the samples

The samples are the example scenes, one sample per group, plus the Common sample with the camera, the on-screen info
and the example menu. Every group needs Common.

1. Open Window > Package Manager and select Jolt Physics for Unity.
2. Open the Samples tab and click Import next to Common.
3. Click Import next to each group you want, such as Basics or Vehicles.

The Package Manager copies them to `Assets/Samples/Jolt Physics for Unity/1.0.2/`. To look around, open
`Common/Scenes/ExampleMenu.unity` there and press Play. The menu lists every example scene you imported. Click one to
open it, and press Esc in an example to come back. Tools > Jolt > Examples > Add Example Scenes To Build Settings puts the menu
and the example scenes into the build settings for a player build. [Examples](examples.md) describes every scene and
the controls.

The Asset Store copy has the samples in `Assets/Plugins/JoltPhysics/Samples` already, so open
`Samples/Common/Scenes/ExampleMenu.unity` there.

The example scenes work in the Universal Render Pipeline (URP), HDRP and the built-in render pipeline. They are saved
with URP materials, and in a project on another pipeline the Example Pipeline Materials component on each scene's
Example object gives every object the default material of the pipeline in use when the scene opens, keeping its
color. A player build gets the same materials. The lighting is set up for URP, so in HDRP the objects look right but
the sky is dark, since HDRP measures the sun in lux. The examples read input through the Input System package when it is
installed, and through the old Input Manager otherwise.

## Update

Read the [changelog](https://github.com/k1lly0u/JoltPhysicsUnity/blob/main/CHANGELOG.md) before you update.

- **Git URL.** Change the tag in `Packages/manifest.json`, for example to `#v1.1.0`, or add the package again from the
  Git URL with the new tag.
- **Tarball.** Download the new tarball and install it from tarball as before. Delete the old file afterwards.
- **OpenUPM.** Select the package in the Package Manager and click Update, or run
  `openupm add com.blackout.joltphysics@<version>`.
- **Asset Store.** In the Package Manager, under My Assets, select the package, click Update and then Import.

Imported samples are not updated with the package. Import them again from the Samples tab. They go to a new folder
named after the new version, so delete the old version's folder under `Assets/Samples/Jolt Physics for Unity/`.

## Uninstall

1. Remove the package. For the Package Manager routes, select it in Window > Package Manager and click Remove. For the
   Asset Store copy, delete `Assets/Plugins/JoltPhysics`.
2. Delete `Assets/Samples/Jolt Physics for Unity` if you imported samples.
3. Delete `Assets/Resources/JoltConfiguration.asset` if you no longer need the settings.
4. Remove `JOLT_DOUBLE_PRECISION` and `JOLT_NATIVE_DEBUG` from Player Settings > Scripting Define Symbols if you added
   them.
5. If you added the OpenUPM registry only for this package, remove it in Project Settings > Package Manager.

Jolt components left on GameObjects become missing scripts, so remove them or swap them for Unity's physics components
before you uninstall. Burst, Collections and Mathematics stay installed, since other packages often use them.
