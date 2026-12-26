// Cave: soft walls that breathe slowly.
#define STEPS 80
const float SIZE = 1.1;          // how narrow the tunnels are
const float OPEN = 0.55;         // more open or more closed
const float BREATH = 0.12;       // how much the walls move
const float SPEED = 0.35;
const float BANDS = 7.0;         // stripes in the walls
const vec3 WARM_COLOR = vec3(1.0, 0.45, 0.32);
const vec3 COOL_COLOR = vec3(0.16, 0.36, 0.72);
const vec3 DEEP_COLOR = vec3(0.03, 0.02, 0.07);

float map(vec3 p)
{
    vec3 q = p * SIZE;
    float g = dot(sin(q), cos(q.yzx)) + OPEN + BREATH * sin(iTime * SPEED + 0.5 * p.y + 0.3 * p.x);
    return g / SIZE * 0.55;
}
void mainImage(out vec4 color, in vec2 pixel)
{
    vec2 uv = (pixel - 0.5 * iResolution.xy) / iResolution.y;
    vec3 ro = vec3(1.4, 0.0, 0.0), rd = normalize(vec3(uv, 0.9));
    float t = 0.0;
    for (int i = 0; i < STEPS; i++)
    {
        float d = map(ro + rd * t);
        if (d < 0.0015 * (1.0 + t) || t > 30.0) break;
        t += d;
    }
    vec3 p = ro + rd * t; vec2 e = vec2(0.003, -0.003);
    vec3 n = normalize(e.xyy * map(p + e.xyy) + e.yyx * map(p + e.yyx) + e.yxy * map(p + e.yxy) + e.xxx * map(p + e.xxx));
    float band = 0.5 + 0.5 * sin(BANDS * (p.y + 0.4 * sin(p.x) + 0.4 * cos(p.z)));
    vec3 col = mix(COOL_COLOR, WARM_COLOR, 0.5 + 0.5 * n.y) * (0.55 + 0.45 * band);
    col *= 0.35 + 0.65 * clamp(map(p + n * 0.4) / 0.25, 0.0, 1.0);
    col += WARM_COLOR * 0.35 * pow(clamp(1.0 + dot(rd, n), 0.0, 1.0), 3.0);
    color = vec4(sqrt(mix(DEEP_COLOR, col, exp(-0.14 * t))), 1.0);
}
