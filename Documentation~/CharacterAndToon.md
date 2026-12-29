# Character and toon materials

Use the Unity 6.7 development package with URP Forward or Forward+. Shader names, material property names and texture packing remain stable. No material conversion or global keyword is required.

## CharacterStandard and EnvironmentCommon

Both use the opaque material controls. RMOE stores roughness, metallic, occlusion and the emission mask in RGBA. The default property drawers retain the style controls. The inspector synchronizes the normal, clipping, emission and lighting switches and the opaque or cutout queue offset. Explicit queues outside those two ranges stay untouched. Alpha clip uses base texture alpha times tint alpha. Set the same cull mode for the surface and motion vectors. Existing outline settings still require the outline drawing path.

EnvironmentCommon applies the light colour, falloff and shadows to each direct light. Width zero means a hard threshold. Turn off Specular Highlights to suppress the direct lobe even when Specular Remap is enabled. Rim contrast needs a camera depth texture available before opaque shading. With no valid surface depth, screen-space contrast contributes zero. With no reflection provider, assign a lat-long Environment Map. The existing SSR or planar path can replace that input when active. Environment Reflections disables the indirect specular term when unchecked. CharacterStandard shares its material input with Lit/PBR and has no separate SSR toggle.

### EnvironmentCommon rendering paths

EnvironmentCommon and OpenPBR share vertex setup, lighting inputs, GI initialization, fog and output packing in [ForwardCommon.hlsl](../Shaders/Materials/Shared/Passes/ForwardCommon.hlsl). The extra pair of curvature UVs belongs to EnvironmentCommon. `TsukuyomiToonURP.hlsl` handles camera and light integration. `TsukuyomiToonLighting.hlsl` evaluates the stylized response. External includes can continue to use `TsukuyomiLightingToon.hlsl`.

The `ForwardLit` and `DepthNormals` passes use the `UniversalForwardOnly` and `DepthNormalsOnly` LightMode tags. Custom renderer lists should include these tags. Deferred and Deferred+ draw the surface through the opaque forward fallback. Per-vertex additional lights contribute diffuse irradiance, including diffuse history when enabled. Directional highlights and rims require per-pixel lights.

Screen-space occlusion attenuates direct diffuse and specular lighting according to the direct lighting strength. Curvature, depth rim and Fresnel accents keep their separate shadow visibility. The depth rim reuses one center depth check per fragment and samples the offset separately for each eligible light.

### EnvironmentCommon controls

* **Burley Rough Diffuse** enables `_DISNEY_DIFFUSE_BURLEY`. It is off by default so existing Toon materials retain their colour bands. With the switch on, **Rough Diffuse Strength** interpolates from the original band at 0 to the Burley response at 1. The response uses the surface roughness and viewing and lighting angles. It affects the main and additional lights and the direct diffuse history. Specular, rim, emission and indirect light keep their own controls.
* **Normal Map** tiling and offset are relative to the albedo UV. The identity transform keeps the maps aligned. Forward and DepthNormals use the same transform. The curvature map keeps its own UV channel and transform.
* **Emission Color** enables `_EMISSION` when any RGB channel is positive. Forward and Meta multiply the emission by the RMOE alpha mask while enabled. The material inspector synchronizes this keyword for both opaque and transparent materials.
* **Queue Offset** accepts offsets from −50 to +50 on managed queues. A transparent material with a custom queue outside 2950–3050 retains its explicit order.

When changing materials from a script, set `_UseBurleyDiffuse` and the matching `_DISNEY_DIFFUSE_BURLEY` keyword together. Set `_EMISSION` on the material when driving emission through a property block. Include the enabled shader variants in the build for runtime switching.

## Face

Use CharacterFace with a left/right mirrored SDF light map. Keep masks in linear space. The SDF mask stores rim weight in R, ordinary skin in G and the rim scale blend in B. A is reserved. The light map uses the RG average for the threshold, B for the stylized normal and A in the additional-light response. Use the expression atlas as a colour texture with alpha. Tiles 0–3 run left to right from the bottom row. Their alpha multiplies Emotion Blend. Keep padding inside the painted tiles. The sampler clamps to half a texel inside each tile at mip zero.

Supply the head **world-to-local** matrix after animation. A missing, singular or non-finite transform falls back to the renderer. For a shared face material, write each renderer separately. This example reserves only `_AnchorTRS`. If the renderer already uses per-material blocks, use the indexed Get/Set overloads consistently on the face slot. Property blocks can affect SRP batching.

```csharp
using UnityEngine;

public sealed class FaceAnchor : MonoBehaviour
{
    public Renderer face;
    public Transform head;
    MaterialPropertyBlock block;
    static readonly int Anchor = Shader.PropertyToID("_AnchorTRS");

    void Apply(Matrix4x4 value)
    {
        if (!face) return;
        block ??= new MaterialPropertyBlock();
        face.GetPropertyBlock(block);
        block.SetMatrix(Anchor, value);
        face.SetPropertyBlock(block);
    }

    void LateUpdate() => Apply(head ? head.worldToLocalMatrix : Matrix4x4.zero);
    void OnDisable() => Apply(Matrix4x4.zero);
}
```

## Hair

Supply a linear RGBA texture with alpha preserved, imported as Default. RG encodes the diffuse tangent-space normal XY and BA independently encodes the specular XY. Neutral is 0.5 in all four channels. DepthNormals follows the diffuse pair. Base alpha controls the mix of the two tints. Stroke R offsets the anisotropic highlight. The optional Line Map uses its red channel. The secondary colour and range control the second highlight. DITHER remains reserved. Hair remains opaque. The FSR3 mask pass does not enable an upscaler.

## Migrating existing looks

- Recheck hair that used a coloured shadow to lift an out-of-range point or spot light. Distance attenuation now affects both lobes and the tinted shadow.
- Check the face and hair rendering layers if a fill light disappears. Both shaders respect the light-layer mask and light cookies. A renderer property block must be updated after the head animation.
- Compare environment colours with a single white light before revisiting multiple coloured lights. Zero-intensity lights and black cookies no longer contribute direct toon shading.
- Check the manual Reactive and Composition masks independently of motion vectors. The four character and environment materials with a mask pass use base alpha times tint alpha, apply their separate scales, cap Reactive at 0.9 and combine overlapping draws by maximum.

## Skin

Select Skin on SpecularPBR, include the object's GameObject layer in SssSkin and enable the node on the renderer profile. The full-size visibility mask requires camera depth and normals. The lighting buffer uses full, half or quarter size per axis for High, Medium or Low. Low-resolution reconstruction rejects taps outside the visible skin layer. A failed match uses the original diffuse response. Specular and emission stay sharp. Transmission is a separate material option and can be measured with diffusion iterations at zero.

Zero radius or zero scattering iterations keeps direct skin lighting. With no usable node, mask, inputs or required shader, the surface keeps its regular lighting. Light transport is screen-space. Off-screen samples, coplanar layers and subpixel features have limited separation. The scattering radius follows the camera projection and lighting-buffer size. Check older looks in orthographic and non-square views. Start with High, rotation off, then compare the lower resolutions on thin silhouettes before changing a project preset. Random rotation uses the assigned noise texture or creates a default only when needed. Set the intensity to zero to disable rotation.
