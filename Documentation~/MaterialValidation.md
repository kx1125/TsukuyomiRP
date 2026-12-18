# Unity 6.7 材质验证基线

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
