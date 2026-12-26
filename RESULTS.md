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
