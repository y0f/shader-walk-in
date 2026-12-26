// Hall: round pillars and arches that go on in every direction.
#define STEPS 70
const float SPACING = 4.0;       // metres between the pillars
const float PILLAR = 0.45;       // thickness of a pillar
const float HEIGHT = 3.2;        // where the arches begin
const float GLOW = 0.8;          // light at the foot of the pillars
const vec3 STONE_COLOR = vec3(0.62, 0.55, 0.78);
const vec3 LIGHT_COLOR = vec3(1.0, 0.62, 0.35);
const vec3 FOG_COLOR = vec3(0.10, 0.08, 0.20);

float map(vec3 p)
{
    vec2 c = mod(p.xz + 0.5 * SPACING, SPACING) - 0.5 * SPACING;
    float pillar = length(c) - PILLAR - 0.12 * smoothstep(0.35, 0.0, p.y);
    vec2 a = abs(mod(p.xz, SPACING) - 0.5 * SPACING);
    float hall = SPACING * 0.5 - 0.65 * PILLAR, up = max(p.y - HEIGHT, 0.0);
    float vault = hall - min(length(vec2(a.x, up)), length(vec2(a.y, up)));
    return min(p.y, min(pillar, max(vault, HEIGHT - p.y)));
}
void mainImage(out vec4 color, in vec2 pixel)
{
    vec2 uv = (pixel - 0.5 * iResolution.xy) / iResolution.y;
    vec3 ro = vec3(2.0, 1.6, 0.0), rd = normalize(vec3(uv, 0.9));
    float t = 0.0;
    for (int i = 0; i < STEPS; i++)
    {
        float d = map(ro + rd * t);
        if (d < 0.001 * t || t > 45.0) break;
        t += d;
    }
    vec3 col = FOG_COLOR;
    if (t < 45.0)
    {
        vec3 p = ro + rd * t; vec2 e = vec2(0.002, -0.002);
        vec3 n = normalize(e.xyy * map(p + e.xyy) + e.yyx * map(p + e.yyx) + e.yxy * map(p + e.yxy) + e.xxx * map(p + e.xxx));
        vec2 c = mod(p.xz + 0.5 * SPACING, SPACING) - 0.5 * SPACING;
        float pulse = 0.65 + 0.35 * sin(iTime * 0.8 + 0.42 * p.x + 0.57 * p.z);
        float shade = 0.55 + 0.45 * clamp(map(p + n * 0.3) / 0.3, 0.0, 1.0);
        col = STONE_COLOR * (0.35 + 0.25 * n.y) * shade;
        col += LIGHT_COLOR * GLOW * pulse * shade * exp(-1.1 * p.y - 0.8 * max(length(c) - PILLAR, 0.0));
        col = mix(FOG_COLOR, col, exp(-0.004 * t * t));
    }
    color = vec4(sqrt(col), 1.0);
}
