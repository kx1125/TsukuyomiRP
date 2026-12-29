# 第一人称视图与粒子贴花

本指南适用于 Unity 6.7 及以上版本。示例使用 URP 和 Core RP 17.7.0。开发自定义节点见[开发指南](FeatureDevelopmentGuide.md)。

## First Person View

在管线 Profile 中添加 First Person View。将前景网格放到独立的 GameObject 层，主相机的 Culling Mask 排除该层，节点的 Culling Mask 只选该层。默认层为 6，FOV 为 60°，裁剪面为 0.01 和 1000。Camera Tag 默认为 MainCamera，留空匹配所有非立体的 Game Base 相机。Scene View、Overlay、Reflection 及立体相机不执行该节点。相机的后处理开关不控制该节点。

前景沿用相机视图和 URP 的当前抖动，使用独立透视投影、剔除及深度。Unity 6.7 按相机区分 LOD。每个有效附加视图在首次剔除时创建一台隐藏且禁用的相机，只取剔除参数，不执行额外相机渲染。它随来源相机或运行会话释放。先绘制不透明再绘制透明，结果写入已有颜色，位于自研后处理之前。同一节点内透明能被前景不透明物体遮挡，世界深度不遮挡前景。多个实例按 Profile 顺序各自清私有深度。共享同一层会导致同一物体被多次绘制。建议为主视图和每个前景分配互斥的层。

- 只在需要时开启 Render Opaque 或 Render Transparent。渲染层用于灯光等既有管线筛选，节点按 GameObject 层和材质队列选取几何体。多材质物体按子网格处理。
- FSR3 Enhanced 手工遮罩只绘制透明队列中具有 `TsukuyomiFsr3Mask` Pass 的材质。前景复用当帧可见集合和兼容的单采样私有深度，只初始化一次遮罩。深度不兼容时跳过对应前景的手工贡献。旧 `IRenderMaskViewProvider` 保留原有世界深度约定。
- 私有深度不会替换 `_CameraDepthTexture`、世界运动矢量、法线、光照分簇或其他屏幕效果。独立 FOV 的前景应实测 Forward+ 附加灯、屏幕空间光照、快速运动和透明效果。自有 UnsafePass 的游戏项目需要分别接入。
- `RenderObjectPass` 是扩展基类。`Render` 内调用 `UseCameraView()` 复用主相机剔除与深度，适用于物体描边。调用 `SetViewProjectionMatrices` 时传入 CPU 投影、视点和目标像素视口，基类重新剔除并恢复相机。自定义投影应有效、可逆。仅在返回 true 且已选定视图时绘制。图句柄、帧数据和剔除结果不得跨帧保存。

## Particle Decal

创建材质，选择 `TsukuyomiRP/Particles/Particles_Decal`，GUID 为 `b6591328821041d8bcbe65d48c563123`。旧工具用 `Universal Render Pipeline/Particles_Decal` 查找时需要改成现名。已有 GUID 引用可以保留。主工程的 `Assets/Experiments/Rendering/TestAssets/ParticleDecal` 演示场景未随包分发。

1. 确认相机或管线资产启用 Depth Texture，且在透明物体绘制前已生成有效深度。用带深度写入的平面作为接收面，无需 DBuffer。使用深度预通道时，接收材质还需提供相应的 DepthOnly 或 DepthNormals Pass。仅打开 Depth Texture 无法补齐缺失的预通道绘制。贴花只认识深度纹理里可见的表面，透明玻璃与贴花的颜色先后由透明排序决定。不要用晚绘的前景投影去解码世界深度。
2. 普通 MeshRenderer 使用以原点为中心的封闭单位立方体，让盒子包住接收面。局部 −Z 指向表面，+Z 与接收面法线同向。按 XY 投射。支持普通绘制与标准 GPU 实例化。
3. Shuriken 选 Mesh 模式、相同的单位立方体，在材质和 Renderer 启用 GPU Instancing。按顺序设置 Position、Color、UV、AnimFrame、Custom1X。使用 Local 对齐，或在 World 模式通过 Start Rotation 3D 为每个粒子指定朝向。17.7 直接使用实例的 3×4 变换，零缩放粒子不投射。
4. 开启自定义数据后，Custom1.x 同时乘入透明度，启用溶解时还替代溶解进度。默认网格输入为白色和 1。序列图按整帧取样。角度淡出建议起点小于终点。发光设置提供 HDR 颜色，可配合 Bloom 检查光晕。
5. Shader 只有 `ParticleDecal` 颜色 Pass，采用 `SRPDefaultUnlit`、Cull Front、ZTest Always、ZWrite Off 和 SrcAlpha 混合。模板取决于目标是否有 Stencil。此材质没有手工 FSR3 遮罩 Pass。需要观察自动反应或合成效果时单独对照开启与关闭。
6. Inspector 列出当前使用该材质的活动对象。修复会替换网格或渲染器流，执行前核对名单。支持 Undo。材质实例化开关、相机深度、World 朝向和非标准网格需要自行确认。
