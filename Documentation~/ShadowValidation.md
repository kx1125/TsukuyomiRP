# 阴影配置与验证

本指南适用于 Unity 6.7 及以上版本。验证环境为 Unity 6000.7.0f1、URP 17.7.0、Windows D3D12 和 Forward+。场景、Test Framework 用例和采样结果保存在独立的 PackageDev 工程中，包本身无需导入验证资产。

## 使用步骤

1. 在 URP Asset 开启主光阴影和 Rendering Layers。使用投射实时阴影的方向光，打开相机 Render Shadows。使用 Contact 时还要开启相机后处理。
2. 在同一 Tsukuyomi Profile 按需启用 PCSS、Contact Shadow 和 Per Object Shadow。三个节点共用一次屏幕合成。若 Renderer 也启用了 URP Screen Space Shadows，原生排队或顺序未定时，三个节点会一起避让。要使用自研合成，请先关闭这个原生 Feature。
3. 在角色根节点添加 `TsukuyomiPerObjectShadowRenderer`，在 Cluster Data 填入参考 Renderer 和其余需要投影的 Renderer。保留有效 ShadowCaster Pass。选择自动包围盒或填入相对于参考对象的局部包围盒，蒙皮使用根骨骼空间。
4. 在 Per Object Shadow 指定专用的 Rendering Layer。默认使用掩码 2。该位应在主光阴影掩码之外，只留给逐物体投射，不要与普通接收、贴花和非参与对象共用。选择切片分辨率和深度位数。16 个 2048 切片的 D32 图集为 8192²，仅深度数据约 256 MiB。
5. 渐变在 PCSS 节点或其 Volume 设置。优先采用有纹理的 Volume Gradient、Profile Gradient，再回退到旧 Volume Ramp、Profile Ramp 和管线默认 Ramp。强度 0 保留原始衰减。PBR 与 Toon Environment 的主光漫反射会用到色带。旧 Tint 颜色和 Sharpness 没有单独的着色效果。

## 运行时行为

- 同时可见的阴影簇上限为 16。按原优先级、注册 ID 选取，重复 Renderer 只绘制一次。超出上限的对象保留原生投影。禁用、无材质、无有效投影 Pass、相机或灯光层不匹配的对象不会被接管。
- 主光沿用原始自定义阴影层或普通渲染层。配置中没有可用的专用位时回退 URP。若同一区域还有带阴影的 Spot 或 Point，建议在它们的 Custom Shadow Layers 中也纳入这个专用位，保持原有 Lighting Layers 不变。
- URP 在剔除时确定灯光层，在提交阴影列表时过滤 Renderer。若新出现的附加灯需要额外的位，当前相机首次观察到冲突时先保留原生投影，下次剔除仅临时补齐这些灯的阴影位，在 AddRenderPasses 立即恢复。相机改变、Profile 重建或关灯后重新判定。一个位无法同时保持纳入与排除时，整组保留原生投影。Renderer 的临时层在 EndCamera 恢复，异常退出由 EndContext 和 Dispose 收尾。
- Legacy 和 Slope-Scale 统一调用 ShadowUtils。投射偏移按单个投影视口的实际宽度换算。四像素 Scissor 限制写入范围。PCSS 法线偏移只在投射端施加，搜索和比较采样都限于本切片。搜索与 PCF 分别限制为 1–64 次。
- Contact 使用相机相对位置、深度纹理实际方向和输出尺寸。None 追踪一次，Spatial 额外执行两个单向双边滤波。法线、内核或降噪图缺失时优先使用有效原图。长度为零或距离区间为空时跳过追踪。
- 合成按可见度取最小值。PCSS 关闭时不创建半影纹理。合成只在发布成功时切换屏幕阴影关键字，透明绘制前恢复主光原生关键字并清空临时绑定、数量及渐变强度。体积光的关键字恢复独立运行。

## 复测

在独立 PackageDev 会话使用 D3D12 和多线程渲染，关闭 Frame Debugger 和 Render Graph Viewer。运行 `Assets/TsukuyomiValidation/Phase4/Shadows/Tools~/Validate.ps1`。初次生成用 `-Action Prepare`，专项使用 `Validate`，完整回归和性能使用 `All`，常量缓冲复测使用 `ConstantBuffer`。每次运行产生新编号。若中断，使用 `Restore` 恢复当前会话。退出 Editor 后以原编号执行 `-Action Audit -Run <编号>` 核对设置。

### 4.1A 可复现基线

在 PackageDev 的 `Assets/TsukuyomiValidation/Phase4/Shadows` 打开 Shadow Atlas、Contact & Penumbra 或 Shadow Integration。Unity CLI 指定该工程，运行 `unity command test run --mode editor --filter Phase41. --project-path <PackageDev> --json`。计时使用 PlayMode 的 `Phase41.Bench`，与图捕获分开。结果按运行编号及批次保存在 `Artifacts/Phase4/Shadows`。

- 固定 1024 切片和同一投影，按 ID 跟踪主物体。投射体数走 1、2、4、5、9、10、16、17、0、1。基线 `cf9b376` 中 Legacy 的深度偏移从 −0.000342067 依次降到一半、三分之一和四分之一。Slope-Scale 模式存在相同的分母错误。
- 分别读取允许投影、关闭投影、逐物体接管时的两张深度图。参考图中 861 个像素受主物体影响，接管后这些像素全部匹配关闭投影的对照，逐物体图 358000 个像素写入深度。此配置下准备阶段可以过滤主光图，无需提前到剔除前。
- 以 PCSS、Contact、Per Object 为位 1、2、4，覆盖全部组合及 Spatial。基线中掩码 2、4、6 也分配两张半影纹理。把 Render Graph 的分配记录与进程显存分开比较。
- 计时固定 1080p 和 4K，预热 120 帧，每轮记录 300 帧，每组 3 轮。Editor 数据只用于相同配置的前后对照。

## 已知边界

Unity 6000.7.0f1 验证使用 Windows Editor，D3D12 和 Forward+。Deferred 与 Deferred+ 覆盖了 GBuffer 前的生产顺序。图集和接触图使用 GPU 读回，颜色用固定帧对照。独立场景使用几何替身和蒙皮包围盒测试。生产角色外观、移动 GPU、XR、Player、缺失计算内核的设备和其他驱动仍需单独验证。
