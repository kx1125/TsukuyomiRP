# Native rendering in Unity 6.7 and later

This guide covers native rendering in `v0.6.0`. GI validation used Unity 6000.7.0f1, URP and Core 17.7.0, Forward+ and D3D12 in the Windows Editor. The package leaves your Renderer, Volume, Quality and project defaults under your control.

## Configure the camera

1. Open the **Universal Renderer Data** selected by the camera. Add the desired URP screen-space reflection and ambient occlusion features above **Tsukuyomi Feature**. Assign the Tsukuyomi profile.
2. Add the matching overrides to a Volume in the camera's layer mask. Start with **After Opaque** disabled for material sampling. Enable post-processing on the camera and Renderer for tone and Bloom comparisons.
3. Enable one native override at a time. Check **Render Graph Viewer** for the producer, its position relative to the opaque draw and its resources. Use **Frame Debugger** to confirm draws and dispatches.
4. Disable the native overrides and check the same camera again. A profile node must be enabled for its custom fallback to run.

The renderer bridge reads the actual pass queue in each camera invocation. It also reads the current Volume stack and the camera and Renderer post-processing gates. The snapshot belongs to that invocation. A queued pass is a scheduling signal. The graph and frame events provide separate evidence of output. A misplaced native feature triggers an Editor warning. If AO ownership is uncertain the custom producer stays idle until the order is fixed.

## Surface Cache GI

Use a Renderer with **Surface Cache Global Illumination** and a global Volume with **Surface Cache Global Illumination** enabled. Disable static batching for the target and select **Raw** for the default mesh buffer target. Keep the Tsukuyomi SSGI node disabled when using Surface Cache GI. It can overwrite the native indirect diffuse input on non-lightmapped materials. Use a Renderer without the Surface Cache feature to return to the original lighting path.

Assign one preset to a higher-priority Global Volume with weight 1. Keep the base Surface Cache override active. These are stock URP Volume Profiles. Selection is explicit and independent of scene identity, camera coordinates and material names. The profiles leave GI enablement, intensity, volume size, cascade count and bounce settings to the base Volume.

| Profile under `Presets/` | Transport samples | Volume resolution | Screen lookups | Denoising passes | Patch spatial filtering | Patch samples |
| --- | ---: | ---: | ---: | ---: | --- | ---: |
| `SCGIFiltering/SCGI_LowCost.asset` | Inherit | Inherit | 16 | 3 | Inherit | 8 |
| `SCGIQuality/SCGI_20Samples_64Cells.asset` | 20 | 64 | 16 | 3 | On | 8 |
| `SCGIQuality/SCGI_28Samples_48Cells.asset` | 28 | 48 | 16 | 3 | On | 8 |
| `SCGIQuality/SCGI_32Samples_128Cells.asset` | 32 | 128 | 16 | 4 | On | 8 |

Start with the filtering profile and enable patch spatial filtering in the base Volume. When prioritizing transport quality, choose the sample budget and volume resolution separately. A higher resolution can substantially increase memory use.

## Screen Space GI

Enable **Ssgi** in the Tsukuyomi profile and post-processing on the camera. Use Forward or Forward+ with a non-XR Base Game camera. Disable Surface Cache GI on this renderer. Add the **TsukuyomiRP / Screen Space Global Illumination** Volume override to adjust tracing and filtering. Only checked overrides replace the profile settings.

Start with a half-resolution trace, 64 steps, depth thickness 0.1, **Scrambled Sobol** and **Denoise**. **Adaptive Sobol** can trace an extra direction when a valid denoiser history indicates high uncertainty. **Denoise** enables motion-aware temporal reconstruction and adaptive spatial filtering. **Second Denoiser** adds another filtering stage. The final half-resolution signal uses depth-aware bilateral upsampling.

The pass captures opaque color and sky before transparents and post-processing in one full-resolution RGBA16F texture. RGB stores pre-exposed radiance and alpha stores linear eye depth. The next frame separates surfaces and sky during downsampling and reprojection. The HSV value limit of 10 scales all channels together. **Recover Surface History** can search neighboring texels after a depth mismatch. **Skip Occluded Cells** can advance past a fully covered depth region. Both options default to off and apply only to paired HDR input.

