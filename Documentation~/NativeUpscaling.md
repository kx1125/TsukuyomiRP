# 原生超分开发说明

`main` 分支支持 Unity 6.7 及以上版本。本指南以主包 `0.4.0` 为例。在 Unity Package Manager 中使用以下 Git URL 安装。请保留标签中的 `6.7/` 前缀，单独的 `v0.4.0` 指向旧系列。

```text
https://github.com/kx1125/TsukuyomiRP.git#6.7/v0.4.0
```

验证环境为 Unity 6000.7.0f1、URP 和 Core RP 17.7.0。使用更高版本的编辑器时，请选用与其匹配的 URP 和 Core RP。仍使用 Unity 6.7 之前版本的项目应保留兼容的包标签。迁移到当前系列时，请重新创建 URP 资产和超分选项。

主包不引用 Neural Rendering 和 UnityRHI 程序集。主包已忽略旧宏 `ENABLE_UPSCALER_FRAMEWORK`，请从 Player Settings 中移除它。仅安装主包时，Profile 中不要保留旧的 `NeuralRenderingPass`，否则缺失的类型会阻止整个 Profile 生效。

## 项目设置

1. 在消费工程按硬件需求安装 `com.unity.modules.nvidia` 和 `com.unity.modules.amd`，均为 1.0.0。保存工作并重启 Editor 后再检查注册和设备支持。
2. 在 PC 管线资产选择 Upscaling。按 `nvidia.dlss4`、`amd.fsr4`、`amd.fsr3`、`unity.stp`、`unity.auto` 排列优先级。给允许手选的每个后端创建对应的 Options。使用 Quality，空间后端和 STP 对照比例为 2/3。增强项只手选。
3. Renderer 上保留启用的 Tsukuyomi Feature 以观测相机。时域对照使用单个 Game Camera、后处理开启、MSAA 和硬件动态分辨率关闭。测试遮罩时开启 Opaque Texture，Downsampling 设为 None。

## 游戏层

```csharp
using Tsukuyomi.Rendering;

var choices = UpscalingController.GetCapabilities();
var request = new UpscalingRequest("amd.fsr3", UpscalingQuality.Balanced);
if (!UpscalingController.TryApply(request, out var result))
    UnityEngine.Debug.LogWarning(result.Reason);

// 目标相机下一次完成录图后查询
var s = UpscalingController.GetStatus(camera);
UnityEngine.Debug.Log($"{s.Frame} {s.RequestedId} / {s.ActiveId} / {s.CameraId} {s.Input} -> {s.Output} {s.Observation} {s.Reason}");
```

在 URP 已创建后从主线程发起请求。请求影响当前画质级别的整条管线。已注册、存在实例、设备支持、具备相应选项是不同条件。拒绝时保留当前配置。渲染期间的请求会在上下文结束时处理，连续请求相同配置不会重复重建。首次覆盖会复制资产和 Options，普通后端切换调用 URP 的 SetUpscaler，切换到 Native 或离开 Native 可能重建管线。换 Quality Level 后，等待新管线创建和下一次相机录图，再检查 Pending 和 Reason。

| 用途 | 调用 |
|---|---|
| Quality、Balanced、Performance、UltraPerformance | 使用同名 UpscalingQuality。DLSS 的 Quality 和 Performance 映射为 MaximumQuality 和 MaximumPerformance |
| DLAA 或 FSR NativeAA | new UpscalingRequest(id, UpscalingQuality.NativeAA) |
| 1.2 倍超分 | new UpscalingRequest(id, mode: UpscalingMode.CustomScaling, scale: UpscalingRequest.UltraQualityScale) |
| 1 倍渲染，保留相机 AA | UpscalingRequest.Native |
| 切镜或重生 | UpscalingController.ResetHistory(camera) |
| 重置所有相机历史 | UpscalingController.ResetHistory() |
| 撤销全部覆盖 | UpscalingController.RestoreDefaults() |

