# Unity 6.7 材质配置与验证

<a id="materials43"></a>

## 4.3C–H 集成配置 · 2026-12-19

保留原 Shader 名称、GUID、LightMode、纹理通道、UnityPerMaterial 和 DOTS 数据布局。脚本直接写属性后，要同步设置关键字和固定管线状态。在编辑器批改材质时调用相应 ShaderGUI 的 `ValidateMaterial`。运行时不要依赖 Editor API。

| 材质 | 使用方式与可见变化 |
| --- | --- |
| Lit/PBR | 基础图按颜色导入，RMOE 按线性数据导入。发光颜色与自发光 GI 烘焙选择独立。强法线反射以几何表面判断地平线，掠射角漏光区域会变暗。Multiply 对最终着色结果按覆盖率向白色插值，目标 Alpha 保持原值。只有不透明裁剪启用 AlphaToMask |
| Lit/SpecularPBR | 保留高光、粗糙度、金属度、皮肤覆盖的独立 Mask。用 `TsukuyomiSpecularPBRMaterial.SetMaterialType` 切模式，或改值后调用 `Validate`。Skin 需要有效的 SssSkinPass、匹配层、深度和有效遮罩。只有漫反射参与扩散，A 只混合一次。未就绪时使用 Common，结束相机时复位 Ready 和缩放。强法线在 Forward 与 DepthNormals 中使用相同视半球修正 |
| OpenPBR/High、Balanced | 基础法线与 Coat Normal 分别解码。Coat 有权重时无需额外挂基础图，旧材质中此前无效的涂层图可能改变高光。权重为零时跳过涂层图，Fuzz 为零时跳过专用切线基构造。裁剪、阴影、反射开关及 GI 状态由 Inspector 同步。保留独立的环境采样策略和自定义回调 |
| Lit/Glass | 折射用 One / Zero 自行合成底图，依赖不透明颜色。球体出口按透视或正交眼深投影。零厚度、IOR 1、无效射线、越界、天空或偏移命中前景时退回原坐标。关闭折射时默认保持 SrcAlpha / OneMinusSrcAlpha。可选 Independent Highlights 使 MatCap 与直射高光脱离环境边缘遮罩，受透射不透明度控制 |
| Lit/Water | 顶点双波基于同一静止位置求值，方向为零时忽略该波。水面网格需有足够细分，包围盒要覆盖最大位移。岸线按世界空间法线求宽度。焦散要求有效水下几何。优先用有效平面，否则用探针或天空，跳过不透明物的 SSR。Water 仍没有独立运动矢量和手工 FSR3 遮罩 |

PBR 和两档 OpenPBR 的 MotionVectors 现在遵循材质 Cull，双面和负缩放对象不再使用固定背面剔除。SpecularPBR 原已同步。DepthNormals 只记录基底，透明材质不借背景光滑度参与屏幕空间追踪。

### 透明输入

按相机实际产出的纹理选择材质或材质副本。不要在同一帧为多个相机轮流改写共享材质。未提供不透明颜色的相机要在绘制前选好降级路径。

| 可用输入 | Glass | Water 的 Available Textures |
| --- | --- | --- |
| 颜色、深度、法线 | 启用折射 | Full，`_WaterInputs=0`，不启用下列三个降级关键字 |
| 颜色、深度 | 启用折射 | Color And Depth，1，`_WATER_COLOR_DEPTH`，按最大距离固定岸线 |
| 仅颜色 | 启用折射，勾选 No Depth Texture，`_GLASS_NO_DEPTH`，保留无偏移染色 | Color Only，2，`_WATER_COLOR_ONLY`，关闭折射偏移、深度吸收、岸线和焦散 |
| 无颜色 | 关闭折射，启用 `_REFRACTION_OFF`，关闭 `_GLASS_NO_DEPTH` | Surface Only，3，`_WATER_SURFACE_ONLY`，只绘表面，不采样底图，忽略背景混合权重 |

- Glass 的 `_PreserveHighlights` 仅在关闭折射时生效。开启时设 `_GLASS_PRESERVE_HIGHLIGHTS` 和 One / OneMinusSrcAlpha，关闭时恢复原混合。折射开启时关闭独立高光关键字。`_NoRefractionDepth` 只控制开启折射时是否使用深度。
- Water 的 `_Alpha` 为原始不透明颜色到完整水色的权重。1 保持全量水色并省去额外底图采样，0 恢复单层背景。已有低于 1 的材质应复核。两种覆盖式透明材质都只能看到不透明底图，改队列无法实现多层折射。
- Water 的 `_ShadowTintEnabled` 默认关闭。配合 `_WATER_SHADOW_TINT` 使用时，`_ShadowCol` 只影响主光阴影中的波面漫反射。`_QueueOffset` 由 Inspector 同步到 3000 ± 50。显式指定的队列优先，重置为 From Shader 后恢复偏移管理。运行时可直接设置 `material.renderQueue`。
- Water 的 `_VertexWaves` 对应 `_WATER_VERTEX_WAVES`，`_CausticsEnabled` 对应 `_CAUSTICS_ON`，后者只在输入档 0 或 1 生效。输入档关键字互斥。镜面采样的有效性由当前相机确定。

