<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">Paste a 3D shader, walk around inside it in VRChat.<br>An early prototype: the camera swap works, the Unity tool does not exist yet.</p>

<p align="center">
  English | <a href="README.ja.md">日本語</a> | <a href="README.ko.md">한국어</a> | <a href="README.zh-CN.md">简体中文</a> | <a href="README.es.md">Español</a>
</p>

<p align="center">
  <a href="#how-it-works">How it works</a> · <a href="#results">Results</a> · <a href="#roadmap">Roadmap</a> · <a href="#try-it">Try it</a>
</p>

## What it will do

You paste a 3D shader, for example from Shadertoy, into a window in Unity. The tool turns it into a place that you walk around in, in VR, together with others.

**There is no Unity package yet.** What works so far is finding and replacing the camera inside a shader, and converting shaders to HLSL, the language Unity uses.

## How it works

1. A parser written in C# reads the GLSL and works out the type of every expression.
2. It finds the first `origin + direction * distance` whose direction differs per pixel. That is the camera ray.
3. It follows both parts back to where the shader's own camera ends, and puts a call there that records or replaces the ray.
4. It records how far along the ray the shader last looked. That gives depth, so that other players can later stand in front of or behind things.
5. It converts the shader to HLSL.

## Results

Tested on 20 openly licensed shaders, picked before anyone read their code: **the camera swap worked in 14, and 11 of those also had correct depth.** Two more work after fixes made since. All details, also of what fails, are in the [results](RESULTS.md).

**Conversion to HLSL:** 230 of 234 shaders it had never been run on match the original picture. Three need textures, one falls just short.

These tests draw on the processor. **In Unity**, 24 of the 26 development shaders with a camera match the original, with the right picture and depth for each eye.

## What does not work

- Flat 2D shaders stay flat. They are refused with a message.
- Shaders with several passes, textures or sound are not supported yet.
- Shaders that march with separate numbers instead of vectors are not recognised.

## Roadmap

A box is ticked once it is built and tested.

- [ ] **Camera**
  - [x] GLSL parser with types, and errors that name the line
  - [x] Find the camera ray and put another one in its place
  - [x] Read the shader's own position, direction and field of view
  - [x] Depth along the ray
  - [x] Refuse flat shaders
  - [x] Blind test on 20 shaders: 14 work, 11 with depth
  - [ ] Set the camera by hand when it is not found
  - [ ] Level horizon, and a choice for moving cameras: ride along or stand still
  - [ ] Keep effects that are fixed to the screen, such as vignettes, out of VR
- [ ] **Conversion to HLSL**
  - [x] 22 language tests: matrices, structs, arrays, macros, loops
  - [x] Blind test on 234 shaders: 230 match the original
  - [x] A match score against the original for every result
  - [ ] Textures and cubemaps
- [ ] **VR in Unity**
  - [ ] Both eyes, in both of Unity's single-pass modes on PC and in multiview on a standalone Quest
  - [x] Depth buffer, so that players and objects can be in front of and behind things
  - [ ] Mirrors and the VRChat camera
- [ ] **Settings**
  - [ ] The shader's own numbers, colours and switches as sliders, colour pickers and checkboxes
  - [ ] World size, start position, time speed and camera movement
  - [ ] Quality per device: resolution, steps, view distance, antialiasing
  - [ ] Automatic quality for a chosen frame rate
  - [ ] Settings panel in the world, saved per visitor
  - [ ] Control from Udon and animations, presets
- [ ] **Unity tool**
  - [ ] Window to paste a shader, with a live preview
  - [ ] Warning before upload when a shader is too heavy
  - [ ] Synced time, and morphing between shaders
  - [ ] Author and licence kept with every shader
- [ ] **1.0:** install through the VRChat Creator Companion, documentation
- [ ] **After 1.0:** shaders with several passes, a web version

## Try it

You need the .NET 9 SDK. Put `.glsl` files in `corpus/my-shaders`:

```sh
sh run.sh my-shaders    # writes the swapped shaders to out/my-shaders
dotnet src/Cli/bin/Release/net9.0/walkin.dll hlsl corpus/my-shaders out/my-shaders-hlsl    # converts shaders to HLSL
```

The pictures and measurements come from `prototype/render.mjs`. It needs Node.js and, for now, a fixed version of Playwright's headless Chromium on Windows. The test shaders are not included: `prototype/select.py` picks them from the files of [shadertoys-dataset](https://github.com/Vipitis/shadertoys-dataset).

## Licence

[MPL-2.0](LICENSE). This covers the tool, not the shaders you paste. Those keep the licence of their author, and Shadertoy's default licence does not allow commercial use.

<p align="center">Made by <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
