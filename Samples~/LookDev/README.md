# TsukuyomiRP LookDev Sample

This subway look-development scene demonstrates TsukuyomiRP lighting, shadows, ambient occlusion, bloom, tonemapping, volumetric lighting, and planar reflection support.

The LookDev sample supports Unity 6.7 and later. It ships with core package `0.4.0` under Git tag `6.7/v0.4.0`. The optional Neural Rendering extension supplies its own sample profile. LookDev runs without it. Keep Git LFS installed so the sample meshes and textures are available.

## Setup

1. Import the **LookDev** sample from the TsukuyomiRP package details in Package Manager.
2. In the setup prompt, select **Apply and Open**.

The setup assigns `Settings/SampleScene_Asset.asset` to Graphics Settings and the active Quality level, validates the APV Baking Set against the imported Scene GUID, and then opens `LookDev.unity`.

If the prompt was dismissed, run **Tools > Tsukuyomi RP > Samples > Setup LookDev Sample**.

`SampleScene_Asset.asset` references the included `SampleScene_Renderer.asset`, which contains the Tsukuyomi renderer feature and its pipeline profile. Restore your project's previous render pipeline asset after evaluating the sample if needed.
