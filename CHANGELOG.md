# Changelog

The `main` branch supports Unity 6.7 and later. The current package version is `0.6.0` with Git tag `v0.6.0`. The Unity 6.7 releases through 0.3.0 keep their `6.7/` tag prefix.

## [Unreleased]

## [0.6.0] - 2026-12-31

### Added

- Four [Surface Cache GI profiles](Documentation~/NativeRendering.md#surface-cache-gi) provide a filtering-only option and three transport and resolution budgets. They leave activation and intensity to the project's base Volume.
- [Screen Space GI](Documentation~/NativeRendering.md#screen-space-gi) can capture opaque HDR color, sky and eye depth together. An optional second Sobol ray refines uncertain samples. Surface history recovery and covered-cell skipping are opt-in Volume settings.

### Changed

- SSGI aligns half-resolution samples with full-resolution depth and motion, including odd image sizes. The denoiser validates surfaces, clips reprojected lighting, adapts the filter radius and can reuse a short-lived view after rapid turns.
- Eligible HDR cameras limit each ray's brightest channel to 10 while preserving hue. Other supported cameras keep the raw camera history path.

## [0.4.0] - 2026-12-29

Install with `https://github.com/kx1125/TsukuyomiRP.git#v0.4.0`.

### Added

- CharacterNPR supports URP lighting, head orientation controls and contour rendering through ObjectOutlinePass.

### Changed

- Material shaders now live in `Shaders/Materials/`. Shader names and asset GUIDs are preserved. The [material guide](Documentation~/MaterialValidation.md) maps old paths to the new files. Tools that load ShaderLab sources by path should update their paths.
- PBR, OpenPBR and Toon share material input helpers, Forward setup, auxiliary passes, BRDF operations and inspector controls. Existing HLSL include paths continue to work.
- Shared keyword groups and stage-specific declarations reduce redundant shader variants. SpecularPBR skin passes omit unused work.
- Standard particle inspector toggles no longer create undeclared keywords. Explicit soft-particle and custom-data keywords remain available.

## [0.3.0] - 2026-12-28

Install with `https://github.com/kx1125/TsukuyomiRP.git#6.7/v0.3.0`. See [Sky and time of day](README.md#sky-and-time-of-day) for setup.

### Added

- Sky Atmosphere renders a scattering sky, sun, moon, stars and distance- and height-dependent aerial perspective, including a configurable urban haze layer.
- Time Of Day drives a directional light, weather, cloud shadows and daylight grading. Ambient SH and filtered sky reflections can blend between captures. Scene-specific profile overrides keep the renderer asset unchanged.
- Three cloud layers support terrain intersections, flight through the cloud volume, local lighting, scene shadows and per-layer temporal reconstruction.
- VolumeLight offers an optional Froxel fog path with sky and light scattering, local fog and clearing volumes, wind-driven noise, distant shadows and temporal reprojection.

### Changed

- Planar reflections can reuse the dynamic sky. Transparent PBR, OpenPBR, toon, glass, water and particle shaders account for atmospheric attenuation and scattering.
- Froxel history can tolerate gradual zoom while preserving camera-cut invalidation. Other effects keep their existing projection checks.

## [0.2.0] - 2026-12-26

Install with `https://github.com/kx1125/TsukuyomiRP.git#6.7/v0.2.0`.

### Added

- [First-person views and particle decals](Documentation~/FirstPersonAndDecals.md) support independent foreground culling and depth, camera-specific mask views for enhanced FSR3, and Shuriken mesh and vertex stream validation.
- Per-camera native pass detection, Renderer Feature order diagnostics and opt-in styling for URP SSAO and GTAO.
- Screen-space reflection sampling, material opt-out and DepthNormals smoothness on PBR, SpecularPBR, both OpenPBR quality tiers and Toon Environment Common. See [native rendering](Documentation~/NativeRendering.md).

### Changed

- Allocate SSGI normal and GI histories only for active denoising stages. Keep jitter information for reprojection when denoising is off.
- Reuse pass ownership data when compiling the RenderGraph plan. Simplify the depth pyramid and GTAO compute paths and remove redundant shader includes and state declarations.
- Custom integrations that call internal kernels directly should use `BlurUpsample` for the half-resolution GTAO resolve. The unused `BilateralUpsampling`, `BoxUpsampling`, `Blur` and `Blur_FullRes` kernels and the `ENABLE_CHECKERBOARD` and `PACK_AO_DEPTH` variants have been removed. The package no longer sets `_PerObjSceneShadowOffset0`, `_PerObjSceneShadowOffset1` or `_RayMarchingReflectsSky`.

### Fixed

- Support custom OpenPBR variants that opt out of screen-space occlusion and keep inactive clearcoat inputs finite.
- Skip GTAO trace threads outside the active target on dimensions that are not multiples of eight.
- Restore the camera viewport and projection after foreground rendering. Use the correct instance transform for particle decals.
- Align [character and toon shading](Documentation~/CharacterAndToon.md) across lighting, depth, motion and skin passes. Correct scene outline history, scene effect exposure and [post-processing composition](Documentation~/PostProcessing.md).
- Restore registered point and spot lights, loaded probe scattering, world-space shadow selection and finite depth-limited fog integration. Preserve camera alpha and remove a full-resolution fog copy.
- Isolate planar receiver materials before culling, restore URP camera globals before prepasses and clear reflection bindings after transparent water. See [lighting and reflections](Documentation~/LightingAndReflections.md) for the mirror lighting limits.
- Use URP 17.7 slope and per-slice caster bias, limit PCSS taps to their own tile, and preserve native shadows for unselected casters and punctual lights.
- Coordinate screen shadow ownership with the native Renderer Feature, reset bindings before transparents, and skip unused penumbra textures.
- Trace contact shadows relative to the camera, bound every compute thread and use sampled single-channel UAV formats. See the [shadow guide](Documentation~/ShadowValidation.md).
- Avoid duplicate GTAO, tonemapping and Bloom work when the native producer runs. Release custom AO bindings after use and keep Diffusion independent.
- Correct pre-exposure of reflected color and volume lighting. Allow planar reflection materials that declare the local keyword.
- Fix the additional vertex lights variant of PBR and the SpecularPBR DepthNormals dependency.

## [0.1.1] - 2026-12-13

Install with `https://github.com/kx1125/TsukuyomiRP.git#6.7/v0.1.1`.

### Fixed

- Removed obsolete upscaler API calls from Scene Outline and FSR3 masks. The old `ENABLE_UPSCALER_FRAMEWORK` symbol no longer selects a broken code path. Enhanced masks still require the AMD module.
- Scene Outline now uses the camera's resolved backend, jitter and history revision from the native temporal path.
- Supplied `SampleBaseMap` for URP 17.7 alpha-tested ShadowCaster, DepthOnly and MotionVectors passes. Shared material bindings replace deprecated SurfaceInput and motion vector includes.
- Initialized the OpenPBR environment radiance accumulator on all paths, preserving the single-sample and four-sample reflection modes.

### Project setup

Remove the old scripting symbol. Core-only profiles must omit the old Neural Rendering node. Unresolved managed references prevent a profile from being applied.

## [0.1.0] - 2026-12-13

First Unity 6.7 release. Install with `https://github.com/kx1125/TsukuyomiRP.git#6.7/v0.1.0`. This series starts from the rendering features in `main` at `v0.4.1`.

### Requirements and compatibility

- Target Unity 6000.7.0f1 with URP/Core 17.7.0. Install the NVIDIA or AMD built-in module only for backends that need it.
- Configure native upscaler priority and options on the URP asset. Projects using the previous upscaling API or assets should stay on the matching legacy release. This series has no automatic migration.

### Added

- Added `UpscalingController` for capability queries, quality selection, camera observations, history resets and reversible runtime overrides.
- Added FSR3 Enhanced with separate reactive and composition masks, automatic color comparison, material controls and support for custom mask views.
- Moved DLSS Neural Rendering into an optional preview package with its own profile sample. Native plugins load on demand. The core LookDev profile works independently of the extension.

### Changed

- Adapted RenderGraph scheduling, camera inputs, resource ownership and per-object shadow camera restoration to URP 17.7.
- Shared temporal data and history reset rules across camera resources, SSGI and scene outlines. Exposure changes now adjust pre-exposed history colors.
- Updated the common shader library for URP baked GI, light probes, screen-space irradiance and pre-exposure.

### Validation

Windows Editor on D3D12 and Forward+ passed 58 tests and 212 targeted shader compilation checks. One FSR4 test was skipped on the RTX 4090. See the [known issues](README.md#validation-and-known-issues) for limits on FSR3 switching, Neural Rendering performance and Player coverage.

## Earlier release series

To keep the November 2026 release of 0.4.0, use `https://github.com/kx1125/TsukuyomiRP.git#legacy/v0.4.0`. Other releases in this section keep their original tags, including `v0.4.1`.

### [0.4.1] - 2026-12-06

#### Added

- PCSS supports a shadow gradient for main-light diffuse shading on PBR and Toon materials. Set the gradient on the Pass or override it in a Volume. With positive gradient intensity and no assigned texture, PCSS uses the pipeline's bundled `PcssShadowRamp.png`.
- GTAO supports a gradient from fully occluded to open for direct and indirect diffuse lighting, with separate controls for the gradient and its intensity on the Pass and Volume.
- The new Gradient Ramp asset stores its editable gradient and baked texture together. Create or edit it from the Inspector, with undo and redo support.

### [0.4.0] - 2026-11-09

#### Added

- Added the `TsukuyomiRP/Toon/EnvironmentCommon` shader for environment materials, with toon shadow bands, highlights and rim lighting.
- Added `ObjectOutlinePass` to draw material outlines against camera depth after opaques. Materials control line color, width and the extrusion normal. The Object Outline Volume controls visibility and distance fade.
- Scene Scan can draw persistent silhouettes and surface creases through its existing color composite. Add the Scene Outline Profile node to enable it and attach Scene Outline Exclude to character roots to omit their outlines. Volume overrides control line color, opacity, width and edge thresholds.
- Scene Outline now stabilizes distant edges on cameras using Tsukuyomi DLSS or FSR3. The node's Temporal Stability switch controls per-camera coverage history for both the base and scan outlines.
- Added a Diffusion post-process node with Profile and Volume controls for intensity, blur radius and the HDR highlight limit used by the blur.

#### Changed

- The Profile Inspector groups Passes by injection point and supports drag reordering within each stage. The Graph Editor shows the same order with numbered nodes and links.
- Bloom, Diffusion and Tonemapping share one final Uber draw per injection point. Bloom and Diffusion build their blur textures from the same scene color, and the draw blends active effects in Profile order.
- Each Profile accepts one node of each built-in post-process type. For older Profiles with duplicates, the runtime uses the first node of that type and logs a warning.

#### Fixed

- Contact Shadow, GTAO, SSGI, Volume Light and the built-in post-process nodes now respect the camera's Post Processing switch.
- URP copies the opaque color before the scene outline or surface scan draws. Transparent materials sample the scene before outlines, while FSR3's optional opaque capture includes the composited color for its reactive mask.
- The Graph Editor reloads external Profile edits when its draft is clean and preserves pending edits when both have changed. Pasting checks the node type, rendering stage and per-Profile limits.

### [0.3.1] - 2026-11-04

#### Fixed

- Enabled SceneScan Profile nodes now stay idle until a camera or Volume requests playback. Clearing camera overrides returns each module to its Volume setting, which defaults to off.

### [0.3.0] - 2026-10-28

#### Added

- Added Profile-authored Pass nodes with stable IDs, rendering stages, Enabled switches and serialized parameters. New Profiles start empty; Graph Editor discovers Pass types and applies validated drafts.
- Added generic execution plans, resource requirements, shared auxiliary services, native ScriptableRenderPass adaptation and automatic type preservation for independently authored Pass assemblies.
- Added the common `PrepareRecording` lifecycle method for resolving settings before activity checks, resource requests and recording.

#### Changed

- Moved built-in effects, Scene Scan composition, post-processing, FSR3 masks and Neural Rendering into Profile-controlled Passes. RendererFeature now manages configuration, scheduling and lifecycle without hardcoded effect assembly.
- Consolidated effect preparation into the corresponding Pass files and migrated the LookDev sample Profile to node configuration.
- Made node Enabled the master gate for Profile, Volume and explicit camera controls. Shared helpers are requested only by enabled consumers; they do not implicitly enable other effects.
- Updated the development guide for independent Pass integration, camera isolation, dependency ordering and resource ownership.

#### Fixed

- Fixed parameter editing and live updates in the Profile Inspector and Graph Editor, pending field submission on Save & Apply, external-change conflicts, Undo/Redo identity and Inspector foldout spacing.
- Isolated runtime settings, Volume results, histories and resources across cameras and Renderers sharing a Profile; corrected dynamic ordering and supported Camera Stack, Scene View, Preview and repeated-render handling.
- Restored global state and released retired resources when nodes or their final consumers are disabled or removed, Profiles change, or cameras are destroyed.
- Handled RendererFeature disable/re-enable, Play Mode transitions with or without domain reload, script reload and shutdown; reset Scene Scan camera state when returning to Edit Mode.

#### Removed

- Removed fixed Pass registration, obsolete effect assembly and redundant preparation wrappers. Temporary migration and validation code is excluded from the runtime package.
- Removed twelve unreferenced legacy character and lighting HLSL files and the unused FSR3 mipmap-bias callback implementation.
- Removed the unused FSR3 settings UI, camera-normal requirement helper, private fields, and commented-out particle and SSGI code.

### [0.2.1] - 2026-10-16

#### Added

- Added independent VoxelTransition, ScanPostProcess, XrayRender and SpatialGridRender Passes, with Profile and Volume controls and static camera APIs for project frontends.
- Added separate surface scan, voxel glitch, horizontal glitch and chromatic split switches, plus explicit renderer registration for highlights and exclusions.
- Added standalone spatial-grid coverage and an internal camera-local Mesh backend that keeps geometry and resource layouts out of the public API.

#### Changed

- Kept effect timing, curves, random inputs, presets and gameplay target categories in the consuming project; the package contains rendering logic and strongly typed parameters.
- Preserved the original scan composition order and appearance, drawing the spatial grid after scan composition and before transparents, with glitch and chromatic effects before Bloom.
- Documented runtime control precedence, animation snapshots, camera cleanup and the four feature APIs.

#### Fixed

- Request an intermediate color attachment for standalone spatial-grid rendering and isolate camera settings and backend resources.

#### Removed

- Removed the empty Editor template and unused PostProcessTestPass and TwoStageFullscreenPass examples.
- Removed local validation probes, test-runner helpers and repair backups from the package; regression tests are maintained in the consuming project.

### [0.2.0] - 2026-09-29

#### Added

- Added `GraphFeaturePass` and typed Raster, Compute and Unsafe nodes for recording multiple native RenderGraph passes at one injection point, plus fullscreen and copy helpers.
- Added resource creation/import helpers, explicit texture-slot collection, and shared Depth Pyramid requirements with support and ordering checks.
- Added reusable buffered-history allocation and texture descriptor helpers, plus a two-stage fullscreen example.

#### Changed

- Reduced recurring managed allocations with pooled render-data snapshots, static callbacks, reusable effect arrays and post-processing plans, cached depth-pyramid layouts, and reusable upscaler dispatch descriptions.
- Reused frame-resource views and made `FrameContext` a readonly struct.
- Migrated volumetric fog to a typed graph node and separated Bloom generation from Uber composition with an explicit texture dependency.
- Refactored SSGI to use shared buffered-history helpers and expanded the feature development guide for the new recording APIs.

#### Fixed

- Reject invalid shader pass indices before recording or publishing a fullscreen post-process output.
- Release destroyed-camera upscaler contexts and destroy released FSR3 render textures.
- Update Unity 6.6 upscaler options and resolution negotiation, and initialize UnityRHI against the editor's selected D3D12 runtime unless explicitly overridden.

### [0.1.9] - 2026-09-28

#### Added

- Added OpenPBR SpecularPBR materials and Balanced/High shader variants with their lookup resources.
- Added the unified Tsukuyomi Upscaler for DLSS SR / DLAA and FSR3, with optional DLSS 5 Neural Rendering and bundled Windows native plugins.

#### Changed

- Replaced the legacy Standard shaders with OpenPBR-based SpecularPBR lighting.
- Create and cache volumetric fog and depth-downsampling materials from preloaded shader references, removing the bundled material assets and their resource settings.

#### Fixed

- Support Unity 6.6 / URP 17.6 upscaler construction, framework-owned options, resolution queries and XR eye IDs while retaining the Unity 6.5 / URP 17.5 integration.
- Use Unity's TypeCache for the graph editor's render-pass menu to avoid scanning unloaded assemblies on Unity 6.6.
- Keep volumetric material state private to each pass, release replaced materials when shaders change, and reuse valid materials when another shader is missing.

### [0.1.8] - 2026-09-13

#### Added

- Added Character Common, Face and Hair shaders with shared URP lighting and supporting passes.

#### Changed

- Extracted shared spatial, depth, normal, bilateral upsampling and temporal weighting functions into `ShaderLibrary/DenoiseUtils.hlsl`, reused by Contact Shadows, GTAO, SSGI, SSS and volumetric fog.

#### Fixed

- Fixed GTAO blur/upsample dispatch coverage so the final row and column are written at every resolution without shifting the filter footprint.
- Guarded out-of-range writes and dispatch threads in GTAO and Contact Shadow denoising.
- Declared GTAO and per-object shadow texture dependencies through their lighting consumers.
- Kept camera color unchanged when a PostPass fails to record, and fixed depth attachment and fullscreen blit builder handling.
- Requested intermediate color targets for color sampling and preserved persistent targets between stacked cameras.
- Reallocated persistent resources when descriptors change, isolated camera histories, and rejected incompatible named frame resources.
- Synchronized Profile pass changes at runtime and skipped empty or inactive bridges, with cached pass ordering and texture-slot metadata.

### [0.1.7] - 2026-08-25

#### Added

- Added Screen Space Global Illumination for Tsukuyomi PBR and SSS shaders, including hierarchical tracing, camera histories, temporal validation, dual-stage denoising, and bilateral upsampling.
- Added a grouped SSGI Volume inspector and a history-safe full-screen Debug Output for the final SSGI signal.
- Added a depth-reconstructed Box Volume particle decal shader with HDR emission, angle fading, Custom1 data, GPU-instanced Shuriken projection, and a setup-validating material inspector.

#### Fixed

- Fixed black SSGI miss regions when the URP Asset uses Light Probe Groups by falling back to the default Environment Lighting ambient probe.
- Made Local particle render alignment part of Particle Decal validation and repair, with a targeted warning for World alignment ignoring emitter Transform rotation.

### [0.1.6] - 2026-08-10

#### Added

- Added a transparent glass shader with sphere-model refraction, reflection-probe Fresnel, direct specular lighting, MatCap overlay, and an alpha-blended non-refraction mode.
- Added a water shader with depth-based absorption, refraction, planar and probe reflections, Gerstner waves, foam, and caustics.

#### Changed

- Improved planar-reflection frustum culling and enabled planar-reflection keywords for the water shader.
- Centralized renderer-feature bridge-pass setup and enqueue handling.

### [0.1.5] - 2026-07-26

#### Added

- Added pass node inspection and editing to the render graph tooling.
- Added a standard particle shader with its custom material inspector.
- Added render-object pass support and a first-person weapon camera rendering feature.

#### Fixed

- Updated shader keywords and includes to resolve Unity 6 rendering warnings.

### [0.1.4] - 2026-07-18

#### Fixed

- Renamed the LookDev sample render pipeline asset and renderer data to avoid GUID collisions with Unity's default URP project assets.
- Regenerated the sample render pipeline asset and renderer data GUIDs, and updated the sample setup flow and documentation.

### [0.1.3] - 2026-07-18

#### Added

- Added the LookDev package sample with its scene, rendering configuration, and required assets.

#### Fixed

- Added a user-confirmed LookDev setup flow that applies the required URP Asset and repairs APV Scene GUID references after sample import.
- Synchronized the package manifest and installation links with the published version.

### [0.1.1] - 2026-07-16

#### Fixed

- Added missing Unity metadata for the license and changelog files so the package imports cleanly from an immutable Git package cache.

### [0.1.0] - 2026-07-15

#### Added

- Initial public release.
- Custom URP rendering features, shaders, and editor tooling.
- Support for Unity 6000.5 and URP 17.5.
