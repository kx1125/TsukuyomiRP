# Character and toon materials

Use the Unity 6.7 development package with URP Forward or Forward+. Existing shader names, material property names, pass tags and texture packing are retained. No material conversion or global keyword is required.

## CharacterNPR

Choose **TsukuyomiRP/Lit/Character/CharacterNPR** for a character with several materials that need different combinations of toon shading, face shadows, iris parallax, anisotropic highlights and fabric sheen. Each material controls its own features. Existing CharacterStandard, CharacterFace and CharacterHair materials keep their current shaders.

1. Import **Character NPR Materials** in Package Manager or create a material with the shader. The nine sample materials contain settings only. Supply your own textures.
2. Assign the base map as sRGB. Use UV0, vertex normals and tangents. Set the base map tiling and offset for the shared UVs. Import packed data, masks and signed distance fields as linear textures.
3. For a Unity normal map, choose **UnityNormal**. For packed texture data, choose **LinearRG**, **AG** or **SplitRG_BA**. The split layout uses RG for diffuse and BA for specular normals. Adjust both normal strengths as needed.
4. Select the channels for metal, specular, occlusion and smoothness. For RMOE, select G for metallic, B for occlusion and R for smoothness, then enable **Invert Smoothness** and set **Specular Mask Weight** to zero. Use A for packed emission. Increase **Mask Weight** to apply the data.
5. To reuse settings across materials, select a **Source Material** using CharacterNPR and click **Copy Settings and Keep Textures**. This copies numeric and colour values, including the surface mode, while retaining the destination texture assignments and base map transform. Undo restores the previous values.

### Face orientation

Set **Face SDF Weight** to zero for meshes without a face distance field. For a rigid face, set **Local Forward** and **Local Right**. For a skinned face, add **Character Head Axes**, assign the head bone and face renderers, then align the local forward and up axes. The component updates a renderer-level property block so two characters can share a material while looking in different directions. A per-material property block takes precedence. If a project uses per-slot overrides, supply the head axes in those blocks too.

### Rendering and validation

Opaque and cutout materials support an optional inverted-hull contour, shadow casting, depth and depth normals. Alpha, multiply and additive surfaces skip those passes. After changing `_Surface` or `_SortingOffset` in a script, call `Tsukuyomi.Rendering.CharacterNPR.CharacterSurface.Apply(material)` to synchronize the render queue and blend and depth states.

In Forward or Forward+, test a sample with a directional light and a moving point light. Switch between cutout and alpha and check depth and shadow casting. To check the optional face binding, rotate one head and confirm that another renderer using the same material keeps its own face direction. The shader uses real-time lighting and ambient spherical harmonics. It has no dedicated object motion-vector or lightmap baking pass.

## CharacterStandard and EnvironmentCommon

Both use the opaque material controls. RMOE stores roughness, metallic, occlusion and the emission mask in RGBA. The default property drawers retain the style controls. The inspector synchronizes the normal, clipping, emission and lighting switches and the opaque or cutout queue offset. Explicit queues outside those two ranges stay untouched. Alpha clip uses base texture alpha times tint alpha. Set the same cull mode for the surface and motion vectors. Existing outline settings still require the outline drawing path.

EnvironmentCommon applies the light colour, falloff and shadows to each direct light. Width zero means a hard threshold. Turn off Specular Highlights to suppress the direct lobe even when Specular Remap is enabled. Rim contrast needs a camera depth texture available before opaque shading. With no valid surface depth, screen-space contrast contributes zero. With no reflection provider, assign a lat-long Environment Map. The existing SSR or planar path can replace that input when active. Environment Reflections disables the indirect specular term when unchecked. CharacterStandard shares its material input with Lit/PBR and has no separate SSR toggle.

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
