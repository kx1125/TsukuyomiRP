# Tsukuyomi Neural Rendering

Install this folder as a separate local UPM package alongside the matching unity-6.7 core checkout. Add the DLSS Neural Rendering node after post-processing and enable its Volume component only on supported devices. The Volume defaults to off. Inspect NeuralRenderingRuntime.DeviceReason(), Reason and Submissions. A submission is only a command recording. Confirm NGX evaluation and image output separately.

The extension loads UnityRHI ABI 10, D3D12HeapHook and NGX NR on demand. The editor supplies Super Resolution. See ThirdParty/UnityRHI/ThirdPartyNotices.md for license and redistribution conditions. Keep the binary inventory with any local validation build. This extension is experimental and has no release approval.
