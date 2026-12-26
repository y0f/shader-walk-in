<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">Paste a 3D shader, walk around inside it in VRChat.<br>An early prototype: the camera swap works, the Unity tool does not exist yet.</p>

<p align="center">
  English | <a href="README.ja.md">日本語</a> | <a href="README.ko.md">한국어</a> | <a href="README.zh-CN.md">简体中文</a> | <a href="README.es.md">Español</a>
</p>

<p align="center">
  <a href="#how-it-works">How it works</a> · <a href="#results">Results</a> · <a href="#try-it">Try it</a>
</p>

## What it will do

You paste a 3D shader, for example from Shadertoy, into a window in Unity. The tool turns it into a place that you walk around in, in VR, together with others.

**There is no Unity package yet.** What exists is the hardest part: finding the camera inside a shader and putting your head in its place.

## How it works

1. A parser written in C# reads the GLSL and works out the type of every expression.
2. It finds the first `origin + direction * distance` whose direction differs per pixel. That is the camera ray.
3. It follows both parts back to where the shader's own camera ends, and puts a call there that records or replaces the ray.
4. It records how far along the ray the shader last looked. That gives depth, so that other players can later stand in front of or behind things.

## Results

Tested on 20 openly licensed shaders, picked before anyone read their code: **the camera swap worked in 14, and 11 of those also had correct depth.** Two more work after fixes made since. All details, also of what fails, are in the [results](RESULTS.md).

The test draws on the processor.

## What does not work

- Flat 2D shaders stay flat. They are refused with a message.
- Shaders with several passes, textures or sound are not supported yet.
- Shaders that march with separate numbers instead of vectors are not recognised.

## Try it

You need the .NET 9 SDK. Put `.glsl` files in `corpus/my-shaders`:

```sh
sh run.sh my-shaders    # writes the swapped shaders to out/my-shaders
```

The pictures and measurements come from `prototype/render.mjs`. It needs Node.js and, for now, a fixed version of Playwright's headless Chromium on Windows. The test shaders are not included: `prototype/select.py` picks them from the files of [shadertoys-dataset](https://github.com/Vipitis/shadertoys-dataset).

## Licence

[MPL-2.0](LICENSE). This covers the tool, not the shaders you paste. Those keep the licence of their author, and Shadertoy's default licence does not allow commercial use.

<p align="center">Made by <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
