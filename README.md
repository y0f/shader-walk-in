<p align="center">
  <img src=".github/logo.svg" width="176" alt="shader walk-in">
</p>

<h1 align="center">shader walk-in</h1>

<p align="center">Paste a 3D shader, walk around inside it in VRChat.<br><a href="https://y0f.github.io/shader-walk-in/">Try it in your browser</a></p>

<p align="center">
  English | <a href="README.ja.md">日本語</a> | <a href="README.ko.md">한국어</a> | <a href="README.zh-CN.md">简体中文</a> | <a href="README.es.md">Español</a>
</p>

<p align="center">
  <img src=".github/vrchat.png" width="960" alt="In VRChat: a hall of pillars around you, a window into a cave, and an island held in a hand">
</p>

Paste the code of a 3D shader, for example from Shadertoy, into a window in Unity, and choose how it is shown in your world:

- **Whole world:** the shader is everywhere around you, and you walk through it.
- **Window:** a frame in your own world with the world of the shader behind it, such as the view from a room or a picture in a gallery.
- **Model in a box:** what the camera of the shader looks at, as an object on a table or in somebody's hand.

The numbers and colours in the code become sliders on a panel. Everybody in the world sees the same shader at the same moment, and the quality adjusts itself to the speed of each visitor.

## Install

You need a world project with VRChat SDK 3.10.7 or a later 3.10 version.

1. In the VRChat Creator Companion, add this listing under `Settings > Packages > Add Repository`:
   `https://raw.githubusercontent.com/y0f/shader-walk-in/main/index.json`
2. Open your project there and add **shader walk-in**. Or unpack the zip of the [latest release](https://github.com/y0f/shader-walk-in/releases) into `Packages/io.github.y0f.shader-walk-in`.
3. In Unity, choose `Tools > Shader walk-in > Make a demo scene`, or `Open` to paste a shader.

The [guide](docs/usage.md) covers the camera, textures, speed, presets and use from Udon.

## How it works

It reads the GLSL, finds the camera ray and puts the eye of the player in its place, for each eye. The last distance that the shader looked at along the ray becomes the depth, so players and objects can stand in front of and behind things. The result is written as an HLSL shader for Unity.

Of 234 shaders it had never been run on, 230 give the same picture after conversion. Of 20 picked before anyone read their code, the camera was found in 14. When it is not found, you can set it by hand. All measurements are in the [results](RESULTS.md).

Tested in VRChat with [driver_asvr](https://github.com/keithbradner/driver_asvr), a virtual SteamVR headset by Keith Bradner.

## Limits

- Flat 2D shaders are refused, there is nothing to walk into.
- Shaders that mix with their own last picture, such as path tracers, are drawn without it and often look wrong.
- Sound, video, mouse and keyboard inputs do nothing.
- A heavy shader stays heavy. The window measures it, and warns before you upload.

## Roadmap

- [x] Camera, depth and conversion to HLSL
- [x] Textures and shaders with several passes
- [x] Whole world, window and model in a box
- [x] Settings panel, presets and control from Udon
- [x] Same shader, settings and time for everybody
- [x] Mirrors and the VRChat camera
- [x] Version for the browser

## Licence

[MPL-2.0](LICENSE). This covers the tool, not the shaders you paste. Those keep the licence of their author, and Shadertoy's default licence does not allow commercial use. To work on the converter itself, see [development](docs/development.md).

<p align="center">Made by <a href="https://github.com/y0f">y0f</a> (jonathan)</p>
