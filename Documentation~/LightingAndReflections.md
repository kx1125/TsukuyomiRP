# Volume Light and Planar Reflection

These instructions apply to the Unity 6.7 development branch. Use the Tsukuyomi Renderer Feature on a URP Renderer and assign a pipeline profile. Save and apply the profile after adding or enabling nodes.

## Volume Light

Enable **Post Processing** on the camera and **Volume Light** in the profile. The Volume override takes precedence for each overridden field. For a starting point use a distance of 64, density 0.2, attenuation distance 128, 128 steps and two blur iterations.

* **Main light** controls directional scattering. The material selects unshadowed, single-map or cascaded sampling from the camera's actual shadow atlas. A screen shadow value at a visible surface cannot describe occlusion along the entire ray. The scattering pass leaves the camera's shadow keywords alone.
* **Additional lights** requires both the contribution switch and a `TsukuyomiVolumetricAdditionalLight` on each participating light. Adjust scattering, anisotropy and radius there. A radius of zero disables softening. Point and spot lights use their URP indices and shadow slices. Lights with no component still occupy their normal slots. Additional directional lights and cookies have shader paths but need separate visual qualification.
* **Probe volumes** requires a positive weight, an APV-enabled URP asset and loaded cells. The fullscreen draw uses the camera's probe state. Light probe settings on an individual renderer do not control it.
* **Extinction** still applies when every source of scattering is off. In a uniform medium with early termination disabled, transmittance is `exp(-density * length / attenuationDistance)`. The integration starts on the near plane and ends at the nearer of the depth surface and the distance limit. Ground height only clips the medium when Ground is enabled. Coincident base and maximum heights give a step. The threshold stops further work without increasing the remaining transmission.

At event 547 the graph downsamples depth into alternating near and far samples, integrates into linear half-resolution RGBA16F, blurs only RGB and composites into a new camera-color target. Odd dimensions round up. A blur count of B produces 3 + 2B raster draws. Alpha in the fog texture stores transmission. Camera alpha passes through unchanged. New scattering receives pre-exposure exactly once. The bridge handles the persistent target of a non-final camera in a stack.

Check the camera's color and depth inputs if the effect is missing. Backbuffer reads, unresolvable multisampling and unsupported formats skip the pass. The D3D12 packed HDR target uses a one-to-one load. The validated path uses 2D textures.

## Planar Reflection

Enable **Planar Reflection** and add `TsukuyomiPlanarReflectionPlane` to a renderer with a supported material. Start at a texture scale of 0.5. Auto detection uses the thinnest local bounds axis after scaling. Set the plane transform or offset for an off-center pivot. Manual mode uses local Y. Increase the clip offset carefully if geometry crosses the mirror.

One eligible plane wins per Base camera. Higher priority wins, with the most recently registered plane winning a tie. The camera mask and bounds select the automatic receiver. The content mask determines what is reflected independently. A zero content mask keeps the sky. Preview, reflection and overlay cameras do not produce new mirrors.

The renderer feature chooses receiver slots before culling. A private transient material enables the planar keyword on the selected slots. Source assets and property blocks stay intact. A manually enabled keyword remains under the material owner's control. EndCamera restores only slots that still contain the installed copy. Unused copies retire after the rendering context. Authoring tools should edit the original material outside camera rendering.

The mirror renders once after world shadow maps and before screen-space prepasses. It has its own culling results, sky view, oblique projection and mipmapped color. A separate URP camera restore node runs before opaque drawing. The reflected view retains the main world shadow and baked lighting. Additional lights are suppressed inside the mirror because the main camera's clustered grid and light index map belong to a different view. The mirror has no recursive reflection, independent shadow cascade or second volumetric pass.

PBR, SpecularPBR, OpenPBR, Toon and Water can opt into the planar texture. If the texture is invalid, ordinary materials keep the URP reflection path. Toon keeps its authored environment when no provider is present. Water uses distorted, clamped UVs and mixes refraction and reflection in lighting space. The three texture names, valid bit and texel size are cleared after transparents.

## Validation and limits

The PackageDev lab uses Windows Editor, D3D12 and Forward+. Run `Assets/TsukuyomiValidation/Phase4/Lighting/Tools~/Validate.ps1` with `-Action Validate` for the current checks, `Benchmark` for standalone timings and `ConstantBuffer` for the alternate global upload path. Use a fresh run identifier for each command. Close the Frame Debugger and Render Graph Viewer before timing. XR, Player, full material look development and concurrent mirrors remain outside this qualification.

## Reproducing the Unity 6.7 baseline

Use the PackageDev Phase42 fixtures in a separate D3D12 Editor with multithreaded rendering. Run **Tools → Tsukuyomi Phase 4.2 → Prepare** and the Phase42 EditMode tests. Select the Phase42.Bench PlayMode tests separately with the Frame Debugger closed. Tests, temporary profiles, floating point images and timings belong to the validation project.

The observations below describe the starting revision `b27a916`, before the fixes. Replay the corresponding validation archive against that revision.

* **LightingTests.SingleLights** renders a black background with surface renderers hidden. Keep the medium fixed, switch the red Point and green Spot components independently and read the filtered half-resolution fog. The baseline mean RGB stayed zero for both lights, separately and together. Mean transmittance was 0.14814 throughout.
* **LightingTests.SharedReceiver** shares a material between the floor, tilted mirror and an ordinary object. The ordinary object initially inherited the planar keyword. Disabling the higher-priority mirror then cleared it on the floor too. A blue marker on a layer excluded by the main camera remained visible in the reflected view when its content mask included that layer.
* **LightingTests.CascadeSweep** records depth and scattering at 641 × 359 without shadows and with one, two and four cascades. The old shader forced the cascaded branch for every case.
* **EvidenceTests.DrawAndDispatchEvents** compares an empty profile, disabled nodes, fog, mirror and both. At 1920 × 1080 the Editor Frame Debugger reported 68, 68, 76, 78 and 86 draw or batch events respectively. The original two blur iterations required eight fullscreen draws. Event counts depend on the scene and renderer.
* The existing OcclusionSwitch and MotionResetAndExposure tests are compatibility controls. Their results do not establish pixel-level correctness for every GTAO edge or SSGI fallback.
