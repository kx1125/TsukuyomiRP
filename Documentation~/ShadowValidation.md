# Unity 6.7 阴影验证

适用 Unity 6000.7.0f1 与 URP 17.7，Windows D3D12、Forward+。场景、Test Framework 用例和采样结果保存在独立 PackageDev 工程，包本身无需导入验证资产。

## 4.1A 可复现基线

在 PackageDev 的 `Assets/TsukuyomiValidation/Phase4/Shadows` 打开 Shadow Atlas、Contact & Penumbra 或 Shadow Integration。Unity CLI 指定该工程，运行 `unity command test run --mode editor --filter Phase41. --project-path <PackageDev> --json`。计时使用 PlayMode 的 `Phase41.Bench`，与图捕获分开。结果按运行编号及批次保存在 `Artifacts/Phase4/Shadows`。

- 固定 1024 切片和同一投影，按 ID 跟踪主物体。投射体数走 1、2、4、5、9、10、16、17、0、1。基线 `cf9b376` 中 Legacy 的深度偏移从 −0.000342067 依次降到一半、三分之一和四分之一。Slope-Scale 模式存在相同的分母错误。
- 分别读取允许投影、关闭投影、逐物体接管时的两张深度图。参考图中 861 个像素受主物体影响，接管后这些像素全部匹配关闭投影的对照，逐物体图 358000 个像素写入深度。此配置下准备阶段可以过滤主光图，无需提前到剔除前。
- 以 PCSS、Contact、Per Object 为位 1、2、4，覆盖全部组合及 Spatial。基线中掩码 2、4、6 也分配两张半影纹理。把 Render Graph 的分配记录与进程显存分开比较。
- 计时固定 1080p 和 4K，预热 120 帧，每轮记录 300 帧，每组 3 轮。Editor 数据只用于相同配置的前后对照。