### 验证范围

Windows 编辑器首次导入或切换 Global Constant Buffer 后，在无主光的正交场景中，玻璃和水面第一次绘制可能与第二次不同。4.3B 和本版均可复现。新版玻璃的稳定帧恢复了正交折射，首帧跳变可能更显眼。取图前用目标相机与材质预绘并确认连续两次结果一致。Player 首次显示尚未验收。

PackageDev 的 `Artifacts/Phase4/Materials/20261219-0220/` 保存联合验证、交替计时、历史回归和独立复测。按 `validation.md` 中的步骤使用独立副本重放。编译器统计只针对 Windows D3D 程序。移动平台、Player、消费项目实景与最终美术判断需单独验收。

## 历史环境

2026-12-18 在 `6.7` 的 `f93782a` 采集。环境为 Unity 6000.7.0f1、URP 17.7.0、Windows Editor、Forward+、D3D12、线性空间、RTX 4090。以下两节记录对应提交的行为，当前版本请参考[集成后的配置](#materials43)。

## 4.3A 基线复现条件与限制

| 材质 | 输入与操作 | 当前可观察结果 |
| --- | --- | --- |
| Lit/PBR、OpenPBR/High、OpenPBR/Balanced | RMOE 使用线性纹理。令 Roughness 和 Metallic 都为 0.5，Occlusion Strength 为 1。逐通道置 0、0.25、0.5、1 | 粗糙度为 0.5R，金属度为 0.5G，AO 取 B，自发光遮罩取 A。写入光滑度并允许屏幕空间反射时，DepthNormals.a 等于 1 − 0.5R |
| Lit/SpecularPBR | 同样的滑杆和纹理值，使用 PBR Mask，独立 AO 与自发光图置白。依次选择 Common、Skin | 高光强度取 R，粗糙度为 0.5G + 0.5，金属度为 0.5B。A 进入 Skin 遮罩。Skin 的 SSS 节点会引入深度法线预通道和模糊，需计入整条路径 |
| 两档 OpenPBR | Coat 权重 1，基础法线留空，只挂带条纹的 Coat Normal。再加入与条纹垂直的基础法线 | 仅涂层贴图未打开 `_NORMALMAP`，涂层法线 XY 读回为 0，画面与无图一致。存在基础法线时涂层贴图起效 |
| Lit/Glass | 开启 Opaque Texture 和 Depth Texture。关闭折射和环境反射，分别打开高光或 MatCap | 片元 RGB 有贡献，但输出 Alpha 为 0，混合后只见背景。开启折射走覆盖式合成，后绘的玻璃可能覆盖先绘的透明物 |
| Lit/Water | 分别切换顶点波、实例化和焦散。检查 [WaterForwardPass](../Shaders/Lit/Passes/WaterForwardPass.hlsl#L69) | 开启顶点波时顶点阶段找不到 `TsukuyomiAccumulateGerstnerWave`。该组合无法提供有效波形或计时。基线使用顶点波关闭的路径 |
| Lit/Water 岸线 | 保持波相、水深、岸线和眼位不变，45° 俯视，绕视线旋转 180°，对齐图像再比较 | 有场景法线时泡沫宽度由 25 变为 76 像素。无生产者时两次均为 76 像素。原实现混用了视空间与世界空间的法线 |
| Lit/Water 控件 | 改 `_Alpha`、`_ShadowCol`、`_QueueOffset`，用实际投影做对照 | 当时的样本透明度与阴影染色不改变 RGB，仅改偏移属性后实际队列仍为 3000 |

## 重放与比较

独立 PackageDev 工程中，测试入口为 `Assets/TsukuyomiValidation/Phase4/Materials/Tools~/Validate.ps1`。用新的运行编号在测试前保存快照，再依次准备场景、运行计时、重放诊断、复测并审计。当前记录位于该工程的 `Artifacts/Phase4/Materials/20261218-2124/`。其中 `validation.md` 列出原始输出、负例、读回方法与适用范围，`performance.md` 列出三轮 P50、P95 和波动区间。不要在正在编辑的场景里运行负例。

六个 Shader 共有 32 个 Pass 声明。默认和实例化请求的 128 次阶段编译均返回字节码，顶点波按实际声明另测。对照材质时保持 Opaque Texture 采样方式和深度、法线生产者一致。两个分辨率都使用 120 帧预热、300 帧采样、3 轮重复。4K 复测的整帧 GPU P50 为 Common 0.625 ms、Skin 5.633 ms、High 关闭分层 0.785 ms、启用各向异性和 Coat、Fuzz 后 2.448 ms。数据包含编辑器、底图和管线开销，不能推算单个 Pass 的耗时或跨设备收益。

## 4.3B 公共着色与资源基线 · 2026-12-19

本节记录相对 4.3A 的变化。保留 Shader 名称、GUID、材质属性、Pass 与原有关键字。水面增加 URP 主光 Cookie、灯光层和 Forward+ 集群变体。已有材质无需重存。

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
