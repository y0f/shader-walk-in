<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">粘贴一个 3D 着色器，在 VRChat 里走进去。<br>早期原型：相机替换已经可用，Unity 工具尚未完成。</p>

<p align="center">
  <a href="README.md">English</a> | <a href="README.ja.md">日本語</a> | <a href="README.ko.md">한국어</a> | 简体中文 | <a href="README.es.md">Español</a>
</p>

<p align="center">
  <a href="#工作原理">工作原理</a> · <a href="#结果">结果</a> · <a href="#路线图">路线图</a> · <a href="#试一试">试一试</a>
</p>

## 目标

把一个 3D 着色器（例如来自 Shadertoy）粘贴到 Unity 窗口中，工具会把它变成一个可以在 VR 中和其他人一起走动的地方。

**目前还没有 Unity 包。** 目前可用的部分是找到并替换着色器内部的相机，以及把着色器转换为 Unity 使用的语言 HLSL。

## 工作原理

1. 用 C# 编写的解析器读取 GLSL，并推断每个表达式的类型。
2. 它寻找第一个方向随像素变化的 `origin + direction * distance`，这就是相机光线。
3. 它把起点和方向一直追溯到着色器自带相机结束的位置，并在那里插入一个调用，用来记录或替换光线。
4. 它记录着色器在光线上最后检查的距离。这就是深度，以后其他玩家就能正确地站在物体前面或后面。
5. 它把着色器转换为 HLSL。

## 结果

我们用 20 个开放许可的着色器做了测试，这些着色器在阅读代码之前就已选定。**相机替换在 14 个中有效，其中 11 个的深度也正确。** 之后的修复又让 2 个可以工作。所有细节，包括失败的情况，都在[结果](RESULTS.md)（英文）中。

**转换为 HLSL：** 在 234 个从未运行过的着色器中，230 个与原版画面一致。3 个需要纹理，1 个略低于标准。

上述测试画面由 CPU 绘制。**在 Unity 中**，26 个找到相机的开发用着色器里有 24 个与原版一致，每只眼睛的画面和深度也都正确。

## 不支持的内容

- 平面的 2D 着色器不会变成立体，工具会给出提示并拒绝转换。
- 暂不支持使用多个通道、纹理或声音的着色器。
- 无法识别用单独的数值而不是向量来推进光线的着色器。

## 路线图

只有做完并测试过的项目才会打勾。

- [ ] **相机**
  - [x] 能推断类型并指出出错行的 GLSL 解析器
  - [x] 找到相机光线并换成另一条
  - [x] 读取着色器自带相机的位置、方向和视野
  - [x] 沿光线的深度
  - [x] 拒绝平面着色器
  - [x] 用 20 个未看代码就选定的着色器测试：14 个有效，其中 11 个深度也正确
  - [ ] 找不到相机时可以手动设置
  - [ ] 保持地平线水平；对于会移动的相机，可以选择跟着移动或站在原地
  - [ ] 在 VR 中去掉固定在屏幕上的效果，例如暗角
- [ ] **转换为 HLSL**
  - [x] 22 个语言测试：矩阵、结构体、数组、宏、循环
  - [x] 用 234 个从未运行过的着色器测试：230 个与原版一致
  - [x] 每个结果都给出与原版的匹配分数
  - [ ] 纹理和立方体贴图
- [ ] **Unity 中的 VR**
  - [ ] 双眼画面：PC 上支持 Unity 的两种单通道立体渲染模式，Quest 一体机上支持多视图（multiview）
  - [x] 深度缓冲，让玩家和物体能正确地出现在前面或后面
  - [ ] 镜子和 VRChat 相机
- [ ] **设置**
  - [ ] 把着色器自带的数值、颜色和开关变成滑块、取色器和复选框
  - [ ] 世界大小、起始位置、时间速度和相机移动
  - [ ] 按设备设置画质：分辨率、步数、可视距离、抗锯齿
  - [ ] 按所选帧率自动调整画质
  - [ ] 世界内的设置面板，按访客保存
  - [ ] 通过 Udon 和动画控制，预设
- [ ] **Unity 工具**
  - [ ] 粘贴着色器的窗口，带实时预览
  - [ ] 着色器过重时在上传前发出警告
  - [ ] 时间同步，以及着色器之间的变形过渡
  - [ ] 为每个着色器保留作者和许可证
- [ ] **1.0：** 通过 VRChat Creator Companion 安装、文档
- [ ] **1.0 之后：** 多通道着色器、网页版

## 试一试

需要 .NET 9 SDK。把 `.glsl` 文件放进 `corpus/my-shaders`：

```sh
sh run.sh my-shaders    # 把替换后的着色器写入 out/my-shaders
dotnet src/Cli/bin/Release/net9.0/walkin.dll hlsl corpus/my-shaders out/my-shaders-hlsl    # 把着色器转换为 HLSL
```

图片和测量由 `prototype/render.mjs` 完成。它需要 Node.js，目前还需要 Windows 上特定版本的 Playwright 无头 Chromium。测试用的着色器不包含在内：`prototype/select.py` 会从 [shadertoys-dataset](https://github.com/Vipitis/shadertoys-dataset) 的文件中挑选。

## 许可证

[MPL-2.0](LICENSE)。它只适用于本工具，不适用于你粘贴的着色器。着色器仍遵循其作者的许可证，而 Shadertoy 的默认许可证不允许商业使用。

<p align="center">作者： <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
