<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">粘贴一个 3D 着色器，在 VRChat 里走进去。<br>早期原型：相机替换已经可用，Unity 工具尚未完成。</p>

<p align="center">
  <a href="README.md">English</a> | <a href="README.ja.md">日本語</a> | <a href="README.ko.md">한국어</a> | 简体中文 | <a href="README.es.md">Español</a>
</p>

<p align="center">
  <a href="#工作原理">工作原理</a> · <a href="#结果">结果</a> · <a href="#试一试">试一试</a>
</p>

## 目标

把一个 3D 着色器（例如来自 Shadertoy）粘贴到 Unity 窗口中，工具会把它变成一个可以在 VR 中和其他人一起走动的地方。

**目前还没有 Unity 包。** 现有的是最难的部分：找到着色器内部的相机，并用你的头部取代它。

## 工作原理

1. 用 C# 编写的解析器读取 GLSL，并推断每个表达式的类型。
2. 它寻找第一个方向随像素变化的 `origin + direction * distance`，这就是相机光线。
3. 它把起点和方向一直追溯到着色器自带相机结束的位置，并在那里插入一个调用，用来记录或替换光线。
4. 它记录着色器在光线上最后检查的距离。这就是深度，以后其他玩家就能正确地站在物体前面或后面。

## 结果

我们用 20 个开放许可的着色器做了测试，这些着色器在阅读代码之前就已选定。**相机替换在 14 个中有效，其中 11 个的深度也正确。** 之后的修复又让 2 个可以工作。所有细节，包括失败的情况，都在[结果](RESULTS.md)（英文）中。

## 不支持的内容

- 平面的 2D 着色器不会变成立体，工具会给出提示并拒绝转换。
- 暂不支持使用多个通道、纹理或声音的着色器。
- 无法识别用单独的数值而不是向量来推进光线的着色器。

## 试一试

需要 .NET 9 SDK。把 `.glsl` 文件放进 `corpus/my-shaders`：

```sh
sh run.sh my-shaders    # 把替换后的着色器写入 out/my-shaders
```

图片和测量由 `prototype/render.mjs` 完成。它需要 Node.js，目前还需要 Windows 上特定版本的 Playwright 无头 Chromium。测试用的着色器不包含在内：`prototype/select.py` 会从 [shadertoys-dataset](https://github.com/Vipitis/shadertoys-dataset) 的文件中挑选。

## 许可证

[MPL-2.0](LICENSE)。它只适用于本工具，不适用于你粘贴的着色器。着色器仍遵循其作者的许可证，而 Shadertoy 的默认许可证不允许商业使用。

<p align="center">作者： <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
