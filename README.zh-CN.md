<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">粘贴一个 3D 着色器，在 VRChat 里走进去。<br><br><a href="https://y0f.github.io/shader-walk-in/">在浏览器中试用</a></p>

<p align="center">
  <a href="README.md">English</a> | <a href="README.ja.md">日本語</a> | <a href="README.ko.md">한국어</a> | 简体中文 | <a href="README.es.md">Español</a>
</p>

<p align="center">
  <a href="#安装">安装</a> · <a href="docs/usage.md">使用方法（英文）</a> · <a href="#工作原理">工作原理</a> · <a href="#结果">结果</a> · <a href="#路线图">路线图</a>
</p>

<p align="center">
  <img src=".github/window.png" width="800" alt="Unity 中的窗口：左侧是代码和设置，右侧是着色器">
</p>

把一个 3D 着色器（例如来自 Shadertoy）粘贴到 Unity 窗口中，它就会变成一个可以在 VR 中和其他人一起走动的地方。代码中的数值和颜色会变成滑块。

## 安装

需要使用 VRChat SDK 3.10（3.10.7 或更新版本）的世界项目。

1. 在 VRChat Creator Companion 的 `Settings > Packages > Add Repository` 中添加以下列表：
   `https://raw.githubusercontent.com/y0f/shader-walk-in/main/index.json`
2. 在那里打开你的项目，添加 **shader walk-in**。也可以把[最新版本](https://github.com/y0f/shader-walk-in/releases)的 zip 解压到 `Packages/io.github.y0f.shader-walk-in`。
3. 在 Unity 中选择 `Tools > Shader walk-in > Make a demo scene`，或选择 `Open` 来粘贴着色器。

相机、设置、纹理、速度以及从 Udon 使用的方法见[指南](docs/usage.md)（英文）。

## 工作原理

1. 用 C# 编写的解析器读取 GLSL，并推断每个表达式的类型。
2. 它寻找第一个方向随像素变化的 `origin + direction * distance`，这就是相机光线。
3. 它把起点和方向一直追溯到着色器自带相机结束的位置，并在那里插入一个调用，用来记录或替换光线。
4. 它记录着色器在光线上最后检查的距离。这就是深度，让其他玩家能正确地站在物体前面或后面。
5. 它把着色器转换为 HLSL。

## 结果

| 测试 | 结果 |
|---|---|
| 查找相机，20 个在阅读代码之前就选定的着色器 | 14 个有效，其中 11 个深度也正确 |
| 转换为 HLSL，234 个从未运行过的着色器 | 230 个与原版一致 |
| 转换带纹理的着色器，73 个从未运行过的着色器 | 73 个与原版一致 |
| 在 Unity 中，26 个找到相机的开发用着色器 | 24 个与原版一致，每只眼睛的画面和深度也都正确 |
| 在 Unity 中，11 个多通道着色器（不含会混合自身上一帧画面的） | 9 个与原版一致 |

两只眼睛的位置是在编辑器中手动设置的。世界、面板和保存功能在 VRChat 的模拟器中用一名玩家测试过。所有细节，包括失败的情况，都在[结果](RESULTS.md)（英文）中。

## 不支持的内容

- 平面的 2D 着色器不会变成立体，工具会给出提示并拒绝转换。
- 会混合自身上一帧画面的着色器（例如路径追踪）在绘制时不包含那一帧，结果往往不正确：测试的 8 个中只有 2 个与原版一致。
- 声音、视频、鼠标和键盘不起作用。
- 并非每个着色器都能找到相机。可以手动设置，但用单独的数值而不是向量来推进光线的着色器除外。
- 过重的着色器依然很重。围绕它制作世界之前，请先在窗口中测量速度。

## 路线图

只有做完并测试过的项目才会打勾。

- [x] **相机**
  - [x] 能推断类型并指出出错行的 GLSL 解析器
  - [x] 找到相机光线并换成另一条
  - [x] 读取着色器自带相机的位置、方向和视野
  - [x] 沿光线的深度
  - [x] 拒绝平面着色器
  - [x] 用 20 个未看代码就选定的着色器测试：14 个有效，其中 11 个深度也正确
  - [x] 找不到相机时可以手动设置
  - [x] 保持地平线水平；对于会移动的相机，可以选择跟着移动或站在原地
  - [x] 在 VR 中去掉固定在屏幕上的效果，例如暗角
- [x] **转换为 HLSL**
  - [x] 22 个语言测试：矩阵、结构体、数组、宏、循环
  - [x] 用 234 个从未运行过的着色器测试：230 个与原版一致
  - [x] 每个结果都给出与原版的匹配分数
  - [x] 纹理、3D 纹理和立方体贴图
  - [x] 用 73 个从未运行过的带纹理着色器测试：73 个与原版一致
  - [x] 多通道着色器：11 个中有 9 个与原版一致
  - [ ] 会混合自身上一帧画面的着色器
- [ ] **Unity 中的 VR**
  - [x] PC 上的双眼画面，支持 Unity 的两种单通道立体渲染模式
  - [x] 深度缓冲，让玩家和物体能正确地出现在前面或后面
  - [x] 镜子
  - [ ] Quest 一体机上的双眼画面
  - [ ] VRChat 相机
- [x] **设置**
  - [x] 把着色器自带的数值、颜色和开关变成滑块、取色器和复选框
  - [x] 世界大小、起始位置、时间速度和相机移动
  - [x] PC 和 Quest 各自的画质：分辨率、步数、可视距离
  - [x] 按所选帧率自动调整画质
  - [x] 世界内的设置面板，按访客保存
  - [x] 通过 Udon 控制，预设
- [ ] **Unity 工具**
  - [x] 粘贴着色器的窗口，带实时预览
  - [x] 着色器过重时在上传前发出警告
  - [x] 着色器之间的淡入淡出
  - [x] 为每个着色器保留作者和许可证
  - [ ] 所有人看到相同的时间、着色器和设置
- [ ] **1.0**
  - [x] VRChat Creator Companion 的列表
  - [x] 文档和演示场景
- [x] **网页版**
  - [x] 在浏览器中粘贴着色器并在其中走动，用链接分享
  - [ ] VR 头显

## 开发转换器

需要 .NET 9 SDK。把 `.glsl` 文件放进 `corpus/my-shaders`：

```sh
sh run.sh my-shaders    # 把替换后的着色器写入 out/my-shaders
dotnet src/Cli/bin/Release/net9.0/walkin.dll hlsl corpus/my-shaders out/my-shaders-hlsl    # 把着色器转换为 HLSL
```

图片和测量由 `prototype/render.mjs` 完成。它需要 Node.js，目前还需要 Windows 上特定版本的 Playwright 无头 Chromium。测试用的着色器不包含在内：`prototype/select.py` 会从 [shadertoys-dataset](https://github.com/Vipitis/shadertoys-dataset) 的文件中挑选。

## 许可证

[MPL-2.0](LICENSE)。它只适用于本工具，不适用于你粘贴的着色器。着色器仍遵循其作者的许可证，而 Shadertoy 的默认许可证不允许商业使用。

<p align="center">作者： <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
