// Rain: a pond at night in light rain. Buffer A moves the water.
const float RIPPLES = 1.4;       // how much the waves bend the light
const float MIST = 0.035;
const vec3 WATER_COLOR = vec3(0.02, 0.05, 0.08);
const vec3 SKY_COLOR = vec3(0.10, 0.13, 0.24);
const vec3 LAMP_COLOR = vec3(1.0, 0.72, 0.42);

vec3 sky(vec3 d)
{
    vec3 c = SKY_COLOR * (0.35 + 0.65 * exp(-5.0 * max(d.y, 0.0)));
    for (int i = 0; i < 5; i++)
    {
        float a = float(i) * 1.257 + 0.4;
        c += LAMP_COLOR * pow(max(dot(d, normalize(vec3(cos(a), 0.22, sin(a)))), 0.0), 700.0) * 3.0;
        c += LAMP_COLOR * pow(max(dot(d, normalize(vec3(cos(a), 0.22, sin(a)))), 0.0), 30.0) * 0.12;
    }
    return c;
}
float water(vec2 p) { return texture(iChannel0, fract(p / SIZE)).r; }
void mainImage(out vec4 color, in vec2 pixel)
{
    vec2 uv = (pixel - 0.5 * iResolution.xy) / iResolution.y;
    vec3 ro = vec3(0.0, 1.6, 0.0), rd = normalize(vec3(uv, 0.9));
    vec3 col = sky(rd);
    if (rd.y < 0.0)
    {
        float t = -ro.y / rd.y;
        vec3 p = ro + rd * t;
        float e = 0.04, near = exp(-0.12 * t);
        vec3 n = normalize(vec3(water(p.xz - vec2(e, 0.0)) - water(p.xz + vec2(e, 0.0)), 2.0 * e / (RIPPLES * near + 0.001), water(p.xz - vec2(0.0, e)) - water(p.xz + vec2(0.0, e))));
        float mirror = 0.04 + 0.96 * pow(1.0 - max(dot(n, -rd), 0.0), 5.0);
        vec3 r = reflect(rd, n);
        r.y = abs(r.y);
        col = mix(col, mix(WATER_COLOR, sky(r), mirror), exp(-MIST * t));
    }
    color = vec4(sqrt(col), 1.0);
}