Look for `SSGI Capture Opaque And Sky HDR` in Render Graph Viewer. This path requires linear HDR, a perspective skybox camera, fixed resolution, a single-sample 2D target, no camera stack and RGBA16F storage support. Other supported cameras use raw color history. Raw depth remains available for temporal validation on both paths. Newly visible regions and invalid samples use the configured **Ray Miss** fallback. With probe volumes enabled, active APV data can take precedence for nonzero fallback modes. **Debug Output** displays the resolved signal without feeding the visualization into history.

## Screen-space reflections

The following shaders opt in by default.

| Shader under TsukuyomiRP | Smoothness source |
| --- | --- |
| Lit/PBR | Forward roughness from the PBR mask |
| Lit/SpecularPBR | Specular material roughness |
| OpenPBR/High and OpenPBR/Balanced | Base surface roughness |
| Toon/EnvironmentCommon | Environment material roughness |

Use the material's **Screen Space Reflections** toggle. At runtime set `_ScreenSpaceReflections` to 0 and enable the local `_SCREENSPACEREFLECTIONS_OFF` keyword together to opt out. Set it back to 1 and disable the keyword to opt in. Preserve the local variants used by your content in a build.

- The DepthNormals pass packs world normals with `PackNormalWSToTexture`. With `_WRITE_SMOOTHNESS` it writes the matching forward smoothness to alpha. Opting out writes zero. The switch is independent of the environment reflection control.
- A valid, assigned planar reflection takes priority. The regular path passes normalized screen UVs to URP for SSR confidence, probe and sky fallback. Toon keeps its authored environment map when neither provider applies. With **After Opaque**, URP composites later in screen space. Earlier material draws cannot sample the result of that later pass.
- Existing custom inputs can continue including the shared depth pass. Define `TSUKUYOMI_DEPTH_NORMALS_SMOOTHNESS` only when supplying the corresponding mask or roughness helpers. Match the package's vertex and fragment variants for `_WRITE_SMOOTHNESS`, normal mapping, alpha clipping and instancing. Keep external OpenPBR environment callbacks intact.

## Ambient occlusion

| Native path for this camera | Tsukuyomi GTAO node |
| --- | --- |
| No native AO pass | Runs the existing algorithm when enabled and eligible |
| SSAO or GTAO before opaques | Skips custom AO. An optional gradient can style the native texture |
| AO after opaques | Skips both custom AO and material styling |
| Unconfirmed order | Skips competing AO and reports the ordering problem in the Editor |

To enable tinting, enable the GTAO profile node, supply a gradient ramp, raise gradient intensity and enable `ApplyGradientToNativeAO` (off by default). Native direct light strength controls the direct portion through `_AmbientOcclusionParam.w`. The styling pass requires a valid native AO texture. It publishes the gradient before opaque shading and clears it afterwards. Only the custom AO path owns its AO texture, keyword and light weights. A skipped path requests no depth pyramid of its own.

## Fixed exposure and compositing

Enable the project's **Use Exposure** setting and add a **Fixed** exposure Volume override. Test EV 0, +2, −2 and 0 at a fixed view. A pre-tonemap linear HDR sample should scale by 1, 0.25, 4 and 1. Compare the displayed result separately because the tone curve changes it.

Compute lighting in linear space. Convert planar samples back from the reflected camera's exposure once. URP handles its own SSR conversion. Apply pre-exposure to volume light radiance before adding it to the already exposed camera color. Leave transmittance, normals, masks and motion vectors unchanged. See [native upscaling](NativeUpscaling.md) for temporal state and resets.

| Camera and Volume | Profile behavior |
| --- | --- |
| URP tonemapping set to None | Enabled custom GT or ACES Simple can run |
| AgX, ACES or Neutral active | Skip only the custom tone effect |
| Native Bloom composite active | Skip custom Bloom. A screen-space lens flare can cause this even at zero Bloom intensity in 17.7 |
| Eligible Diffusion | Keep Diffusion independently of the two decisions above |
| No custom effect remains | Omit the custom composite and its color input |

Look for the native LUT and Uber Post events. An active Diffusion pass can legitimately produce a custom composite alongside Uber Post. Count each effect by producer. Multiple blur passes in one AO or Bloom chain belong to the same producer.

## Boundaries

The validation project compares slope-scale bias, light falloff, fog, dynamic shader branches, GPU Resident Drawer and GPU occlusion culling. It makes no project-wide changes to these defaults. The tested URP assembly did not expose native volumetric fog. Custom Volume Light remains available. GI source selection, baking, production shadow bias tuning and Player validation are separate work.
