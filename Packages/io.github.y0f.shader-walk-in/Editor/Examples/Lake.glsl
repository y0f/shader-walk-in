// Lake: lanterns that float above still water. Without a loop, so it is light enough for a standalone headset.
#define REFLECTIONS
const float SPREAD = 5.0;        // metres between the lanterns
const float RADIUS = 0.35;       // size of a lantern
const float SWAY = 0.25;         // how far they go up and down
const float RIPPLES = 0.02;
const vec3 LANTERN_COLOR = vec3(1.0, 0.56, 0.25);
const vec3 SKY_COLOR = vec3(0.05, 0.07, 0.18);
const vec3 HORIZON_COLOR = vec3(0.42, 0.22, 0.38);

float hash(vec2 p) { return fract(sin(dot(p, vec2(41.3, 289.1))) * 43758.5); }

// the lanterns stand in rows: one plane of cells after another along the ray
vec4 lanterns(vec3 ro, vec3 rd)
{
    vec2 cell = floor(ro.xz / SPREAD), way = sign(rd.xz), size = SPREAD / max(abs(rd.xz), 1e-4);
    vec2 next = (cell + max(way, 0.0) - ro.xz / SPREAD) * way * size; vec3 glow = vec3(0.0); float hit = -1.0;
    for (int i = 0; i < 12; i++)
    {
        float h = hash(cell); vec3 c = vec3((cell.x + 0.25 + 0.5 * h) * SPREAD, 2.2 + 2.0 * h + SWAY * sin(iTime * 0.5 + 40.0 * h), (cell.y + 0.75 - 0.5 * h) * SPREAD) - ro;
        float along = dot(c, rd), off = dot(c, c) - along * along;
        if (along > 0.0)
        {
            if (off < RADIUS * RADIUS) { hit = along - sqrt(RADIUS * RADIUS - off); glow += LANTERN_COLOR * (0.75 + 0.6 * (1.0 - off / (RADIUS * RADIUS))) * exp(-0.03 * hit); break; }
            glow += LANTERN_COLOR * 0.05 * RADIUS * RADIUS / (off + 0.02) * exp(-0.04 * along);
        }
        if (next.x < next.y) { next.x += size.x; cell.x += way.x; } else { next.y += size.y; cell.y += way.y; }
    }
    return vec4(glow, hit);
}
vec3 sky(vec3 rd) { return mix(HORIZON_COLOR, SKY_COLOR, smoothstep(0.0, 0.45, rd.y)) + 0.7 * step(0.9985, hash(floor(rd.xz / (abs(rd.y) + 0.3) * 160.0))) * smoothstep(0.05, 0.4, rd.y); }

void mainImage(out vec4 color, in vec2 pixel)
{
    vec2 uv = (pixel - 0.5 * iResolution.xy) / iResolution.y;
    vec3 ro = vec3(0.0, 1.6, 0.0), rd = normalize(vec3(uv, 0.9));
    vec4 light = lanterns(ro, rd); vec3 col = light.rgb; float t = light.a, water = rd.y < 0.0 ? -ro.y / rd.y : -1.0;
    if (t < 0.0 && water < 0.0) col += sky(rd);
    bool wet = water > 0.0 && (t < 0.0 || water < t); if (wet) t = water;
    vec3 p = ro + rd * t;
    if (wet)
    {
        vec3 n = normalize(vec3(RIPPLES * sin(3.1 * p.x + 1.3 * p.z + iTime), 1.0, RIPPLES * cos(2.7 * p.z - 1.1 * p.x + 0.8 * iTime))), r = reflect(rd, n);
        float fresnel = 0.12 + 0.88 * pow(1.0 - abs(rd.y), 4.0); r.y = abs(r.y);
#ifdef REFLECTIONS
        col = mix(SKY_COLOR * 0.35, sky(r) + lanterns(p, r).rgb, fresnel);
#else
        col = mix(SKY_COLOR * 0.35, sky(r), fresnel);
#endif
    }
    color = vec4(sqrt(col), 1.0);
}
