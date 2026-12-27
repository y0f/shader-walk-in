<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">Paste a 3D shader, walk around inside it in VRChat.<br><br><a href="https://y0f.github.io/shader-walk-in/">Try it in your browser</a></p>

<p align="center">
  English | <a href="README.ja.md">日本語</a> | <a href="README.ko.md">한국어</a> | <a href="README.zh-CN.md">简体中文</a> | <a href="README.es.md">Español</a>
</p>

<p align="center">
  <a href="#install">Install</a> · <a href="docs/usage.md">How to use it</a> · <a href="#how-it-works">How it works</a> · <a href="#results">Results</a> · <a href="#roadmap">Roadmap</a>
</p>

<p align="center">
  <img src=".github/window.png" width="800" alt="The window in Unity: code and settings on the left, the shader on the right">
</p>

You paste a 3D shader, for example from Shadertoy, into a window in Unity. It becomes a place that you walk around in, in VR, together with others. The numbers and colours in the code become sliders.

## Install

You need a world project with VRChat SDK 3.10.7 or a later 3.10 version.

1. Add this listing to the VRChat Creator Companion, under `Settings > Packages > Add Repository`:
   `https://raw.githubusercontent.com/y0f/shader-walk-in/main/index.json`
2. Open your project there and add **shader walk-in**. Or unpack the zip of the [latest release](https://github.com/y0f/shader-walk-in/releases) into `Packages/io.github.y0f.shader-walk-in`.
3. In Unity, choose `Tools > Shader walk-in > Make a demo scene`, or `Open` to paste a shader.

The [guide](docs/usage.md) explains the rest: camera, settings, textures, speed and use from Udon.

## How it works

1. A parser written in C# reads the GLSL and works out the type of every expression.
2. It finds the first `origin + direction * distance` whose direction differs per pixel. That is the camera ray.
3. It follows both parts back to where the shader's own camera ends, and puts a call there that records or replaces the ray.
4. It records how far along the ray the shader last looked. That gives depth, so that other players can stand in front of or behind things.
5. It converts the shader to HLSL.

## Results

| Test | Result |
|---|---|
| Finding the camera, 20 shaders picked before anyone read their code | 14 work, 11 of those also with depth |
| Conversion to HLSL, 234 shaders it had never been run on | 230 match the original |
| Conversion with textures, 73 shaders it had never been run on | 73 match the original |
| In Unity, 26 development shaders with a camera | 24 match the original, with the right picture and depth for each eye |
| In Unity, 11 shaders with several passes, without those that mix with their own last picture | 9 match the original |

The two eyes were set up by hand in the editor. World, panel and saving were tested in VRChat's simulator with one player. All details, also of what fails, are in the [results](RESULTS.md).

## What does not work

- Flat 2D shaders stay flat. They are refused with a message.
- Shaders that mix with their own last picture, such as path tracers, are drawn without it, which often looks wrong. Of 8 tested, 2 match the original.
- Sound, video, mouse and keyboard do nothing.
- The camera is not found in every shader. You can set it by hand, unless the shader marches with separate numbers instead of vectors.
- Heavy shaders stay heavy. Measure them in the window before you build a world around one.

## Roadmap

A box is ticked once it is built and tested.

- [x] **Camera**
  - [x] GLSL parser with types, and errors that name the line
  - [x] Find the camera ray and put another one in its place
  - [x] Read the shader's own position, direction and field of view
  - [x] Depth along the ray
  - [x] Refuse flat shaders
  - [x] Blind test on 20 shaders: 14 work, 11 with depth
  - [x] Set the camera by hand when it is not found
  - [x] Level horizon, and a choice for moving cameras: ride along or stand still
  - [x] Keep effects that are fixed to the screen, such as vignettes, out of VR
- [x] **Conversion to HLSL**
  - [x] 22 language tests: matrices, structs, arrays, macros, loops
  - [x] Blind test on 234 shaders: 230 match the original
  - [x] A match score against the original for every result
  - [x] Textures, 3D textures and cubemaps
  - [x] Blind test on 73 shaders with textures: 73 match the original
  - [x] Shaders with several passes: 9 of 11 match the original
  - [ ] Shaders that mix with their own last picture
- [ ] **VR in Unity**
  - [x] Both eyes, in both of Unity's single-pass modes on PC
  - [x] Depth buffer, so that players and objects can be in front of and behind things
  - [x] Mirrors
  - [ ] Both eyes on a standalone Quest
  - [ ] The VRChat camera
- [x] **Settings**
  - [x] The shader's own numbers, colours and switches as sliders, colour pickers and checkboxes
  - [x] World size, start position, time speed and camera movement
  - [x] Quality for PC and Quest: resolution, steps, view distance
  - [x] Automatic quality for a chosen frame rate
  - [x] Settings panel in the world, saved per visitor
  - [x] Control from Udon, presets
- [ ] **Unity tool**
  - [x] Window to paste a shader, with a live preview
  - [x] Warning before upload when a shader is too heavy
  - [x] Fading between shaders
  - [x] Author and licence kept with every shader
  - [ ] The same time, shader and settings for everybody
- [ ] **1.0**
  - [x] Listing for the VRChat Creator Companion
  - [x] Documentation and a demo scene
- [x] **Web version**
  - [x] Paste a shader and walk around in it in the browser, share it as a link
  - [ ] In a headset

## Work on the converter

You need the .NET 9 SDK. Put `.glsl` files in `corpus/my-shaders`:

```sh
sh run.sh my-shaders    # writes the swapped shaders to out/my-shaders
dotnet src/Cli/bin/Release/net9.0/walkin.dll hlsl corpus/my-shaders out/my-shaders-hlsl    # converts shaders to HLSL
```

The website is in `web`. `dotnet publish web -c Release -o out/web` builds it, and any server for static files can serve `out/web/wwwroot`.

The pictures and measurements come from `prototype/render.mjs`. It needs Node.js and, for now, a fixed version of Playwright's headless Chromium on Windows. The test shaders are not included: `prototype/select.py` picks them from the files of [shadertoys-dataset](https://github.com/Vipitis/shadertoys-dataset).

## Licence

[MPL-2.0](LICENSE). This covers the tool, not the shaders you paste. Those keep the licence of their author, and Shadertoy's default licence does not allow commercial use.

<p align="center">Made by <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
