# Using shader walk-in

You need Unity 2022.3.22f1 and a VRChat world project with SDK 3.10.7 or a later 3.10 version.

`Tools > Shader walk-in > Make a demo scene` builds a scene with three shaders that come with the package. That is the quickest way to see what everything does.

## Paste a shader

1. Open `Tools > Shader walk-in > Open`.
2. Paste the code of a shader with one pass and press **Convert**. On Shadertoy that is a shader with only an "Image" tab. If it also has a "Common" tab, paste that above it.
3. Look around in the preview: drag to look, WASD to walk.
4. Fill in the author and licence. They are read from the comments when possible, stay with the shader and are shown in the world.
5. Press **Put in the scene**. You get the shader around the spawn point, an invisible floor and a panel with sliders.

**Add to ...** puts another shader in the same place, and the world fades from one to the other.

An error names the line in your code. The most common ones:

| Message | What to do |
|---|---|
| no camera ray found | The shader is flat, or its camera has an unusual form. In the second case, set the camera by hand (below). |
| function '...' does not exist | Something is missing, often the "Common" tab. |
| ... is used as two kinds of texture | The code reads one channel both as a flat image and as a cubemap. |

## Camera

- **Start at second:** you start where the shader's own camera is at that moment.
- **Level horizon:** keeps the ground flat when the camera of the shader looks down or tilts. If the world lies on its side, choose what is up.
- **Ride along** (in the settings): follow the movement of the shader's own camera. This makes many people sick, so it is off.
- **Shader units per metre:** how big the world is around you.
- **Set the camera by hand:** choose the variable with the position, the one with the direction of the ray, and the line after which both are final.

  ```glsl
  vec3 ro = vec3(0., 1., -4.);
  vec3 rd = normalize(vec3(uv, 1.5));   // this line; position ro, direction rd
  ```

## Settings

`#define SPEED 2.0`, `const float SPEED = 2.0;` and `//#define SHADOWS` in the code become sliders, colours and checkboxes. The comment behind one becomes its help text.

Some numbers are needed before the shader runs, such as the size of an array or the length of a loop. Those are under **Built in**, and changing one converts the shader again.

## Textures

The channels of the shader become slots in its settings. Until you fill them the shader gets noise, or a plain sky for a cubemap. The textures of Shadertoy are not included.

A cubemap and a 3D texture look the same in the code. If the guess is wrong, choose the right one under **Textures**.

## Speed

A shader like this is drawn again for every pixel of both eyes, so how heavy it is decides whether a world works.

- **Measure speed** draws both eyes at the resolution of a Quest 3 on your own graphics card. Building a world warns when a shader takes more than 11 ms there. It says nothing about a standalone Quest: test on the device.
- Every visitor starts with **automatic quality**. It lowers the resolution first and then the number of steps until the frame rate is reached. The goals for PC and for Quest are on the component.
- **Most steps** and **View distance** in the settings help the most when a shader is too slow. **Most steps in mirrors and photos** keeps a mirror from costing as much as your eyes do.
- A place at a lower resolution is drawn as a picture for each eye. Mirrors and photos always get the full resolution.

## The panel

Time, the shader that is shown and its settings are the same for everybody. Quality is personal and is remembered for the next visit, separately for PC and Quest.

Turn on **Only Instance Owner** on the component to keep others from changing the shared part.

**Keep the current look as a preset** on the component stores the values of the materials. Visitors go through them with **Next look**.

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

## Limits

- Only shaders with one pass. Buffers, sound, video, webcam, keyboard and mouse do nothing or are refused.
- Players are only hidden behind things when the depth of the shader is right. That works for most shaders that step along a ray. A shader that draws fog without a surface has no depth.
- There is nothing to bump into: the floor is a flat, invisible box. Add colliders yourself.
- Shadows and lights of Unity do not fall on the shader.
- The licence of a shader stays that of its author. Shadertoy's default licence does not allow use in a world that earns money.
