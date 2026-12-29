# 材质配置与验证

本指南适用于 Unity 6.7 及以上版本。各项验证记录中的版本号对应当时的测试环境。

## 材质 Shader 目录与命名

从 [Shaders/Materials](../Shaders/Materials/) 找 ShaderLab 入口。Unity 菜单名与磁盘目录各自维护。下表中的菜单名省略 `TsukuyomiRP/`，文件名省略 `.shader`。屏幕空间效果、后处理和第三方升频算法沿用各自的功能目录。

| 目录 | 文件名 | Unity 菜单名 |
| --- | --- | --- |
| [PBR](../Shaders/Materials/PBR/) | `PBR`、`SpecularPBR` | `Lit/PBR`、`Lit/SpecularPBR` |
| [OpenPBR](../Shaders/Materials/OpenPBR/) | `OpenPBRBalanced`、`OpenPBRHigh` | `OpenPBR/Balanced`、`OpenPBR/High` |
| [Toon](../Shaders/Materials/Toon/) | `ToonEnvironmentCommon` | `Toon/EnvironmentCommon` |
| [Character](../Shaders/Materials/Character/) | `CharacterStandard`、`CharacterFace`、`CharacterHair`、`CharacterNPR` | `Lit/Character/` 加文件名 |
| [Transparent](../Shaders/Materials/Transparent/) | `Glass`、`Water` | `Lit/Glass`、`Lit/Water` |
| [Particles](../Shaders/Materials/Particles/) | `ParticlesStandard`、`ParticlesDecal` | `Particles/Particles_Standard`、`Particles/Particles_Decal` |

### 新增或迁移文件

- 材质目录和文件用 PascalCase，保留 PBR、NPR、UV、GI 等缩写。ShaderLab 放在材质族根目录，文件名标识材质和档位。ShaderLab 保留属性、渲染状态、入口点、Pass 顺序和材质专属关键字。
- 独立的 Pass 实现放在材质族的 `Passes/`，用 `材质名 + ForwardPass`、`DepthNormalsPass`、`MetaPass` 等后缀。多个材质族共用的插值、输出和辅助 Pass 放在 [Shared/Passes](../Shaders/Materials/Shared/Passes/)。公开的 HLSL 函数与宏保留原名。
- 共用变体声明放在 [Shared/Variants](../Shaders/Materials/Shared/Variants/)，材质专属组放在材质族根目录，文件名以 `Variants.hlsl` 结尾。使用 `#include_with_pragmas` 引入。只有编译阶段、作用域、备选项和顺序都相同的声明才能共用。保留各 Pass 的目标级别和入口点。使用 `instancing_options renderinglayer` 的 Pass 直接声明实例化选项，移入公共头后曾出现 D3D 编译结果差异。
- 纹理与常量布局放在 [ShaderLibrary/Material](../ShaderLibrary/Material/)。PBR 和 OpenPBR 在原位置引入同一组基础字段与 DOTS 元数据，OpenPBR 在末尾追加涂层等字段。粒子与投射贴花在各自的 Shader 入口固定布局，保持两者原有的精度、偏移与 UV 旋转方式。
- 光照函数放在 `ShaderLibrary` 的对应模型目录。按功能修改公共实现时同时验证所有引用它的材质。OpenPBR 的两个档位各自保留可序列化属性与渲染状态，全体 Pass 从各自的 `HLSLINCLUDE` 继承同一质量选项。

### 旧项目兼容

本轮移动的资源均携带原 `.meta`。现有材质、`Shader.Find`、`UsePass`、关键字和 ShaderGUI 绑定继续使用原标识。旧的 `Shaders/Lit`、`Shaders/OpenPBR`、`Shaders/Toon`、`Shaders/Character` 中的 HLSL 及 `ShaderLibrary/Toon/ToonEnvironmentCommonInput.hlsl` 只做单向转发。新代码直接引用实际文件，外部工程可逐步更新。

