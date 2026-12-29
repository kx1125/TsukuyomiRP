# Tsukuyomi Profile Pass 开发指南

`main` 分支支持 Unity 6.7 及以上版本。请使用与编辑器匹配的 URP 和 Core RP，具体验证环境见[版本兼容性说明](../README.md#compatibility)。

请保持旧超分宏关闭。相机状态、曝光和遮罩的使用方式见[原生超分开发说明](NativeUpscaling.md)。

第一人称视图、RenderObject 自定义剔除和 Shuriken 贴花设置见[第一人称视图与粒子贴花](FirstPersonAndDecals.md)。

## 配置和使用

`TsukuyomiFeature` 只负责配置同步、相机准备、运行时生命周期和计划入队。所有效果来自 `TsukuyomiPipelineProfile.Passes`；Profile 只保存节点配置和布局，没有效果专用字段或固定装配路径。

新建 Profile 默认没有效果。在 Inspector 打开 Graph Editor，双击渲染阶段，在菜单中添加 Pass，然后点击 **Save & Apply**。Profile Inspector 按插入节点分组。展开分组后，拖动 Pass 左侧的手柄即可调整组内顺序，也可以展开单个 Pass 编辑参数或切换 Enabled。

Graph Editor 的阶段详情用编号和从上到下的连线表示同一组顺序。上下移动节点会更新编号和连线，点击 **Save & Apply** 将新顺序写回 Profile。实际调度先满足渲染事件和依赖，再采用组内顺序。可以在节点的 **Compiled passes and dependencies** 下查看运行时拆分出的 Pass 及其依赖。

Graph Editor 编辑的是草稿。修改 Inspector 后，未编辑的图会自动刷新。若图中有未应用的编辑，窗口会保留草稿并提示 **Reload**。撤销、重做和重新打开时，编辑器通过 NodeId 关联参数。复制 Pass 会生成新的 NodeId。缺失 Pass 类型时请先恢复程序集，以保留序列化数据。

选中节点后可直接编辑参数及 Enabled。点击 **Save & Apply** 会提交当前输入框的值并将草稿写入 Profile，Inspector 随后显示新配置。仅展开参数面板不会标记配置修改。

**Enabled 是装配总开关。** 未添加或关闭节点不会创建其运行时，也不会参与依赖请求。Volume 和静态相机 API 只能控制已启用节点。参数顺序为节点默认值、有效 Volume override、显式相机覆盖。运行时修改节点参数后调用 `profile.NotifyChanged()`；总开关也可用 `profile.SetNodeEnabled(id, enabled)`。

## 最小 Pass

Pass放在自己的目录或独立程序集，引用 `Tsukuyomi.Rendering`、Core RP 和 URP Runtime。不要向 Feature、Profile、Bridge、中央资源类或统一 Inspector 添加具体效果分支。

```csharp
using System;
using Tsukuyomi.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

[Serializable, InjectionPoint(InjectionPoint.BeforePostProcess)]
public sealed class MyPass : PostPass
{
    public Shader Shader;
    [Range(0, 1)] public float Intensity = 1;
    [NonSerialized] private Material _material;
    [NonSerialized] private float _intensity;
    public override string Name => "My Pass";
    public MyPass() => InjectionPoint = InjectionPoint.BeforePostProcess;

    public override void Initialize()
    {
        if (Shader) _material = CoreUtils.CreateEngineMaterial(Shader);
    }
    public override void PrepareRecording(in PassCameraContext context, ref RenderingData data)
    {
        _intensity = Mathf.Clamp01(Intensity);
        // 在这里继续解析 context.Volumes 和显式相机覆盖。
    }
    public override bool IsActive(in FrameContext frame)
        => Enabled && _material && _intensity > 0;

    private sealed class Data
    {
        public Material Material;
        public TextureHandle Source;
        public float Intensity;
    }
    public override void Render(in PostPassContext context, TextureHandle source, TextureHandle destination)
    {
        var data = context.GetOrCreateData<Data>();
        data.Material = _material;
        data.Source = source;
        data.Intensity = _intensity;
        context.SetRenderFunc(data, static (snapshot, ctx) =>
        {
            snapshot.Material.SetFloat("_Intensity", snapshot.Intensity);
            Blitter.BlitTexture(ctx.cmd, snapshot.Source, new Vector4(1, 1, 0, 0), snapshot.Material, 0);
        });
    }
    public override void Deactivate(Camera camera) => _intensity = 0;
    public override void Dispose()
    {
        CoreUtils.Destroy(_material);
        _material = null;
    }
}
```

普通效果只需这一个类和自己的 Shader。`RasterPass`、`ComputePass`、`UnsafePass`、`PostPass`、`GraphFeaturePass` 都继承同一个 `PrepareRecording` 接口。基类默认创建当前 Pass 的运行时，并按节点阶段加入计划，不需要额外 Definition 或 Runtime 文件。

Profile 中的实例是配置模板；PassSession 克隆 Profile 后才创建计划和调用生命周期。可序列化字段只保存参数与资源资产引用，材质、History、活动相机和解析结果使用非序列化运行时字段，不能写回 Profile。需要兼容既有序列化字段或拆分复杂配置时，仍可选择 `RenderPassDefinition.CreateRuntime()`；配置和实际 Pass 可以放在同一个文件里。

一个用户节点也可覆盖 `Build` 声明多个 Pass。`Build` 只声明结构，不创建 GPU 资源、不修改全局状态；编辑器也会调用它进行校验。`Initialize` 才分配资源。

原生 `ScriptableRenderPass` 也在 `Build` 中创建，不要放进 Profile Pass 的字段初始化器：其构造函数可能调用 `ShaderTagId` 等 Unity API，而 Profile 的序列化过程不能调用这些 API。此类运行时字段应标记 `NonSerialized`。

运行时无逐帧类型扫描或 JSON 克隆；结构只在 Profile 版本、开关、节点或阶段变化时重建。Editor 用 TypeCache 自动发现公开、非抽象、可序列化且有默认构造函数的 `RenderPassBase` 派生类；允许阶段由 InjectionPoint 属性声明。默认单例，只有资源按节点隔离的Pass才覆盖 `AllowMultiple => true`。

独立程序集只需引用运行时接口，自行提供 Pass、Shader 和必要的辅助服务。`PassLinkerProcessor` 自动生成保留定义及直接配置 Pass 的 link.xml，无需维护中央类型名单。

## 计划和依赖

- `plan.Add(pass, event, active, resolveStage)` 将 Raster、Compute、Unsafe、Post 或 GraphFeature Pass 接入通用 Bridge。
- `plan.AddNative(pass, event, active, resolveStage)` 接入原生 URP ScriptableRenderPass，仍遵守依赖与生命周期。
- `plan.Provides(handle, key)` 声明能力输出；`plan.Requires(handle, key, optional)` 声明输入；`plan.After(consumer, producer, optional)` 声明直接顺序。
- `plan.Service(key, factory)` 获取共享辅助运行时；Key 必须包含格式、布局、阶段等兼容条件。只在存在已启用消费者时创建，一个兼容 Key 只有一个实例。
- `plan.PrepareAfter<T>()` 声明 CPU 配置解析顺序，可使用能力接口。先调用效果的 `PrepareRecording`，再准备共享服务，然后收集所有 Pass 的资源需求，最后调用 `ResolveResources`。活动判断和录制使用最终解析结果。使用独立 Runtime 时，其 `Prepare` 先于它注册的子 Pass 的 `PrepareRecording`。
- `context.Find<T>()` 或 `context.Collect<T>(list)` 获取能力接口。用接口连接Pass，不在框架中匹配具体效果类型。

资源需求同样使用开放接口：Pass 在 `CollectResourceRequirements` 中调用 `requirements.Require(new MyRequest(...))`，辅助服务在 `ResolveResources` 中通过 `context.Requirements.GetRequests<MyRequest>()` 读取请求，并用 `SetStatus` 标记结果。`MyRequest` 是效果自己定义的结构体，合并兼容请求和支持条件由生产者处理；未解析请求会阻止对应消费者执行。框架不需要新增资源种类字段、分支或专用收集方法。

每次相机调用先同步 Profile，按准备依赖执行 `PrepareRecording`，解析当次注入点，再收集资源请求。准备阶段已确定无需工作的效果应在 `CollectResourceRequirements` 内直接返回。不要用依赖解析结果的 `IsActive` 或 `active` 回调过滤请求，否则等待 Depth Pyramid 的消费者无法申请它。生产者和消费者执行 `ResolveResources` 后，再检查最终活动状态和必需依赖。通过检查的节点才会配置输入并入队，实际句柄在 `RecordRenderGraph` 核对。

调度先满足阶段边界和依赖，再按图中顺序稳定排序。必需生产者不存在、循环依赖、静态阶段冲突、非法阶段、重复 ID 和单例冲突均阻止应用。动态资源/平台不足则跳过受影响分支。可选依赖不因生产者关闭而关闭消费者；存在且参与执行时仍满足顺序约束。

动态阶段按每次相机调用解析；阶段变化时复用已编译依赖重新排序，同阶段使用 Profile 中的顺序，不能沿用上一相机的入队顺序。阶段不变时复用排序结果，不重建计划。

恢复全局 GPU 状态必须声明为有序 RenderGraph Pass，例如主 Pass 后的 keyword 恢复。CPU 外部对象修改要在 `Deactivate` 恢复。`Deactivate` 在相机完成后也被调用，应幂等，不能释放仍被已录制工作引用的 GPU 资源。

核心框架不识别 Bloom、PCSS 或 Scene Scan 类型。共享屏幕阴影、Scene Scan 合成和后处理融合都属于效果模块。阴影之间通过 `IContactShadowProvider`、`IPerObjectShadowProvider` 和 `IPcssShadowSettingsProvider` 连接。关闭 PCSS 不会关闭 Contact Shadow 所需的基础阴影合成，也不会使 PCSS 自动启用。

第三方Pass需要内置 Depth Pyramid 时，在 Build 中调用 `DepthPyramidDependency.Require(plan, consumer)`，并在消费 Pass 的 `CollectResourceRequirements` 中声明 `RequireDepthPyramid(request)`。服务合并兼容请求，`ResolveResources` 在所有效果及服务参数解析之后处理这些请求；无需修改框架注册表。

## RenderGraph 录制

同一效果在同一注入点连续执行、只交换私有中间结果的步骤，应录成一个以效果命名的 RenderGraph Pass。Frame Debugger 中只显示一个效果阶段，展开后仍可检查各次 Dispatch 或 Draw。纯计算用一个 Compute Pass，按数据依赖顺序提交各个 kernel。私有临时纹理用 `Builder.CreateTransientTexture`，前后帧历史和其他 Pass 消费的输出要显式声明读写。例如 `Tsukuyomi Scene Outline Temporal Coverage` 在一个 Compute Pass 内依次清理、重投影和解析历史，首次写入历史只执行 Seed。

优先使用现有 `RasterPass`、`ComputePass`、`UnsafePass`、`PostPass`、`GraphFeaturePass` 封装。遇到不同注入点、独立光栅附件、跨队列同步或其他效果需要消费的输出时可以拆分，使用 `Build` 和资源声明表达边界。多个效果共用的颜色合成只录制一次。若同一效果需要连续的 Compute 和 Raster Pass，可在 Frame Debugger 抓帧时用 `RenderGraphProfilingScope` 将二者收进同一个父节点。例如常驻描边可见时，`Tsukuyomi Scene Outline` 包含时域覆盖率计算和共享颜色合成；单独播放扫描时，颜色合成仍以自己的名称显示。

需要出现在透明物体下方、又不能进入 `_CameraOpaqueTexture` 的颜色效果，应放在 `RenderPassEvent.BeforeRenderingTransparents`。当前 URP 在录制这个事件前执行 CopyColor，减一会落入 CopyColor 之前的天空盒事件区间。验证时开启 Opaque Texture，分别检查不透明纹理与最终颜色。

通过 TextureSlot/BufferSlot 声明资源读写；使用 ContextItem 或Pass自己的资源对象共享当次相机调用的数据，禁止缓存 TextureHandle 到下一帧。需要颜色采样时声明 ActiveColor 读取和 intermediate target，避免采样 backbuffer。

PostPass 使用 `context.Blit(material)` 或 `context.SetRenderFunc`，不要直接向 Builder 设置回调绕过输出有效性标记。提前返回时不能把尚未写入的目标当作后续颜色输入。

RenderGraph 延后执行。回调引用的数据必须是该录制节点拥有的快照；使用 `GetOrCreateData<T>()` 取池化数据并覆盖所有参与回调的字段，使用 static 回调避免捕获运行时的可变字段。不得让不同节点共用会在录制过程中修改绑定的材质实例。

### URP 17.7 的输入和状态恢复

| 资源 | 声明与所有权 |
| --- | --- |
| 私有临时纹理 | 在当前节点用 `CreateTransientTexture`。跨节点使用普通图内句柄，生产和消费两端分别声明访问。 |
| 命名 Texture 与 Buffer | 由 `TsukuyomiFrameResourceRegistry` 管理本次相机调用。纯读取不会分配。需要首次创建时显式写入或使用能初始化内容的 ReadWrite 操作。冲突诊断指出首个不匹配的字段、相机、双方节点与阶段。 |
| RendererList | 在本次图中创建，使用 `BindRendererList` 或 `UseRendererList`。附件、采样和全局发布各自声明，显式使用 `SetGlobalTextureAfterPass` 声明发布顺序。 |
| 内置纹理 | 在 `CollectTextureSlots` 声明必需的读槽。有回退逻辑的读取使用 `.AsOptional()` 并在录图时检查句柄。命名 Buffer 读取也要检查返回值。依赖生产者的分支用 `plan.Requires` 明确顺序。 |
| 相机颜色 | 采样 ActiveColor 需中间目标。附件加载与着色器采样是不同操作。禁止采样或替换后备缓冲。非最终相机更换颜色时保留 Bridge 的写回。 |

Depth、Normals、Motion 最早在 `AfterRenderingPrePasses` 使用。URP 会提前分配纹理，Bridge 按阶段隐藏未生产的输入。Motion 同时声明 Depth 以约束最早生成时间。Opaque 在 `BeforeRenderingTransparents` 起可读。空 Mask 可能触发 URP 发布已清空的纹理，按实际句柄判断。

逐物体阴影在设置全局阴影资源后调用 `TsukuyomiCameraBridge.Restore`。它通过既有 URP asmref 访问内部接口。恢复节点在执行阶段从目标取得翻转方向，调用 `ScriptableRenderer.SetupCameraProperties`，然后获取当前帧上传器，只推送 Base 组。不要缓存上传器。恢复前后同时核对投影、灯光和裁剪平面。调整 viewport、scissor、depth bias、纹理、Buffer 或关键字时需指定最后一个消费者和恢复位置。CPU 对象状态在幂等的 `Deactivate` 中恢复。

## 资源和生命周期

`Initialize` 每个运行时实例调用一次。`PrepareRecording` 每次相机渲染调用一次，包括同帧重复渲染，并且先于 `IsActive` 和资源需求收集；不要按帧号跳过它。这里解析参数、准备材质和 CPU 状态，不读取尚未生成的 RenderGraph 纹理句柄。原有 `Setup` 仍在录制时调用，不承担准备阶段的参数解析。

相机类型和 Camera Stack 限制也应在准备阶段落实，避免不支持的相机仍请求资源或执行恢复 Pass。内置屏幕效果及 Scene Scan 跳过 Preview；Scene View 保留支持的效果，第一人称和 SSGI 保持各自的 Game/Base 相机限制。Neural Rendering 的 FinalCameraInStackOnly 在准备阶段生效。中间相机替换活动颜色时，Bridge 会将结果写回 Camera Stack 共用的原颜色目标。

通过 `plan.Add` 注册的子 Pass 自动参与初始化、准备、资源解析、停用、相机释放和最终释放。同一所有者内的同一个实例只调用一次；主 Pass 同时作为计划项时也不会重复调用。子 Pass 按注册顺序准备，因此有 CPU 准备依赖时需按依赖顺序注册；GPU 执行顺序仍由阶段和 `plan.After` 决定。不要再从 Runtime 手动调用这些子 Pass 的生命周期。原生 `ScriptableRenderPass` 的内部资源仍由其所属运行时管理。

Pass自己声明 Shader、ComputeShader、Material 或资源 ScriptableObject 引用；新增效果不向 `TsukuyomiRenderPipelineResources` 加字段。迁移的内置Pass可以继续使用既有资源资产。不要修改资产材质；创建实例并由运行时 Dispose。

`context.Frame.Resources` 已按 Feature、节点、相机隔离，可用于 `GetOrCreateHistoryTexture`、`GetOrCreateBuffer`。共享辅助服务有独立资源作用域。删除、关闭或切换 Profile 后，旧 Session 在渲染上下文结束时释放；相机销毁时调用 ReleaseCamera 并释放对应资源。URP 管理原生超分上下文，可选 NR 扩展负责自身原生资源的延迟回收。

相机结束清理只针对本次已准备、尚未结束的渲染调用，已退役 Session 也会收到对应回调。不能因某个相机曾使用过该 Session，就在其他 Renderer 渲染它时再次恢复全局状态。上下文结束还会回收已销毁相机的资源，并处理没有后续入队的 Profile 变更。`ReleaseCamera`、`Dispose` 应释放自身持有的资源；不要在延迟回收时无条件重置全局 Shader 状态，以免覆盖新实例的状态。

共享辅助 Pass 只由已装配的消费者创建。关闭或删除最后一个 Profile 消费者后，新 Session 不再包含该服务，旧服务及其材质、相机资源在上下文结束后释放。Volume 或相机 API 暂时关闭所有消费者时，服务停止调度并清理当次状态；Session 可以保留可复用材质，重新启用时继续使用。Depth Pyramid 的全局纹理与缓冲绑定、阴影合成的临时纹理与启用标志必须在 `Deactivate` 清理；Scene Scan 的排除 Mask 请求也只属于当次相机调用，不能当作持久配置保留。

RendererFeature 的开关也约束直接调用 `AddRenderPasses`。录制中的 Session 在上下文结束后释放；Editor 空闲时禁用 Feature，不必等待另一次渲染即可清理。重复 `Create` 只保留一组事件订阅，已完成渲染的旧 Session 可立即释放。Feature 自身禁用、销毁、脚本重载及 Play Mode 退出均清理运行时；关闭 Domain Reload 时也会在模式切换边界清理并恢复。运行时缓存不参与热重载序列化，恢复后的首次入队会重新创建 Session；即使没有再次调用 `Create`，也会补齐生命周期订阅。

Scene Scan 的静态相机 API 覆盖、子效果开关及渲染器注册在进入 Play Mode 和返回 Edit Mode 时重置，避免关闭 Domain Reload 后继续使用上一轮运行的控制状态。单独禁用或重新启用 Feature 不清除这些显式相机请求。

使用 URP HistoryManager 的Pass要声明为单例，并校验 History 所有者；Renderer 切换时不能复用另一运行时留下的历史。多实例必须避免全局纹理、按类型 History 或静态可变设置冲突。

URP 会按相机渲染调用交换 History 缓冲；同帧重复渲染不能简单复用前一次的历史有效标志。SSGI 仅在帧号连续且参数、尺寸等条件兼容时使用历史，同帧重复、帧号跳跃和重置会使历史失效。

ResourceHub、SSGI、Scene Outline 各自保存 `HistoryContinuity`。第一次使用、相机变化、同帧再渲染、帧号跳跃、尺寸或 Render Scale 变化、实际缩放路径变化、投影变化、单次移动超过 5 个世界单位、转角超过 45° 以及显式重置都会使历史失效。算法可叠加自己的判定。需要内容连续的效果应读取 `GetOrCreateHistoryTexture(..., out bool reallocated)` 的输出。即使底层 RTHandle 未变，返回 true 也必须先初始化。本次调用同一个键只在第一次访问时报告失效。

`EndCamera` 负责恢复此次调用的外部状态。`EndContext` 释放录图时被替换的旧纹理和 Buffer，清理退休 Session 及已销毁相机。`Dispose` 负责最终释放。不要在录图过程中自行释放已导入图的资源，跨帧只保留底层对象。需要双缓冲的效果继续使用 URP 的相机历史。

资源不足要让该节点 active=false；缺失可恢复资源可在 `PrepareRecording` 重试。初始化或准备的异常只标记对应运行时失效；不得使其他节点依赖未生产的输入。清理代码必须幂等。

## 内置模块边界

- 内置效果不再通过独立 Runtime 类转发准备调用。PCSS、Per Object Shadow、FSR3 和 Neural Rendering 由配置 Pass 自己实现 `Build`、`PrepareRecording` 和清理；其他效果的配置与录制实现位于同一个效果文件，原有序列化类型和字段保留。
- Depth Pyramid 由 GTAO/SSGI 请求，同相机、同兼容条件合并；无消费者不运行。
- Contact Shadow 节点包含生成和可选降噪；PCSS 与 Per Object Shadow 是独立节点，共享辅助阴影合成。
- VoxelTransition、ScanPostProcess、XrayRender 和 SpatialGridRender 是四个播放节点。公共排除 Mask 可独立于 Xray 高亮执行。可选的 Scene Outline 节点在相机开启后处理时绘制常驻描边，并与表面扫描共用颜色合成。
- SceneEffectPass 只装配这些节点的共享执行计划。各录制 Pass 独立准备自己的设置和材质；排除 Mask 的消费者状态在所有准备完成后通过 `ResolveResources` 汇总。共享合成 Pass 拥有未单独排程的 Scan 参数控制器，并负责调用其准备和清理；静态相机 API 的名称保持兼容。
- Bloom、Diffusion 和 Tonemapping 各自在 `PrepareRecording` 解析参数，每种节点在一个 Profile 中只允许添加一次。旧 Profile 中有同类重复节点时，运行时使用列表中的第一个，并记录警告。
- Bloom 和 Diffusion 从同一份场景颜色生成各自的模糊纹理。共享后处理 Pass 在该注入点末尾用一次 Uber 绘制，按 Profile 顺序合成各效果。自定义 Uber 材质通过 `_TsukuyomiPostOrder` 接收顺序。遇到旧材质无法表达的顺序时，最终合成使用包内的 Uber 材质。
- 标准 FSR3 和增强 FSR3 分别在 URP UpscalerRegistry 注册。Profile 中的 FSR3 Input Masks 节点为 `tsukuyomi.fsr3.enhanced` 提供双遮罩。第一人称绘制信息通过 `IRenderMaskViewProvider` 提供，支持多个有效提供者。
- DLSS Neural Rendering 属于独立 UPM 扩展。安装后由扩展 Profile 节点、设备能力和 Volume 决定是否运行。单独检查原生 DLSS 与 NGX 的实际返回值。

## 序列化兼容

项目主 Profile 和 LookDev 示例已转换为节点配置；一次性迁移工具和旧平铺字段已清理。原始资产备份及迁移报告保留在 `Artifacts/ProfilePlugins/Migration`。不支持的 schema 和丢失的类型会阻止编辑器提交。

功能类型统一以 Pass 命名；`MovedFrom` 仅保留旧序列化类型名称，用于恢复先前保存的节点。节点 ID 与参数不随类型重命名改变。`LegacyPassDefinition` 是现有可序列化自定义 Pass 的通用适配入口，不装配任何内置效果。

## 验证

Unity 6.7 回归工具、测试程序集与场景保留在 PackageDev 的 `Assets/TsukuyomiValidation/Phase1/` 和 `Phase2/`。使用 Unity Test Framework 运行对应阶段的 EditMode 和 PlayMode 测试。包内[变更记录](../CHANGELOG.md)汇总了本次验证结果，详细验收记录保留在 PackageDev 的 `Docs/` 目录。

计时时关闭 Frame Debugger 与 Render Graph Viewer。Profiler 中的 `Tsukuyomi.AddRenderPasses` 包含 `Tsukuyomi.CollectRequirements`，另看 `Tsukuyomi.Bridge.Record`。同名的 `.GC` 计数器仅统计 Editor 中相应调用线程的托管分配。

提交效果前还需要真实 RenderGraph 录制和画面检查，覆盖 Game/Scene View/Preview、Camera Stack、同帧重复渲染、切换 Profile/Renderer、退出播放与资源释放。记录 CPU/GPU 基线。FSR3/DLSS 的硬件路径必须另行记录测试设备和结果。
