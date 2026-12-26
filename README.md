# Shader walk-in

The goal: paste a 3D shader, for example from Shadertoy, and walk around inside it in VRChat.

**This is an early prototype.** There is no Unity package yet. What exists is the hardest part: finding the camera inside a shader and handing it over, so that your head can take its place.

## How the camera swap works

1. `src/Core` parses the GLSL and works out the type of every expression.
2. It finds the first `origin + direction * distance` whose direction differs per pixel: the camera ray.
3. It follows both parts back to where the shader's own camera ends, and puts a call there that can record or replace the ray.
4. It records how far along the ray the shader last looked, which gives a depth.

Flat shaders have no camera ray and are refused with a message. Shaders that march with separate floats instead of vectors are not supported.

## Try it

Needs the .NET 9 SDK. The test pictures also need Node.js, Python with Pillow and Playwright's headless Chromium. `prototype/render.mjs` currently expects that Chromium at a fixed version on Windows.

```sh
sh run.sh <set>                      # corpus/<set>/*.glsl -> out/<set>
cd prototype && npm install && cd ..
node prototype/render.mjs <set>      # draws before and after, and measures the difference
python prototype/sheet.py <set>      # puts the pictures on sheets
```

The shaders used for testing are not included. `prototype/select.py` picks them from the annotated files in [Vipitis/shadertoys-dataset](https://github.com/Vipitis/shadertoys-dataset). The rules for judging the prototype are in [RESULTS.md](RESULTS.md); the final test has not been run yet.