自定义工具若按旧文件路径加载 `.shader`，请按上表更新路径，或使用 `AssetDatabase.GetAssetPath(Shader.Find(...))`。读取源码做插桩时，先解析公共变体声明，再替换目标指令。请勿复制同名 ShaderLab 作为兼容入口，以免同名资源竞争。

## 材质关键字与变体

标准粒子的布尔属性使用 `ToggleUI`，避免面板自动生成未声明的关键字。软粒子和自定义数据由 `ParticlesStandardGUI` 显式管理 `_SOFTPARTICLES_ON` 与 `_USECUSTOMDATA`。已有材质无需重建。

先按 Pass 的实际输出选择变体组，再检查顶点输入、插值结构和片元采样分别受哪些开关影响。变体组按用途维护，沿用原关键字名、作用域和默认分支。

| 使用位置 | 维护约定 |
| --- | --- |
| Forward | `ForwardSpecularVariants.hlsl` 声明材质的高光与环境反射开关。`ForwardSSRVariants.hlsl` 同时声明相机 SSR 开关和材质禁用选项。水面只使用相机 SSR 开关，玻璃保留自身的折射分组。平面反射按材质单独声明。 |
| SpecularPBR 皮肤遮罩 | `SSSSkinMask` 与 FSR3 遮罩共用位置和基础 UV 输入。保留皮肤开关、裁剪、LOD、实例化、DOTS 和立体渲染。URP 的 `AlphaDiscard` 读取调试场景覆盖模式，因此片元还需要 `DEBUG_DISPLAY`。 |
| SpecularPBR 皮肤光照 | 只在 `SSSSkinLighting` 的变体声明前定义 `TSUKUYOMI_DIFFUSE_ONLY`。它保留漫反射、透射、阴影、贴花、AO 和 GI，省去高光、反射探针、SSR、平面反射及自发光。最终 Forward 仍负责合成。 |
| 深度和法线 | 共用的 DepthNormals 顶点固定传递 UV，裁剪与光滑度可以限定在片元阶段。SpecularPBR 的法线与细节法线开关还控制切线插值。ShadowCaster、DepthOnly、MotionVectors 的裁剪开关也可能改变顶点输出。 |
| 粒子和投射贴花 | 五组 UV 模式和溶解仅由片元读取。标准粒子的自定义数据、软粒子与菲涅耳仍改变顶点输出。投射贴花的自定义数据只在片元阶段读取。 |

材质本地开关沿用 `shader_feature_local` 或 `multi_compile_local`。运行时切换的 `_SSS_ON`、`_TSUKUYOMI_PLANAR_REFLECTION` 和 `SPECULAR_REMAP` 仍保留可切换的分支。相机、渲染器和 URP 全局关键字由对应的全局变体组管理。修改构建裁剪前要检查运行时配置和 Volume 切换，尤其是 AO 与屏幕空间阴影。

回归时对照 Unity 导入后的 Pass 和阶段关键字，检查相同请求下的编译结果并比较画面。分阶段声明的收益取决于图形后端。编辑器裁剪前组合数、实际编译的程序数和 Player 包体大小需分别统计。

## 光照模型与 ShaderGUI

从材质的 Forward Pass 进入对应模型。每个模型先准备 BRDF 数据，再根据像素位置读取灯光、阴影和环境，最后累加各光源的贡献。以下 HLSL 路径相对于 `ShaderLibrary/`。

