# Volume Light and Planar Reflection

## Reproducing the Unity 6.7 baseline

Use the PackageDev Phase42 fixtures in a separate D3D12 Editor with multithreaded rendering. Run **Tools → Tsukuyomi Phase 4.2 → Prepare** and the Phase42 EditMode tests. Select the Phase42.Bench PlayMode tests separately with the Frame Debugger closed. Tests, temporary profiles, floating point images and timings belong to the validation project.

The observations below describe the starting revision `b27a916`, before the fixes. Replay the corresponding validation archive against that revision.

* **LightingTests.SingleLights** renders a black background with surface renderers hidden. Keep the medium fixed, switch the red Point and green Spot components independently and read the filtered half-resolution fog. The baseline mean RGB stayed zero for both lights, separately and together. Mean transmittance was 0.14814 throughout.
* **LightingTests.SharedReceiver** shares a material between the floor, tilted mirror and an ordinary object. The ordinary object initially inherited the planar keyword. Disabling the higher-priority mirror then cleared it on the floor too. A blue marker on a layer excluded by the main camera remained visible in the reflected view when its content mask included that layer.
* **LightingTests.CascadeSweep** records depth and scattering at 641 × 359 without shadows and with one, two and four cascades. The old shader forced the cascaded branch for every case.
* **EvidenceTests.DrawAndDispatchEvents** compares an empty profile, disabled nodes, fog, mirror and both. At 1920 × 1080 the Editor Frame Debugger reported 68, 68, 76, 78 and 86 draw or batch events respectively. The original two blur iterations required eight fullscreen draws. Event counts depend on the scene and renderer.
* The existing OcclusionSwitch and MotionResetAndExposure tests are compatibility controls. Their results do not establish pixel-level correctness for every GTAO edge or SSGI fallback.
