![TsukuyomiRP](Documentation~/Images/b4b1b4a4-47fb-49ec-9658-2636c1ba4e48.png)

# TsukuyomiRP for Unity 6.7+

TsukuyomiRP adds profile-driven RenderGraph passes, stylized lighting, shadows and native upscaling controls to Unity's Universal Render Pipeline.

## Compatibility

The `main` branch supports **Unity 6.7 and later** (minimum Editor version `6000.7.0f1`). Use the URP and Core RP versions that match your Editor.

| Release | Tested Editor | Tested packages | Test environment |
| --- | --- | --- | --- |
| [v0.6.0](CHANGELOG.md) | Unity 6000.7.0f1 | URP and Core 17.7.0 | Windows Editor, D3D12, Forward+, RTX 4090 |

Use `v0.6.0` for Unity 6.7 and later. If your project depends on the November 2026 release of 0.4.0, pin `legacy/v0.4.0` to keep that version.

Projects on earlier Unity versions should keep their compatible package tag. When upgrading to this series, recreate the upscaling settings. Unity does not migrate them automatically.

**New in 0.6.0.** Choose [Surface Cache GI](Documentation~/NativeRendering.md#surface-cache-gi) for indirect light from outside the camera view, or [Screen Space GI](Documentation~/NativeRendering.md#screen-space-gi) for indirect light from visible surfaces. Four optional Volume profiles tune Unity's surface cache. SSGI adds depth-aware HDR history, Sobol sampling and motion-aware denoising. Both work with the built-in URP package.

**Introduced in 0.4.0.** The [material shader guide](Documentation~/MaterialValidation.md) covers the new file layout, shared lighting code and keyword groups. Existing materials keep their shader names and asset GUIDs. CharacterNPR adds URP lighting and outlines. The [sky and time of day](#sky-and-time-of-day) features introduced in 0.3.0 remain optional.

**Rendering guides.** The [native rendering guide](Documentation~/NativeRendering.md) covers SSR, native SSAO and GTAO, Fixed Exposure, AgX and Bloom. The [shadow guide](Documentation~/ShadowValidation.md) covers per-object atlas settings, native shadow ownership, PCSS gradients and contact filtering. The [lighting and reflection guide](Documentation~/LightingAndReflections.md) covers fog lights, loaded APV data, automatic planar receivers, transparent water and mirror lighting limits. The [character and toon guide](Documentation~/CharacterAndToon.md) covers face anchors, hair textures, skin diffusion and environment light bands. See [first-person views and particle decals](Documentation~/FirstPersonAndDecals.md) for custom culling, depth, FSR3 masks and Shuriken setup.

## Install

Install Git and Git LFS before opening Unity. The Git URLs below require the published tag. For a local checkout, install the root `package.json` from disk. In **Window > Package Management > Package Manager**, select **Install package from git URL** and paste the following URL.

```text
https://github.com/kx1125/TsukuyomiRP.git#v0.6.0
```

For a version-controlled project, merge this dependency into `Packages/manifest.json` and keep the other entries.

```json
{
  "dependencies": {
    "tsukuyomi.render-pipelines.universal": "https://github.com/kx1125/TsukuyomiRP.git#v0.6.0"
  }
}
```

For a local installation, check out `v0.6.0` and run `git lfs pull` before opening the sample.

## Set up a renderer

1. Open **Project Settings > Tsukuyomi RP** and select **Use Package Default** to register the bundled render resources.
2. Create a **Pipeline Profile** from the Assets menu. Add **Tsukuyomi Feature** to the Universal Renderer Data used by your camera, then assign the profile.
3. Open **Graph Editor** in the profile Inspector, add a pass and click **Save & Apply**. Enable camera post-processing for effects that require it.

The core works without vendor modules. For DLSS 4 or FSR3/FSR4, add `com.unity.modules.nvidia` or `com.unity.modules.amd` version `1.0.0` to the project and restart the Editor. Remove the obsolete `ENABLE_UPSCALER_FRAMEWORK` symbol from Player Settings. The core now ignores it. See [native upscaling](#native-upscaling) for backend selection.

For a core-only project, omit `NeuralRenderingPass` from the profile. An unresolved pass prevents the entire profile from loading. If you need Neural Rendering, install the optional extension and add its node to a new profile.

## Profile and Graph Editor

New `TsukuyomiPipelineProfile` assets start empty. Double-click a rendering stage in Graph Editor to add a pass. Expand a stage in the Inspector to edit parameters, toggle passes or drag them into order. Numbered nodes and links show the saved order.

The Graph Editor refreshes a clean draft when the Profile changes externally. If the draft also has edits, the window keeps them and prompts you to reload before applying.

Each RendererFeature owns its Pass runtime instances and camera resources. Passes prepare their settings in `PrepareRecording` and declare their dependencies and restoration steps; the Feature handles generic scheduling and lifecycle management. New Passes provide their own code and resources and are discovered automatically, without adding effect-specific fields or branches to the framework.

Settings resolve from node defaults, then checked Volume fields, then explicit camera overrides. **Enabled is the master switch:** an absent or disabled node cannot be activated by Volume or camera API overrides.

## Native rendering

Place the URP **Screen Space Reflection** and **Screen Space Ambient Occlusion** features before **Tsukuyomi Feature**. Use the camera's Volume to choose the active effects. For material shading leave **After Opaque** off. Native AO takes precedence over custom GTAO per camera. Opt into **Apply Gradient To Native AO** on the GTAO node for styling.

## Sky and time of day

1. In the Pipeline Profile, add **Environment > Sky Atmosphere** at **Before Skybox** and click **Save & Apply**. Use a perspective Base camera with a **Skybox** background. Create an atmosphere asset with **Create > TsukuyomiRP > Sky Atmosphere** and assign it to the node.
2. Add **Rendering > Tsukuyomi Time Of Day** to one object in the active scene. Assign a directional **Key Light** and a game **Environment Camera**. Set **Hours** to `17.5` to preview sunset, then enable **Run Clock**. **Minutes Per Day** controls the duration of a full cycle.
3. For exposure and color by time of day, create **TsukuyomiRP > Daylight Grading**, assign it to **Daylight** and enable camera post-processing. Use **Smooth Environment** to blend ambient light and reflections, and **Stabilize Twilight** to soften the day-to-night transition.
4. Enable **Volumetric Clouds** and **Temporal Clouds** on the sky node. Use **Weather Blend** on the clock to move between two weather presets. For shadows on the ground, enable **Cast Cloud Shadows** and URP **Light Cookies**, and leave the directional light's cookie slot free. For flight through cloud layers, enable **Cloud Flight** on the atmosphere asset.
5. For local light shafts and fog, add **VolumeLight** at **BeforePostProcess** and enable **Froxel Fog**, main light contribution and **Follow Time Of Day Weather**. Adjust density and distance in **TsukuyomiRP > Volume Light**. Enable **Froxel Local Volumes** to use **Tsukuyomi Local Fog** boxes and ellipsoids in Add or Clear mode.

The full path needs compute shaders, 3D textures and compatible floating-point texture formats. Ambient and reflection updates require asynchronous GPU readback. For scripted time control, disable **Run Clock** and call `clock.SetTime(hours)`. Use `clock.RequestEnvironmentUpdate()` after a time jump and `UpscalingController.ResetHistory(camera)` after a camera cut.

## Post-processing

See the [post-processing guide](Documentation~/PostProcessing.md) for ordering, scaling, and custom material compatibility. Enable **Post Processing** on the camera and add **Bloom**, **Diffusion** or **Tonemapping** to the **BeforePostProcess** stage. The custom composite blends the active effects in Profile order. An active URP tonemapper or Bloom composite replaces the matching custom effect and leaves Diffusion available. To tune Diffusion, set **Intensity**, **Radius** and **Highlight Limit** on the node or in the **TsukuyomiRP/Postprocessing/Diffusion** Volume override.

## Toon environment materials and object outlines

Assign **TsukuyomiRP/Toon/EnvironmentCommon** to an environment material. The shader exposes toon shadow bands, specular and rim lighting. Its RMOE texture packs roughness, metallic, occlusion and emission mask into the R, G, B and A channels.

For mesh outlines, add **ObjectOutlinePass** to **AfterOpaque** in the Profile Graph Editor and click **Save & Apply**. By default it draws opaque renderers on the selected layers whose material has an `ObjectOutline` LightMode pass. Set **Outline Color** and **Outline Width** on the material. Width is measured in pixels at 1080p. **Mesh Normal** uses the mesh normals. Choose **Vertex Color** for meshes with smooth tangent-space normals encoded in vertex RGB.

Add **TsukuyomiRP/Object Outline** to a Volume to toggle the outline or set **Distance Fade Start** and **Distance Fade End** in world units. With no fade override, the material width applies at every distance. A zero width or a missing baked normal suppresses the hull. Set the line color in scene space. The shader applies fog and camera pre-exposure once.

The node keeps its **AfterOpaque** slot. It draws after the skybox and any URP opaque color copy, before the scene outline, Enhanced FSR3 opaque capture and transparent objects. Refraction reads a clean background. The expanded hull still writes to live depth. It does not add a velocity pass or request an opaque texture.

## SceneScan rendering features

SceneScan provides four independent playback modules and an optional persistent outline. Add their nodes in Graph Editor and edit the settings in the Profile Inspector. All five nodes accept `TsukuyomiRP` Volume overrides.

| Feature | Public Pass | Responsibility |
| --- | --- | --- |
| VoxelTransition | `TsukuyomiVoxelTransitionPass` | Voxel sampling, screen expansion and distortion |
| ScanPostProcess | `TsukuyomiScanPostProcessPass` | Surface scan/grid, reveal, flash, voxel glitch, horizontal glitch and chromatic split |
| XrayRender | `TsukuyomiXrayRenderPass` | Registered renderer masks, private target depth and highlights behind walls |
| SpatialGridRender | `TsukuyomiSpatialGridRenderPass` | World-space lattice points and connecting lines |
| Scene Outline | `SceneOutlinePass` | Persistent scene silhouettes and surface creases, with optional character exclusion |

**Scene Outline** draws when both its Profile node and the camera's **Post Processing** switch are enabled. Here **Width** is a sampling radius in output pixels. **Temporal Stability** accumulates geometric coverage on eligible cameras and falls back to spatial edges when motion is unavailable. See [Scene effects](Documentation~/SceneEffects.md#persistent-scene-outline) for history and exclusion rules. Attach **Scene Outline Exclude** to a character root to exclude its visible renderers. The other four nodes start on standby. Start playback for a camera with `SetCameraEnabled(camera, true)` or turn on the corresponding Volume's `enable` override. Project code owns timing, curves and presets. Scan, voxel glitch, horizontal glitch and chromatic split have separate switches.

```csharp
TsukuyomiScanPostProcessPass.SetCameraEnabled(camera, true);
TsukuyomiScanPostProcessPass.SetCameraEffectEnabled(camera, ScanPostEffect.ChromaticSplit, false);
// At the end of playback, return to the Volume setting (off by default).
TsukuyomiScanPostProcessPass.ClearCamera(camera);
```

Each effect switch overrides only the specified bits. Clearing camera overrides restores the current Profile, Volume and instance values. Use [Scene effects](Documentation~/SceneEffects.md#execution-and-precision) to check mask dependencies, screen-only transitions, pre-exposure and transparent ordering.

SpatialGridRender can run independently with full coverage; its current Mesh backend remains private so future particle or Compute Shader implementations can retain the public parameter API.

See [Scene effect APIs](Documentation~/SceneEffects.md) for coverage, animation, renderer registration, resource cleanup and execution order, and the [feature development guide](Documentation~/FeatureDevelopmentGuide.md) for custom Pass integration.

## Native upscaling

Use **Upscaling** on the URP asset. The tested PC priority is DLSS 4, FSR4, FSR3, STP, Auto. Add Options for each manually selectable upscaler. Enable camera post-processing, disable MSAA and use a single Game camera for temporal reconstruction. Keep an active Tsukuyomi Feature on the renderer for camera observations.

```csharp
using Tsukuyomi.Rendering;

// On the main thread, once URP is running
var request = new UpscalingRequest("nvidia.dlss4", UpscalingQuality.Quality);
if (!UpscalingController.TryApply(request, out var result))
    UnityEngine.Debug.LogWarning(result.Reason);

// After the next camera render
var status = UpscalingController.GetStatus(camera);
```

Query `GetCapabilities()` before presenting quality choices. `UpscalingRequest.Native` renders at 1:1 with the camera's own AA. `RestoreDefaults()` releases overrides and restores the project configuration. See the [native upscaling guide](Documentation~/NativeUpscaling.md) for history, fallbacks and mask ownership.

The core package uses Unity's GPU modules. Dual masks require the separate `tsukuyomi.fsr3.enhanced` selection and **FSR3 Input Masks** node. For experimental display-resolution NR, install the [optional Neural Rendering package](Extensions~/tsukuyomi.render-pipelines.neural-rendering/README.md) separately. Its native plugins are loaded on demand. Keep `Legacy~` outside Unity's import path.

## Validation and known issues

- On Unity 6000.7.0f1 with D3D12, the cleanup passed three PlayMode tests and preserved all 37 reference images. After the shader fixes, 107 EditMode checks passed, including diagnostic probes. All 14 GTAO reference images still matched. Two 4K scenes also passed a Play Mode smoke test.
- Half-resolution GTAO currently ignores the intensity setting. Use full-resolution GTAO when adjusting intensity.
- Custom passes should tolerate repeated `Deactivate` calls when skipped or when preparation fails. Check required resource handles before recording dependent work.
- Earlier upscaling tests skipped FSR4 quality checks on unsupported hardware.
- With both GPU modules installed, the test camera selected DLSS 4. With only AMD it selected FSR3. With neither module it selected STP. Always check capabilities on the target device.
- Rapid FSR3 switching at 1280×720 caused a D3D12 device removal in an early Editor test. The 1080p tests waited for GPU readback between changes. The original failure remains unresolved.
- Neural Rendering is an optional preview. Its 4K frame times require further investigation. Player builds and full LookDev integration remain unverified.

## Samples

The **LookDev** sample contains a subway scene configured to demonstrate TsukuyomiRP rendering features.

1. Open **Window > Package Management > Package Manager** and select **TsukuyomiRP**.
2. Open the **Samples** tab and import **LookDev**.
3. In the setup prompt, select **Apply and Open**.

The setup assigns the imported `SampleScene_Asset.asset` to Graphics Settings and the active Quality level, repairs APV Scene GUID references if the sample importer changed them, and opens `LookDev.unity`. If the prompt was dismissed, run **Tools > Tsukuyomi RP > Samples > Setup LookDev Sample**.

The sample render pipeline asset references its included renderer and Tsukuyomi pipeline profile. Applying it changes rendering for the current project, so restore your previous pipeline asset after evaluating the sample if necessary.

## License

This project is licensed under the [MIT License](LICENSE.md).

Bundled native libraries and third-party code retain their respective licenses. Review the [third-party notices](Extensions~/tsukuyomi.render-pipelines.neural-rendering/ThirdParty/UnityRHI/ThirdPartyNotices.md) before distribution.