| 需要调整的行为 | 维护位置 |
| --- | --- |
| PBR 单灯响应、微阴影、粗糙漫反射、清漆 | `PBR/TsukuyomiPBRLighting.hlsl`，玻璃直接复用单灯计算 |
| PBR 主光、PCSS、烘焙 GI、调试输出 | `PBR/TsukuyomiPBRURP.hlsl`，间接光照保留在 `Lighting/TsukuyomiGlobalIllumination.hlsl` |
| Toon 色阶、Schlick-GGX 高光与重映射 | `Toon/TsukuyomiToonBRDF.hlsl`，`ToonBRDFData.hlsl` 在原有字段与 URP BRDFData 间转换，基础层和清漆调用 URP 初始化函数 |
| Toon 边缘高光、逐灯响应与屏幕空间轮廓光 | `Toon/TsukuyomiToonLighting.hlsl` 和 `Toon/TsukuyomiToonRim.hlsl`。轮廓光的中心深度按像素缓存，偏移深度按光源读取 |
| Toon 主光阴影色带、贴图反射、平面反射与 SSR | `Toon/TsukuyomiToonURP.hlsl` |
| 公共点积、DFG 近似、遮蔽和最终颜色 | `Lighting/TsukuyomiBRDF.hlsl`、`TsukuyomiEvaluateMaterial.hlsl` 和 `TsukuyomiLightingData.hlsl`。各模型分别选择可见性函数、Fresnel 角度和背光处理 |
| 附加光、聚类方向光和光照层过滤 | `Lighting/TsukuyomiLightLoop.hlsl`。与 URP 的 LIGHT_LOOP_BEGIN 一样，调用位置需要有名为 `inputData` 的像素输入。每个模型提供单次累加表达式。OpenPBR、皮肤和玻璃保留各自的材质响应 |

外部材质可继续引用 `Lighting/TsukuyomiLightingPBR.hlsl` 和 `Lighting/TsukuyomiLightingToon.hlsl` 并使用双参数片元入口。引入全局光照前须先声明 URP BRDF。保持漫反射历史输出在 URP 全局资源之前声明，避免聚类变体的资源绑定顺序改变。

编辑器中的 `Editor/ShaderGUI/MaterialInspector.cs` 负责属性控件、混合值、撤销记录和多选校验。`LitMaterialState.cs` 负责公共关键字、AlphaToMask、RenderType 和旧版纹理与颜色的同步。具体 GUI 保留以下策略。

- PBR 管理混合因子和深度写入，队列偏移向零截断。玻璃有独立的折射与高光混合规则。
- 环境 Toon 与 CharacterStandard 只在各自管理的队列范围内调整顺序，保留已有的透明混合。队列偏移沿用 `Mathf.RoundToInt`。
- OpenPBR 在开关值小于 0.5 时关闭对应光照功能，PBR、Toon 与玻璃在值为 0 时关闭。发光的 GI 标志继续由各自的校验入口处理。
- SpecularPBR 仍由运行时 `TsukuyomiSpecularPBRMaterial` 校验皮肤模式和 SSS 通道。材质面板继续在撤销或重做时同步这些状态。

## 材质输入和 Pass 的维护位置

修改材质前先确认差异属于贴图含义、几何输入、光照模型还是输出阶段。保留各 Shader 的属性、关键字、Pass 入口、`UnityPerMaterial` 和 DOTS 元数据声明。共享函数应在对应材质的声明之后引入。

| 维护位置 | 负责的行为 | 需要保留的差异 |
| --- | --- | --- |
| `ShaderLibrary/Material/TsukuyomiSurfaceInput.hlsl` | 基础图、透明裁剪、法线解码和切线基 | Face 和 Hair 的深度法线另用全精度矩阵 |
| `ShaderLibrary/Material/TsukuyomiRMOE.hlsl` 和 `TsukuyomiRMOEDOTS.hlsl` | PBR、CharacterStandard、OpenPBR、环境 Toon 的 RMOE 采样与实例属性缓存 | R/G/B/A 分别对应粗糙度、金属度、遮蔽和自发光遮罩。SpecularPBR 使用独立 Mask。Toon 保留法线贴图变换和发光开关 |
| `Shaders/Materials/Shared/Passes/ForwardInputs.hlsl` | 顶点插值、`InputData`、光照贴图、探针和屏幕空间 GI | Toon 需要原始曲率 UV。OpenPBR 的涂层和各向异性仍需要切线。SpecularPBR 保留皮肤通道的屏幕坐标与法线修正 |
| `Shaders/Materials/Shared/Passes/ForwardCommon.hlsl` | `TsukuyomiPrepareForward` 处理 LOD、调试数据和贴花，再计算 GI。`TsukuyomiFinishForward` 处理大气、雾、Alpha、漫反射历史或渲染层输出 | 光照模型由各自的 Forward 入口调用。PBR 在雾后对最终颜色做 Multiply，OpenPBR 和环境 Toon 调制基础色。SpecularPBR 单独组织 SSS 输出 |
| `Shaders/Materials/Shared/Passes/DepthNormalsCommon.hlsl` | 深度法线顶点、透明裁剪和 LOD | 光滑度来源、SSR 开关和皮肤视半球修正由材质入口控制 |
| `Shaders/Materials/Character/Passes/CharacterDepthNormalsCommon.hlsl` | Face 和 Hair 的深度法线顶点与切线空间转换 | 保留各自的贴图解码、双面处理与裁剪规则 |

