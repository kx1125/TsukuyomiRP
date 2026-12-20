# Post-processing in the Unity 6.7 package

Add Bloom, Diffusion and Tonemapping to **BeforePostProcess** in the Tsukuyomi Profile. Each type is a singleton. Turn on post-processing for the camera. Preview cameras skip these effects. Within a camera stack each invocation has its own settings.

## Control and order

- Start with the node values. A Volume parameter replaces its corresponding value only when its override is active in the current camera stack. Unity applies the Volume weight. To fade an effect, animate its intensity. Enable switches and tone modes are discrete. A disabled or absent node stays disabled.
- The three nodes share one final draw. Bloom and Diffusion build independent textures from the same scene color after transparent objects and the two scan glitch passes. The final draw combines them in the order of the remaining nodes in the Profile. For example, placing Bloom after Tonemapping can add values above one. Moving it ahead compresses the glow with the scene.
- With Enhanced FSR3, opaque capture stays before transparents. The manual masks precede the custom composite. Temporal upscaling receives the custom composite, while native Bloom and the URP color grade come later. Early custom tone curves can reduce highlights used by reconstruction.
- [Native rendering](NativeRendering.md) describes the ownership rules. A native tone mode, including AgX, replaces the custom curve. Active URP Bloom also replaces custom Bloom. Screen-space lens flares can cause this even when native Bloom intensity is zero. Diffusion remains independent. Camera post-processing does not stop the [scene effects](SceneEffects.md) playback APIs.

## Tuning

Bloom compresses luminance, subtracts the threshold per channel, then applies prefilter scale and tint. Tint alpha sets the amount of tint. The four weights multiply the initial blur and three progressively smaller mip results without normalization. With package kernels, zero weights skip the corresponding blur where possible. A deeper nonzero mip still needs intermediate downsampling. Zero intensity, zero prefilter scale or all-zero package weights remove Bloom.

Diffusion raises only components below the blurred color. Highlight Limit acts on each initial sample above 75% of the limit. Radius is measured at 1080 input lines. Below one, the minimum blur fades by multiplying the intensity by the radius. Either value at zero removes the effect.

Tone modes are None, Neutral, ACES, ACES Simple and Gran Turismo. GT uses the six existing shape parameters. Invalid modes disable the custom curve. Colors arrive in the camera's current exposure space. Threshold and Highlight Limit operate there. The composite preserves the source alpha where the target format supports it. Final URP alpha output is a separate setting.

## Custom Uber materials

Preload the pipeline resources. A material template takes priority over the shader. The service clones the template and manages only its own local effect keywords. Rebuild the session when changing properties on the same template. Keep the package shader available in the build for ordered fallback and the legacy Diffusion prefilter.

Pass 0 is the composite. Passes 1 through 7 are the Bloom prefilter, downsample, pre-blur, three mip blurs and combine. Keep these indices in custom shaders. Diffusion resolves **Diffusion Downsample**, **Diffusion Upsample** and **Diffusion Prefilter** by name. Missing blur passes skip Diffusion. A missing prefilter alone can use the package prefilter.

Expose and honor `_TsukuyomiPostOrder` to support reordered composites. Its first three entries use 1 for Bloom, 2 for Diffusion, 3 for tone and zero for unused slots. Older shaders can keep their own composite for ascending subsets. Other orders use the package composite. When a required composite is unavailable the pipeline preserves the incoming camera color. Check preloaded resources and Player shader stripping if an Editor-only fallback is missing in a build.
