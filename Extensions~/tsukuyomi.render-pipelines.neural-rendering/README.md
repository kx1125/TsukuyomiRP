# Tsukuyomi Neural Rendering

This optional package adds a display-resolution **DLSS Neural Rendering** pass after native DLSS and post-processing. Extension `0.1.0-preview.1` requires Unity 6.7 or later, Windows D3D12 and a Unity 6.7-compatible build of TsukuyomiRP `0.1.0` or later. The current core tag is `v0.4.0`.

## Install and verify

1. Install the [TsukuyomiRP core package](../../README.md#install) and `com.unity.modules.nvidia` version `1.0.0`. Restart Unity and verify that native DLSS 4 runs on the target camera.
2. In a Git LFS checkout of the same tag, install this directory's `package.json` from disk as a separate package. Use Windows, D3D12 and an SDR camera with a single view.
3. Import the extension's **Neural Rendering** sample profile or add its **DLSS Neural Rendering** node to the **AfterPostProcess** stage. The Volume defaults to off. Enable it only on supported devices.
4. Inspect `NeuralRenderingRuntime.DeviceReason()`, `Reason` and `Submissions`. Confirm NGX evaluation and image output separately. A submission only indicates command recording.

The Editor provides Super Resolution. The extension loads UnityRHI ABI 10, D3D12HeapHook and NGX NR on demand. Leave preloading disabled. Review the [third-party notices](ThirdParty/UnityRHI/ThirdPartyNotices.md) before distributing any binaries.

The RTX 4090 Editor test recorded successful NGX evaluations at 1080p and 4K. The 4K run had high frame times. Validate performance and individual visual controls on your own hardware before deployment.