复用 PBR 的 DepthNormals 或 Meta 时，先包含对应的材质输入。直接包含这两个 Pass 时默认使用 PBR 输入。新增材质不要自行定义其他输入文件的头文件保护宏。配置 Forward 的局部宏在包含公共文件后立即取消定义。

回归时先比较属性、关键字、Pass 顺序、LightMode 和常量布局，再分别检查透明混合、贴花后的 GI、法线与裁剪覆盖、Meta 自发光以及 DOTS 变体。角色场景还需单独检查描边和侧光。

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

2026-12-18 在提交 [`f93782a`](https://github.com/kx1125/TsukuyomiRP/commit/f93782a21892b209cd4828fa8e7690570c1d7289) 上采集。环境为 Unity 6000.7.0f1、URP 17.7.0、Windows Editor、Forward+、D3D12、线性空间、RTX 4090。以下两节记录对应提交的行为，当前版本请参考[集成后的配置](#materials43)。

## 4.3A 基线复现条件与限制

| 材质 | 输入与操作 | 当前可观察结果 |
| --- | --- | --- |
| Lit/PBR、OpenPBR/High、OpenPBR/Balanced | RMOE 使用线性纹理。令 Roughness 和 Metallic 都为 0.5，Occlusion Strength 为 1。逐通道置 0、0.25、0.5、1 | 粗糙度为 0.5R，金属度为 0.5G，AO 取 B，自发光遮罩取 A。写入光滑度并允许屏幕空间反射时，DepthNormals.a 等于 1 − 0.5R |
| Lit/SpecularPBR | 同样的滑杆和纹理值，使用 PBR Mask，独立 AO 与自发光图置白。依次选择 Common、Skin | 高光强度取 R，粗糙度为 0.5G + 0.5，金属度为 0.5B。A 进入 Skin 遮罩。Skin 的 SSS 节点会引入深度法线预通道和模糊，需计入整条路径 |
| 两档 OpenPBR | Coat 权重 1，基础法线留空，只挂带条纹的 Coat Normal。再加入与条纹垂直的基础法线 | 仅涂层贴图未打开 `_NORMALMAP`，涂层法线 XY 读回为 0，画面与无图一致。存在基础法线时涂层贴图起效 |
| Lit/Glass | 开启 Opaque Texture 和 Depth Texture。关闭折射和环境反射，分别打开高光或 MatCap | 片元 RGB 有贡献，但输出 Alpha 为 0，混合后只见背景。开启折射走覆盖式合成，后绘的玻璃可能覆盖先绘的透明物 |
| Lit/Water | 分别切换顶点波、实例化和焦散。检查 [WaterForwardPass](https://github.com/kx1125/TsukuyomiRP/blob/f93782a21892b209cd4828fa8e7690570c1d7289/Shaders/Lit/Passes/WaterForwardPass.hlsl#L69-L70) | 开启顶点波时顶点阶段找不到 `TsukuyomiAccumulateGerstnerWave`。该组合无法提供有效波形或计时。基线使用顶点波关闭的路径 |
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
