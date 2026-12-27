# Step 1: the camera swap

## Rules, fixed before the gate set was run or read

The gate set is 20 shaders, drawn by `prototype/select.py` from metadata only. The swap was written and tuned on the dev set.
The first run over the gate set counts. Fixes made after it are reported separately and do not change the verdict.

**The camera works** when, measured by `prototype/render.mjs` at 192 x 108:
- the swapped shader, seen from its own camera, matches the original in at least 90% of the pixels;
- after turning the head 26 degrees, at least 85% of the overlapping pixels keep their colour;
- moving the head sideways changes at least 2% of the picture.

**Depth works** when at least 10% of the picture has a depth, and after moving sideways at least 80% of the near points are where that depth says.

The pictures are looked at as well. A picture can overrule the numbers in both directions, but in favour of the swap only when the
difference comes from something fixed to the screen (vignette, overlay, background), overall brightness, or fog without a surface.
Every overruling is listed.

A shader is replaced only if its original does not draw here or shows no 3D scene.

## Outcome, 26 December 2026

**14 of 20: the camera swap works, 11 of those also with depth.** That is one short of the 15 set for a fully automatic tool, so the tool gets a step in which you set the camera yourself when the automatic way fails.

This tests the swap in GLSL, drawn on the processor. The conversion to HLSL, Unity and a headset are not part of it.

