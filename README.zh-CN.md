<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">粘贴一个 3D 着色器，在 VRChat 中走进去。<br><a href="https://y0f.github.io/shader-walk-in/">在浏览器中试用</a></p>

<p align="center">
  <a href="README.md">English</a> | <a href="README.ja.md">日本語</a> | <a href="README.ko.md">한국어</a> | 简体中文 | <a href="README.es.md">Español</a>
</p>

<p align="center">
  <img src=".github/vrchat.png" width="960" alt="VRChat 画面：环绕四周的柱厅、能看到洞穴的窗口、拿在手里的小岛">
</p>

把 3D 着色器的代码（例如来自 Shadertoy）粘贴到 Unity 窗口中，然后选择它在世界里的显示方式：

- **Whole world（整个世界）：** 着色器环绕在你四周，你可以在其中走动。
- **Window（窗口）：** 在你自己的世界里放一个框，框后面是着色器的世界，例如房间窗外的景色或画廊里的画。
- **Model in a box（盒中模型）：** 把着色器相机所看的东西变成一个物体，可以放在桌上，也可以拿在手里。

代码中的数值和颜色会变成面板上的滑块。世界里的所有人在同一时刻看到同样的画面，画质会根据每位访客的运行速度自动调整。

## 安装

需要使用 VRChat SDK 3.10（3.10.7 或更新版本）的世界项目。

1. 在 VRChat Creator Companion 的 `Settings > Packages > Add Repository` 中添加以下列表：
   `https://raw.githubusercontent.com/y0f/shader-walk-in/main/index.json`
2. 在那里打开你的项目，添加 **shader walk-in**。也可以把[最新版本](https://github.com/y0f/shader-walk-in/releases)的 zip 解压到 `Packages/io.github.y0f.shader-walk-in`。
3. 在 Unity 中选择 `Tools > Shader walk-in > Make a demo scene`，或选择 `Open` 来粘贴着色器。

相机、纹理、速度、预设以及从 Udon 使用的方法见[指南](docs/usage.md)（英文）。

## 工作原理

它读取 GLSL，找到相机光线，并分别用玩家的左右眼取而代之。着色器在光线上最后检查的距离就是深度，因此玩家和物体能正确地站在前面或后面。结果会写成 Unity 使用的 HLSL 着色器。

在 234 个从未运行过的着色器中，有 230 个转换后画面与原版一致。在阅读代码之前就选定的 20 个中，有 14 个找到了相机。找不到时可以手动设置。所有测量数据都在[结果](RESULTS.md)（英文）中。

在 VRChat 中的测试使用了 Keith Bradner 的虚拟 SteamVR 头显 [driver_asvr](https://github.com/keithbradner/driver_asvr)。

## 限制

- 平面的 2D 着色器没有可以走进去的空间，因此会被拒绝。
- 会混合自身上一帧画面的着色器（例如路径追踪）在绘制时不包含那一帧，结果往往不正确。
- 声音、视频、鼠标和键盘输入不起作用。
- 过重的着色器依然很重。窗口可以测量速度，并在上传前给出警告。

## 路线图

- [x] 相机、深度以及到 HLSL 的转换
- [x] 纹理和多通道着色器
- [x] 整个世界、窗口和盒中模型
- [x] 设置面板、预设以及从 Udon 控制
- [x] 所有人看到相同的着色器、设置和时间
- [x] 镜子和 VRChat 相机
- [x] 浏览器版本

## 许可证

[MPL-2.0](LICENSE)。它只适用于本工具，不适用于你粘贴的着色器。着色器仍遵循其作者的许可证，而 Shadertoy 的默认许可证不允许商业使用。如需参与转换器本身的开发，请看[开发说明](docs/development.md)（英文）。

<p align="center">作者： <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
