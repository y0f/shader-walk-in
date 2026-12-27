# Using shader walk-in

You need Unity 2022.3.22f1 and a VRChat world project with SDK 3.10.7 or a later 3.10 version.

`Tools > Shader walk-in > Make a demo scene` builds a scene with three shaders that come with the package. That is the quickest way to see what everything does.

## Paste a shader

<img src="../.github/window.png" width="800" alt="The window in Unity: code and settings on the left, the shader on the right">

1. Open `Tools > Shader walk-in > Open`.
2. Paste the code and press **Convert**. A shader with more tabs than "Image" goes in the tabs with the same names (see [several passes](#several-passes)).
3. Look around in the preview: drag to look, WASD to walk.
4. Fill in the author and licence. They are read from the comments when possible, stay with the shader and are shown in the world.
5. Choose how to [show it](#ways-to-show-it) and press **Put in the scene**.

**Add to ...** puts another shader in the same place, and the world fades from one to the other. All shaders of one place are shown in the same way.

An error names the line in your code. The most common ones:

| Message | What to do |
|---|---|
| no camera ray found | The shader is flat, or its camera has an unusual form. In the second case, set the camera by hand (below). |
| function '...' does not exist | Something is missing, often the "Common" tab. |
| ... is used as two kinds of texture | The code reads one channel both as a flat image and as a cubemap. |

## Ways to show it

| | What you get | Good for |
|---|---|---|
| **Whole world** | The shader around the spawn point, an invisible floor and the panel. | Worlds that are the shader |
| **Window** | A frame of 1.92 by 1.08 metres, with the world of the shader behind it. It shifts when you move, like a real window. | The view from a room, a portal, pictures on a wall |
| **Model in a box** | What the camera of the shader looks at, cut out by a box of 0.8 by 0.5 by 0.8 metres. The sky is left out. | A table, a shelf, something to hold |

Move, turn and scale the object of the shader in Unity like any other. For a window and a model, the scale is the size of the box in metres. A larger box shows more of the shader. To make the shader itself larger or smaller, change **Shader units per metre** in its material.

- **To pick it up:** put a Box Collider with **Is Trigger** on and a VRC Pickup on the object with the shader. Add VRC Object Sync if everybody has to see it move.
- **Several things at once:** each can be a place of its own. Turn off **Settings panel** for the ones that need no sliders.
- **Speed:** only the pixels of the window or box are drawn, so a small one costs much less than a whole world. It is always drawn at full resolution. The automatic quality lowers its number of steps when needed.
- **A model needs something solid** in the middle of the picture. Without that the window tells you, and you can choose another second to start at. The example **Island** was made for it.
- Something that goes on forever, such as a tunnel, is cut off at the sides of the box.

## Several passes

On Shadertoy a shader can have the tabs "Common" and "Buffer A" to "Buffer D". Paste each into the tab with the same name in the window. The example **Rain** shows how that looks.

- **Channels:** under the code of every tab, Shadertoy shows what its four channels hold. That is not in the code. The window guesses that channel 0 is buffer A, channel 1 buffer B, and so on. Compare it for every tab and correct it there.
- **Walk around in:** you walk around in the first pass that has a camera. What comes after it, such as a blur over the finished picture, is left out.
- **Width of the buffers:** a buffer has its own size, whatever the resolution of the headset is. Wider is sharper and slower.
- **Buffers in 16 bits:** faster, and safer on a Quest, where buffers of 32 bits may not be smoothed. Shaders that keep large or exact numbers in a buffer need 32.
- Buffers go on at 60 steps a second at most. They are drawn on the computer of every visitor, so water or particles are not exactly the same for everybody.
- Some shaders mix with their own last picture, to smooth it or to collect light. That picture cannot follow a head, so it stays black, and the window tells you. Those shaders can come out darker, grainy or plainly wrong.
- A shader with buffers can be in a scene once: two of them would draw into the same textures.
- Numbers that only a buffer uses do not become sliders. Change them in the code. Numbers in "Common" that the place uses too are shared with the buffers.

## Camera

- **Start at second:** you start where the shader's own camera is at that moment.
- **Level horizon:** keeps the ground flat when the camera of the shader looks down or tilts. If the world lies on its side, choose what is up.
- **Ride along** (in the settings): follow the movement of the shader's own camera. This makes many people sick, so it is off.
- **Shader units per metre:** how big the shader is. A higher number makes everything smaller.
- **Set the camera by hand:** choose the variable with the position, the one with the direction of the ray, and the line after which both are final. With several passes, first open the tab that has the camera.

  ```glsl
  vec3 ro = vec3(0., 1., -4.);
  vec3 rd = normalize(vec3(uv, 1.5));   // this line; position ro, direction rd
  ```

## Settings

`#define SPEED 2.0`, `const float SPEED = 2.0;` and `//#define SHADOWS` in the code become sliders, colours and checkboxes. The comment behind one becomes its help text.

Some numbers are needed before the shader runs, such as the size of an array or the length of a loop. Those are under **Built in**, and changing one converts the shader again.

## Textures

The channels of the shader become slots in its settings. Until you fill them the shader gets noise, or a plain sky for a cubemap. The textures of Shadertoy are not included.

A cubemap and a 3D texture look the same in the code. If the guess is wrong, choose the right one under **Channels**.

## Speed

A shader like this is drawn again for every pixel of both eyes, so how heavy it is decides whether a world works.

- **Measure speed** draws both eyes at the resolution of a Quest 3 on your own graphics card. Building a world warns when a shader takes more than 11 ms there. It says nothing about a standalone Quest: test on the device.
- Every visitor starts with **automatic quality**. It lowers the resolution first and then the number of steps until the frame rate is reached. The goals for PC and for Quest are on the component.
- **Most steps** and **View distance** in the settings help the most when a shader is too slow. **Most steps in mirrors and photos** keeps a mirror from costing as much as your eyes do.
- A place at a lower resolution is drawn as a picture for each eye. Mirrors and photos always get the full resolution.

## The panel

Time, the shader that is shown and its settings are the same for everybody. Quality is personal and is remembered for the next visit, separately for PC and Quest.

Turn on **Only Instance Owner** on the component to keep others from changing the shared part.

A pillar or wall of the shader can hide the panel, just as it hides a player. Put the panel where the shader leaves room, also when its sliders are at their ends.

**Keep the current look as a preset** on the component stores the values of the materials. Visitors go through them with **Next look**. That button and **Next shader** only show when there is something to choose.

## From your own scripts

`WalkInPlace` is an UdonSharp script. Call these from another one:

```csharp
public WalkInPlace place;

place.Show(1);                              // fade to the second shader
place.SetValue(0, "_S_GLOW", 0, 0.5f);      // shader, property, part (0 to 3 of a vector or colour, 0 for a single number), value
place.UsePreset(0);
place.SetSpeed(0.5f);                       // speed of time, for everybody
place.SetQuality(0.7f, 64, false);          // resolution, most steps, automatic; only for this visitor
```

`Show`, `SetValue`, `UsePreset` and `SetSpeed` change what everybody sees. The names of the properties are in the inspector of the material, in debug mode.

## In the browser

The [website](https://y0f.github.io/shader-walk-in/) does the same without Unity: paste a shader, walk around in it, and send it to somebody as a link. The link holds the code itself, and nothing is sent to a server. With a headset, **Enter VR** shows it in both eyes; the left stick walks and the right one turns. After leaving VR it tells how many frames a second it reached, so it is a quick way to see whether a shader is light enough for a Quest.

The website shows the whole world only. It has no panel, no other players and no riding along.

## Limits

- Sound, video, webcam, keyboard and mouse do nothing. The cubemap pass of Shadertoy is not supported.
- Players are only hidden behind things when the depth of the shader is right. That works for most shaders that step along a ray. A shader that draws fog without a surface has no depth.
- There is nothing to bump into: the floor is a flat, invisible box. Add colliders yourself.
- Shadows and lights of Unity do not fall on the shader.
- The licence of a shader stays that of its author. Shadertoy's default licence does not allow use in a world that earns money.