| Shader | First run | Remarks |
|---|---|---|
| [4styzM](https://www.shadertoy.com/view/4styzM) | works, depth | |
| [Msc3zN](https://www.shadertoy.com/view/Msc3zN) | works, depth | |
| [WtGXDD](https://www.shadertoy.com/view/WtGXDD) | works, depth | |
| [XdlcWf](https://www.shadertoy.com/view/XdlcWf) | works, depth | |
| [XljGDz](https://www.shadertoy.com/view/XljGDz) | works, depth | |
| [XllGzN](https://www.shadertoy.com/view/XllGzN) | works, depth | |
| [ctXXR2](https://www.shadertoy.com/view/ctXXR2) | works, depth | |
| [stfGDn](https://www.shadertoy.com/view/stfGDn) | works, depth | |
| [tdjSD1](https://www.shadertoy.com/view/tdjSD1) | works, depth | |
| [wtjSDW](https://www.shadertoy.com/view/wtjSDW) | works, depth | |
| [4tKBRy](https://www.shadertoy.com/view/4tKBRy) | works, depth | replaces XdVXzw, whose original does not compile here |
| [MdSSWR](https://www.shadertoy.com/view/MdSSWR) | works, no depth | |
| [WtscW4](https://www.shadertoy.com/view/WtscW4) | works, no depth | the shader turns the ray again after the swap |
| [fslyDf](https://www.shadertoy.com/view/fslyDf) | works, no depth | |
| [ldfGzM](https://www.shadertoy.com/view/ldfGzM) | fails | the numbers passed it, the picture did not: the "up" vector was taken for the eye. Fixed afterwards |
| [DsjfzV](https://www.shadertoy.com/view/DsjfzV) | fails | a point on a curve was taken for the ray. Fixed afterwards |
| [WtlcDj](https://www.shadertoy.com/view/WtlcDj) | fails | looks right, but too little of this dark scene moves to pass the rule |
| [3s2GDt](https://www.shadertoy.com/view/3s2GDt) | fails | the shape is right, the box is too dark: the shader computes `1 / direction` before the swap |
| [XsXXWS](https://www.shadertoy.com/view/XsXXWS) | fails | a strongly bent lens |
| [wlBXWK](https://www.shadertoy.com/view/wlBXWK) | fails | the light of the surface is computed before the camera ray, and is mistaken for it |

With the two fixes it is 16 of 20. That number is not a blind test any more.

The replacement is the next unseen shader in the order of `select.py` by an author who is in neither set.

On the dev set, which the swap was tuned on, 21 of 30 pass by the numbers, 18 of those with depth. Two of the 30 are flat shaders.

## Flat shaders, also 26 December 2026

Run over the 855 openly licensed shaders in the data that have one pass and no inputs. All of them parse. 281 are tagged 2D. At first 54 of those were
accepted as 3D, mostly because `colour + glow * amount` has the same shape as a ray. Outside a loop, a ray now needs a direction that was normalized,
and must not be added to itself. That leaves 18, and the pictures show that most of those do draw a 3D scene.

Of the 195 shaders tagged 3D, 14 are refused, which was 9 before this change. The verdicts on the gate and dev sets stayed the same.

# Step 2: conversion to HLSL

## Rules, fixed before the converter was written

- **Compiler and drawing:** Microsoft's own HLSL compiler (`d3dcompiler_47.dll`, `ps_5_0`) and Direct3D 11 on the processor (WARP). Unity is not part of this test.
- **Original:** the GLSL in headless Chromium, at 192 x 108 and `iTime` 4.
- **A small test passes** when the original draws white and the converted shader draws white.
- **A shader matches** when at least 90% of its pixels differ less than 6% from the original at that pixel or one of its 8 neighbours.
- A shader counts only if its original compiles and draws in time.
- **Blind set:** 255 of the 855 openly licensed shaders with one pass and no inputs, picked by a hash of their id and put away before the converter was written.
  The other 600 are for development. The first run over the blind set counts.

## Outcome, 26 December 2026

**230 of 234 match**, on shaders the converter had never been run on. This tests the conversion of the original shaders, without the camera swap.

The blind set had a mistake: 21 of its 255 shaders were also in the sets of step 1, and most of those were used while building the converter.
They are left out above. With them it is 251 of 255.

| Shader | Result | Reason |
|---|---|---|
| [lsySD1](https://www.shadertoy.com/view/lsySD1) | 89.3%, just under the 90% | the two originals agree in only 87.0% |
| [msKyDR](https://www.shadertoy.com/view/msKyDR) | refused | textures were not supported then |
| [MsXfD7](https://www.shadertoy.com/view/MsXfD7) | refused | textures were not supported then |
| [wtB3Rz](https://www.shadertoy.com/view/wtB3Rz) | refused | textures were not supported then |

- **Two originals:** every original was drawn twice in Chromium, with SwiftShader and with Direct3D on WARP. Matching one of them is enough. In 24 of the 234 they differ from each other.
- **Weak matches:** 44 of the 230 are so plain that a single colour would match as well.
- **Language tests:** all 22 pass, and so do 150 written later.
- **Development set:** 596 of 598 match, the other two need textures. The converter was built on these.

# Textures, 26 December 2026

Shaders with one pass that read a noise texture, a 3D texture or a cubemap. Same rules as step 2, with test textures made for it: the ones of Shadertoy are not used.
78 shaders were for development. Another 75 were put away before the work started, and the first run over those counts.

**73 of 73 match.** The originals of the other two do not compile with the kind of texture that they are given.

- **Weak matches:** 13 of the 73 are so plain that a single colour would match as well. In 5 the two originals differ from each other.
- **Development set:** 74 of 74 match, the originals of the other 4 do not compile.
- The 5 shaders that step 2 refused for their textures now match too. That is not a blind test.
- **A guess:** a cubemap and a 3D texture look the same in GLSL. When the guess is wrong you choose it in the window.

# Step 3: Unity

26 December 2026, Unity 2022.3.22f1, built-in pipeline, linear colours, a desktop graphics card. The 26 shaders of the development set whose camera is found, so this is not a blind test.
The generated shader is the swapped and converted shader on the inside of a box.

- **Compiling:** all 26 compile for PC (one eye, instanced and side by side) and for Quest (multiview, on Vulkan and OpenGL ES). Shaders with a planted error in one of those are refused in that one only.
- **Picture:** from the shader's own camera, 24 of 26 match the original by the rule of step 2. The other two, ldG3R3 and lsKXDW, already failed in step 1. This is with the effects that are fixed to the screen. Without those, as in VR, 4lsXzj and MtKyD1 look different on purpose.
- **Both eyes:** picture and depth of each eye equal those of a plain camera at the place of that eye, in both PC modes. The two eyes were set up by hand in the editor, without a headset.
- **Depth:** on a ball and a floor whose distance is known exactly, half of the pixels up to 28 m away are within 0.13 mm, and 99% within 0.8% of their distance. A sky is behind everything.
- **Mirrors:** of the solid pixels seen in a mirror, 99.9% have a depth within 2% at 1 m, and 97.9% at 4 m.
- **Lower resolution:** drawn as a picture at half the resolution, 92% of the pixels keep their colour and 97% of the solid ones their depth within 2%.
- **Speed**, two eyes of 2064 x 2208: 24 of 26 take less than 11 ms, which is 90 fps. The slowest takes 60 ms.
- **Textures:** 42 of the 78 development shaders have a camera that is found. All 42 compile for PC and Quest. 26 of them use no cubemap, and 21 of those match the original.

# Step 4: the package

Tested in a world project with VRChat SDK 3.10.7, in VRChat's simulator with one player, and by installing the zip in an empty project.

- The Udon script compiles. Sliders, colours, presets, time, fading, riding along and the lower resolution do what they should.
- Quality is saved for the visitor and read back.
- Data as it arrives for somebody who joins later gives the same shader, settings and time. This was simulated here. Step 7 has two real players.
- The automatic quality was run against five made-up headsets. It settles, and goes back to full quality when the shader is not what makes the world slow.
- The upload check gives a warning for a shader that is too heavy, and none for the demo scene. No world was uploaded.

# Step 5: several passes

`prototype/select_passes.py` takes every openly licensed 3D shader of the data with a buffer and without a cubemap pass. Those are only 19: 10 to develop on and 9 kept apart. The rules for choosing them were fixed before the support was written.
Every original runs for 30 steps in the browser, and the pass that the tool took as the place is compared with the same step in Unity, at 192 x 108, by the rule of step 2.

| | Shaders | Match |
|---|---|---|
| Development | 8 | 6 |
| Kept apart | 3 | 3 |
| Mix with their own last picture, both halves | 8 | 2 |

- The first run over the half that was kept apart showed 2 of 3. The third, 3dsBWX, differed because the test itself looked from the place of the camera at second 0. After correcting the test it matches. The tool was not changed.
- **fttyzM** shows the same scene, but the original averages several rays per pixel for its thin lines. **wtsfDM** packs its camera into the bits of a number that Direct3D rounds to zero, and is refused.
- Shaders that mix with their own last picture get black instead of it. 2 of the 8 match, one of which is nearly black. 2 are refused because the wrong ray was taken for the camera, 2 are too dark or grainy, and for the last 2 the two originals do not match each other either.
- All 16 that are drawn compile for the Quest, buffers included.
- In VRChat's simulator the buffers go on with the time, stand still when the time does, follow the settings, and wait while another shader is shown.

**The build for the Quest:** with the project set to Android, the script compiles with its Quest values and passes the same tests in the simulator, except for one: the simulator keeps no saved data there, so saving on a Quest is not tested. Both test scenes build as scene bundles for PC and Android. The Android ones were not run on a device.

**The VRChat camera**, with the signal that VRChat gives set by hand: from another place than the head, and while the headset draws at half resolution, the photo equals a picture drawn directly.

# Step 6: the website

`prototype/web.mjs` opens the website in Chromium and compares shaders with their originals by the rule of step 2, seen from the shader's own camera.

- Of the 30 development shaders, the camera is found in 26, and 24 of those match. The two that do not, ldG3R3 and lsKXDW, are the same two as in Unity.
- In a made-up headset with two different eyes, a ball of known size and place is in the right pixel for each eye.
- WebGL does not allow a number that can change inside a `const`. In 4 of the 26 the numbers are therefore built in, and moving a slider converts the shader again.

# Step 7: in VRChat

27 December 2026. A local test world in the PC version of VRChat, with [driver_asvr](https://github.com/keithbradner/driver_asvr) as a virtual SteamVR headset: 1024 x 1024 pixels for each eye, 90 degrees wide. Pictures of both eyes were compared with where every pixel should be, from the depth of the place itself. Time stood still unless the shader itself is about movement.

| | Pixels in the right place |
|---|---|
| Turning the head in six directions, both eyes | 99.7 to 99.9% |
| The left eye moved to where the right eye is, equal to the right eye: Hall, Cave, Lake | 99.9 to 100% |
| The same for Rain, which has moving water | 97.8%, and 97.4% between two pictures of one eye |
| The same four at half resolution | 97.0 to 99.9% |
| Half resolution against full resolution | 97 to 100% |

- **Panel:** every button and slider works with the laser of a controller, and quality is still there after the world was loaded again. The sliders could only be hit exactly on their line. Since 0.3.0 the whole row works.
- **Mirror:** shows the avatar, the panel and the place, each in front of or behind the others as it should.
- **Two players in one instance:** shader, settings and time follow. Somebody who joins later sees 99.8% the same picture.
- **VRChat camera:** the viewfinder and the photo of 1920 x 1080 show the place from the camera, with other objects at the right depth.
- **Window and model:** the left eye moved to where the right eye is equals the right eye in 99.9 to 100% of the pixels, from two places each. A held model follows the hand. Three shaders in one view, and all of them in a mirror, are in front of and behind each other as they should.

All of this ran on a PC, not on a standalone Quest.
