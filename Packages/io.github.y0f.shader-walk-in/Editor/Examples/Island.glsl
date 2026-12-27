// Island by y0f, MPL-2.0
// A small island with trees. Written for shader walk-in, to be shown as a model in a box.

#define SEA 0.35
#define HEIGHT 1.1
#define WAVES 0.03
#define TREES 0.55
const vec3 GRASS_COLOR = vec3(0.36, 0.56, 0.25);
const vec3 ROCK_COLOR = vec3(0.55, 0.47, 0.42);
const vec3 SEA_COLOR = vec3(0.08, 0.36, 0.48);

float hash(vec2 p) { return fract(sin(dot(p, vec2(41.3, 289.1))) * 43758.5); }
float noise(vec2 p)
{
    vec2 i = floor(p), f = fract(p);
    f = f * f * (3.0 - 2.0 * f);
    return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
}

float ground(vec2 p)
{
    float hill = exp(-dot(p, p) * 0.28);
    return hill * (HEIGHT + 0.9 * noise(p * 1.3 + 4.0)) + 0.06 * noise(p * 5.0) - 0.1;
}

// distance, and what it is: 1 ground, 2 leaves, 3 trunk
vec2 map(vec3 p)
{
    // everything above the sea is inside this cylinder
    float outside = max(length(p.xz) - 3.2, p.y - 2.4);
    if (outside > 0.2) return vec2(outside, 1.0);
    float h = ground(p.xz);
    vec2 d = vec2((p.y - h) * 0.55, 1.0);
    // one tree in some of the squares
    vec2 cell = floor(p.xz / 0.62), middle = (cell + 0.5 + 0.35 * (vec2(hash(cell), hash(cell + 7.0)) - 0.5)) * 0.62;
    float foot = ground(middle), tall = 0.3 + 0.25 * hash(cell + 3.0);
    if (hash(cell + 11.0) < TREES && foot > SEA + 0.12)
    {
        vec3 q = p - vec3(middle.x, foot, middle.y);
        float r = length(q.xz);
        float leaves = max((r - (0.15 - 0.15 * (q.y - 0.08) / tall)) * 0.8, 0.08 - q.y);
        float trunk = max(r - 0.02, q.y - 0.12);
        if (leaves < d.x) d = vec2(leaves * 0.8, 2.0);
        if (trunk < d.x) d = vec2(trunk, 3.0);
    }
    else d.x = min(d.x, 0.2);
    return d;
}

vec3 normal(vec3 p)
{
    vec2 e = vec2(0.004, 0.0);
    return normalize(vec3(map(p + e.xyy).x - map(p - e.xyy).x, map(p + e.yxy).x - map(p - e.yxy).x, map(p + e.yyx).x - map(p - e.yyx).x));
}

void mainImage(out vec4 fragColor, in vec2 fragCoord)
{
    vec2 uv = (fragCoord - 0.5 * iResolution.xy) / iResolution.y;
    vec3 ro = vec3(0.0, 2.0, -6.5);
    vec3 rd = normalize(vec3(uv.x, uv.y - 0.2, 1.4));

    vec3 sun = normalize(vec3(0.6, 0.7, -0.4)), sky = mix(vec3(0.85, 0.9, 0.95), vec3(0.4, 0.62, 0.88), max(rd.y, 0.0)), color = sky;
    float t = 0.0, kind = 0.0;
    for (int i = 0; i < 128; i++)
    {
        vec3 p = ro + rd * t;
        vec2 d = map(p);
        if (d.x < 0.001 * t) { kind = d.y; break; }
        // the sea is flat, so a ray that goes down gets there in one step
        float sea = rd.y < 0.0 ? (SEA - ro.y) / rd.y : 1e5;
        if (t + d.x > sea) { t = sea; kind = 4.0; break; }
        t += d.x;
        if (t > 40.0) break;
    }

    if (kind > 0.0)
    {
        vec3 p = ro + rd * t, n = vec3(0, 1, 0), base = SEA_COLOR;
        float shine = 0.0;
        if (kind > 3.5)
        {
            vec2 w = p.xz * 5.0;
            n = normalize(vec3(WAVES * cos(w.x + iTime) + WAVES * cos(w.y * 1.7 - iTime * 1.3), 1.0, WAVES * sin(w.y + iTime * 0.8)));
            float deep = SEA - ground(p.xz);
            base = mix(vec3(0.75, 0.86, 0.8), SEA_COLOR, smoothstep(0.0, 0.3, deep + 0.03 * sin(iTime + p.x * 9.0)));
            shine = pow(max(dot(reflect(rd, n), sun), 0.0), 90.0);
        }
        else
        {
            n = normal(p);
            base = kind > 2.5 ? vec3(0.35, 0.25, 0.18) : kind > 1.5 ? GRASS_COLOR * 0.7 : mix(ROCK_COLOR, GRASS_COLOR, smoothstep(0.72, 0.86, n.y));
            if (kind < 1.5) base = mix(vec3(0.86, 0.78, 0.6), base, smoothstep(0.03, 0.12, p.y - SEA));
        }
        float light = max(dot(n, sun), 0.0);
        color = base * (light * vec3(1.05, 0.98, 0.85) + (0.5 + 0.5 * n.y) * vec3(0.38, 0.45, 0.55)) + shine;
        color = mix(sky, color, exp(-0.0006 * t * t * t * 0.1));
    }
    fragColor = vec4(sqrt(clamp(color, 0.0, 1.0)), 1.0);
}
