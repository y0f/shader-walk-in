// Waves on water. Red is the height, green the height one step ago.
const float DROPS = 0.5;         // chance of a drop in every step
float hash(float n) { return fract(sin(n * 12.9898) * 43758.5453); }
void mainImage(out vec4 color, in vec2 pixel)
{
    ivec2 p = ivec2(pixel), size = ivec2(iResolution.xy);
    vec4 here = texelFetch(iChannel0, p, 0);
    float around = 0.0;
    around += texelFetch(iChannel0, ivec2((p.x + 1) % size.x, p.y), 0).r;
    around += texelFetch(iChannel0, ivec2((p.x + size.x - 1) % size.x, p.y), 0).r;
    around += texelFetch(iChannel0, ivec2(p.x, (p.y + 1) % size.y), 0).r;
    around += texelFetch(iChannel0, ivec2(p.x, (p.y + size.y - 1) % size.y), 0).r;
    float height = (around * 0.5 - here.g) * 0.985;
    float n = float(iFrame);
    if (hash(n) < DROPS)
    {
        // pixels are not square: a metre has more of them in x than in y
        vec2 to = (fract(pixel / iResolution.xy - vec2(hash(n + 0.3), hash(n + 0.7)) + 0.5) - 0.5) * SIZE;
        height -= 0.12 * exp(-dot(to, to) * 60.0);
    }
    color = iFrame < 2 ? vec4(0.0) : vec4(height, here.r, 0.0, 1.0);
}
