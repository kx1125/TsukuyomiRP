# Unity 6.7 材质基线与公共着色验证

2026-12-18 在 `6.7` 的 `f93782a` 采集。环境为 Unity 6000.7.0f1、URP 17.7.0、Windows Editor、Forward+、D3D12、线性空间、RTX 4090。以下是 4.3A 的现状记录，修复和外观验收留在后续批次。

## 复现条件与已知限制

| 材质 | 输入与操作 | 当前可观察结果 |
| --- | --- | --- |
| Lit/PBR、OpenPBR/High、OpenPBR/Balanced | RMOE 使用线性纹理。令 Roughness 和 Metallic 都为 0.5，Occlusion Strength 为 1。逐通道置 0、0.25、0.5、1 | 粗糙度为 0.5R，金属度为 0.5G，AO 取 B，自发光遮罩取 A。写入光滑度并允许屏幕空间反射时，DepthNormals.a 等于 1 − 0.5R |
| Lit/SpecularPBR | 同样的滑杆和纹理值，使用 PBR Mask，独立 AO 与自发光图置白。依次选择 Common、Skin | 高光强度取 R，粗糙度为 0.5G + 0.5，金属度为 0.5B。A 进入 Skin 遮罩。Skin 的 SSS 节点会引入深度法线预通道和模糊，需计入整条路径 |
| 两档 OpenPBR | Coat 权重 1，基础法线留空，只挂带条纹的 Coat Normal。再加入与条纹垂直的基础法线 | 仅涂层贴图未打开 `_NORMALMAP`，涂层法线 XY 读回为 0，画面与无图一致。存在基础法线时涂层贴图起效 |
| Lit/Glass | 开启 Opaque Texture 和 Depth Texture。关闭折射和环境反射，分别打开高光或 MatCap | 片元 RGB 有贡献，但输出 Alpha 为 0，混合后只见背景。开启折射走覆盖式合成，后绘的玻璃可能覆盖先绘的透明物 |
| Lit/Water | 分别切换顶点波、实例化和焦散。检查 [WaterForwardPass](../Shaders/Lit/Passes/WaterForwardPass.hlsl#L69) | 开启顶点波时顶点阶段找不到 `TsukuyomiAccumulateGerstnerWave`。该组合无法提供有效波形或计时。基线使用顶点波关闭的路径 |
| Lit/Water 岸线 | 保持波相、水深、岸线和眼位不变，45° 俯视，绕视线旋转 180°，对齐图像再比较 | 有场景法线时泡沫宽度由 25 变为 76 像素。无生产者时两次均为 76 像素。原实现混用了视空间与世界空间的法线 |
| Lit/Water 控件 | 改 `_Alpha`、`_ShadowCol`、`_QueueOffset`，用实际投影做对照 | 当前样本透明度与阴影染色不改变 RGB，仅改偏移属性后实际队列仍为 3000 |

## 重放与比较

独立 PackageDev 工程中，测试入口为 `Assets/TsukuyomiValidation/Phase4/Materials/Tools~/Validate.ps1`。用新的运行编号在测试前保存快照，再依次准备场景、运行计时、重放诊断、复测并审计。当前记录位于该工程的 `Artifacts/Phase4/Materials/20261218-2124/`。其中 `validation.md` 列出原始输出、负例、读回方法与适用范围，`performance.md` 列出三轮 P50、P95 和波动区间。不要在正在编辑的场景里运行负例。

六个 Shader 共有 32 个 Pass 声明。默认和实例化请求的 128 次阶段编译均返回字节码，顶点波按实际声明另测。对照材质时保持 Opaque Texture 采样方式和深度、法线生产者一致。两个分辨率都使用 120 帧预热、300 帧采样、3 轮重复。4K 复测的整帧 GPU P50 为 Common 0.625 ms、Skin 5.633 ms、High 关闭分层 0.785 ms、启用各向异性和 Coat、Fuzz 后 2.448 ms。数据包含编辑器、底图和管线开销，不能推算单个 Pass 的耗时或跨设备收益。

## 4.3B 公共着色与资源 · 2026-12-19

本节更新上面的 4.3A 基线。保留 Shader 名称、GUID、材质属性、Pass 与原有关键字。水面增加 URP 主光 Cookie、灯光层和 Forward+ 集群变体。已有材质无需重存。

| 使用位置 | 输入与回退 |
|---|---|
| PBR、SpecularPBR、OpenPBR | 不透明表面按 URP 取光照贴图、SH 或 APV。无光照贴图时才允许 SSGI 替代间接漫反射。实测静态贴图在 SSGI 打开后保持原贡献。材质 AO、早期屏幕 AO、后段 AO 的作用点不同。排查直射偏暗可先关微阴影、把早期 AO 直接权重设为零 |
| SpecularPBR、OpenPBR 两档 | 将包含 OpenPBRResources 的 TsukuyomiRenderPipelineResources 添加到 Player Settings 的 Preloaded Assets。DFG、Dielectric、Fuzz 分别为 32,768、65,536、8,192 字节。编辑器选中对象不能代替预加载。相机开始时重绑三表，配置或载荷失效时清空全局绑定并报告。修复后下一次绑定恢复。缺表显示不能用作外观基准 |
| 平面与 SSR | 有效且已选用的镜面优先。失效回退到当前像素可用的 SSR、局部探针或天空。PBR、Water 在关闭环境反射后仍可能保留 URP 的 SSR。SpecularPBR、OpenPBR 的显式关闭分支清零。SSR 后段合成单独核对。Glass 不声明平面和 SSR 变体 |
| Glass | 折射依赖 Opaque Texture 与深度。透明高光按世界位置接收阴影，不再使用背景屏幕 AO。无色折射保留已施雾的背景，原来偏暗的区域可能变亮。关折射后高光或 MatCap 被零 Alpha 遮掉的问题仍待 4.3F |
| Water | 折射与厚度需要 Opaque Texture 和深度，泡沫还需有效法线。主光颜色、衰减、阴影、灯光层和 Cookie 共同控制波面直射与太阳高光，不增加附加灯循环。局部反射探针现可用于 Forward+。失去主光时不再有该项亮度，局部散射现在随距离雾衰减。顶点波、阴影染色、队列等独立问题留给 4.3G |

公共透射在光照空间合成，按透射率保留背景份额，最后预曝光一次。平面反射与不透明底图分别还原一次，SSR 由 URP 还原。在固定场景中切换 EV 0、+2、−2、0，后处理前 RGB 相对倍率应为 1、0.25、4、1。

查表加载改用载荷长度和只读数据视图，保留按需创建及逐相机绑定。RTX 4090 的 Windows 编辑器上，连续 64 次有效性检查从 192 个 GC 分配事件降为 0，2,000 次稳定绑定前后均为 0。三表数据及 GPU 格式未改。新增变体和正确性分支需要计入编译及运行成本。

复测工程沿用 PackageDev。先用 `Tools~/Common.ps1` 运行 `Phase43.Shared`，再重放 `Phase43.Diagnostics` 与 `Phase43.EvidenceTests`。完整记录位于 `Artifacts/Phase4/Materials/20261219-0046/`，整帧对照见 `performance.md`，同一场景中连续换版的比较见 `Pairs/results.md`。动态光照贴图仅通过编译。本轮没有进行 Player、移动平台或最终美术验收。