状态保留最近一次相机调用的 Frame。优先级首选、管线实际激活 ID 和相机路径可能不同。Auto 可解析成 Bilinear 或 Point。质量为 null 表示没有质量档或使用自定义比例。Recorded 表示存在完整 UpscalingIO。Bypassed 表示该相机未走请求的时域录图。空间路径和缺少观测的相机可能为 Unknown。Executed 保留给具有执行回执的场景。用相机对应的 RenderGraph、GPU 回读或厂商返回码验证执行。

## 时域和曝光

在 RecordRenderGraph 内读取 `TsukuyomiTemporalData.Read(frameData)`。先于超分的节点只能观察当时已生成的资源。读取 Motion 前先声明输入及 UseTexture，检查 CanAccumulate。运动方向、定义域和尺寸以后续 UpscalingIO 为准。不要把当帧句柄保存在历史中。使用 URP 的 JitterPixels、JitterUv 及前一帧数值。矩阵采用无抖动投影，需要 GPU 投影时再根据目标转换。

HistoryContinuity 处理帧号、相机、尺寸、比例、路径、投影、位移超过 5 单位或旋转超过 45 度等失效条件。切镜和显式重置同步作用于当帧的 URP 时域数据。ResourceHub、SSGI 和描边保留各自存储，仍在渲染上下文结束后回收退休资源。预曝光历史颜色乘以 HistoryColorScale，倍率无效时重置。深度、运动、法线和遮罩保持原始数值。

使用 `ShaderLibrary/Lighting/TsukuyomiUrpLighting.hlsl` 的 TsukuyomiInitializeGI 组装 GIParams，交由 URP 处理光照贴图、SH、APV、ShadowMask、屏幕空间与透明回退。镜面环境入口见 TsukuyomiGlobalIllumination.hlsl。在线性空间累加并且只在相机写入点调用一次 TsukuyomiCameraColor 或 TsukuyomiFoggedColor。复用预曝光相机颜色参与线性光照时先乘 GetInvPreExposureMultiplier。保留 _EXPOSURE 变体。此实现对应 URP 17.7 的固定曝光路径。

## FSR3 和可选 NR

- 标准 FSR3 的 Reactive Mask 由 URP 根据 Color 生成。STP 使用 Stencil。通过设备实例查询 mask 能力。
- 增强项选择 `tsukuyomi.fsr3.enhanced`，配置 EnhancedFsr3Options 和 Profile 的 FSR3 Input Masks。URP 按需先复制不含描边的 `_CameraOpaqueTexture` 供折射使用。物体描边、场景描边和扫描合成完成后，增强节点另取透明前的颜色供自动遮罩使用。透明绘制后用 TsukuyomiFsr3Mask LightMode 输出两张 R8 纹理。材质参数为 _Fsr3ReactiveScale 和 _Fsr3CompositionScale。IRenderMaskViewProvider 可为独立图层提供视图和投影。计算节点合并手工值和颜色差分，单次 AMD 调度绑定 reactiveMask 与 transparencyMask。缺失节点或不支持的多视图走标准 FSR3，查看相机状态的 Reason。
- 场景描边使用当前相机的输入尺寸、去抖投影与运动向量。首帧和历史重置帧只初始化覆盖率。普通 TAA 也可累积。无有效时域输入时用空间边缘，不为描边强制选择超分后端。详见[场景描边](SceneEffects.md#persistent-scene-outline)。
- [NR 扩展](../Extensions~/tsukuyomi.render-pipelines.neural-rendering/README.md) 需要 Windows D3D12、原生 DLSS、SDR 单视图和兼容设备。单独从扩展 package.json 安装。先让 Unity 的 NVIDIA 模块建立原生 DLSS，再启用扩展节点和 Volume。不要预加载旧 UnityRHI。使用扩展的独立示例 Profile，不要把扩展类型写回主包示例。核对设备、分辨率、格式、NGX 创建和执行结果。
- `Legacy~/` 仅保存尚未验证等价的旧实现及依赖。未通过画面、设备或性能验收的能力不得据此承诺兼容。完整实验记录位于 PackageDev 的 Docs/TsukuyomiRP-Unity-6.7-Phase2-Upscaling.md。
