#version 450

layout(location = 0) in vec2 vLocal;
layout(location = 1) flat in vec4 vTint;
layout(location = 2) flat in int vShape;
layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _QuadSize; // @default = vec4(1.0, 1.0, 1.0, 0.0)
    vec4 _BloomTint; // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    float _BloomIntensity; // @default = 1.0
} u;
layout(set = 2, binding = 3) readonly buffer _InstanceData
{
    vec4 data[];
} instances;

const vec3 IceWhite = vec3(0.86, 0.97, 1.0);
const vec3 Rose = vec3(1.0, 0.47, 0.72);

float lineProfile(float distance, float width)
{
    float aa = max(0.008, fwidth(distance));
    return 1.0 - smoothstep(width - aa, width + aa, abs(distance));
}

vec3 trail(vec2 p, vec3 tint)
{
    float t = clamp((p.y + 0.98) / 1.80, 0.0, 1.0);
    float envelope = smoothstep(0.0, 0.27, t) * (1.0 - smoothstep(0.89, 1.0, t));
    float fold = sin(t * 3.14159);
    float guide = p.x - 0.16 * fold * (1.0 - t);
    float glow = lineProfile(guide, 0.18 + 0.12 * fold) * 0.31;
    float spine = lineProfile(guide, mix(0.015, 0.09, t));
    float split = abs(p.x + 0.06 * fold) - 0.35 * fold;
    float barbs = lineProfile(split, 0.035) * smoothstep(0.18, 0.54, t);
    float seam = lineProfile(guide - 0.10 * fold, 0.022) * (0.6 + 0.4 * cos(t * 25.0));
    return (tint * glow + mix(tint, IceWhite, 0.70 * t) * spine + Rose * (0.40 * barbs + 0.30 * seam)) * envelope;
}

vec3 feather(vec2 p, vec3 tint)
{
    float t = clamp((p.y + 0.87) / 1.74, 0.0, 1.0);
    float spine = p.x - 0.30 * (t * t - 0.33);
    float span = max(0.0, sin(3.14159 * t));
    float barbs = fract(t * 8.0 - abs(spine) * 1.9);
    float width = span * (0.38 - 0.105 * smoothstep(0.52, 0.85, barbs));
    float ends = smoothstep(0.0, 0.13, t) * (1.0 - smoothstep(0.84, 1.0, t));
    float vane = lineProfile(spine, width) * (0.50 + 0.35 * barbs);
    return ends * (tint * vane + IceWhite * lineProfile(spine, 0.032) * 0.56);
}

vec3 ring(vec2 p, vec3 tint)
{
    float r = length(p);
    float a = atan(p.x, p.y + 0.0001);
    float segments = smoothstep(-0.55, 0.54, cos(4.0 * a + 0.65 * sin(a * 2.0)));
    float rim = lineProfile(r - 0.74, 0.023) * (0.22 + 0.78 * segments);
    float echo = lineProfile(r - (0.82 + 0.045 * sin(4.0 * a)), 0.011) * segments;
    return tint * (0.60 * rim + 0.27 * echo)
        + IceWhite * lineProfile(r - 0.61, 0.026) * segments * 0.21;
}

vec3 flash(vec2 p, vec3 tint)
{
    float r = length(p);
    float halo = (1.0 - smoothstep(0.06, 0.86, r)) * 0.52;
    float taper = 1.0 - smoothstep(0.2, 0.94, r);
    float blade = lineProfile(p.x, 0.042 * taper) * taper;
    float slash = lineProfile(p.y + p.x * 0.28, 0.029 * taper) * taper * taper;
    float heart = 1.0 - smoothstep(0.09, 0.25, abs(p.x * 2.1) + abs(p.y));
    return tint * halo * halo + IceWhite * (heart + 0.95 * blade + 0.65 * slash);
}

void main()
{
    vec3 light;
    if (vShape == 0)
        light = trail(vLocal, vTint.rgb);
    else if (vShape == 1)
        light = feather(vLocal, vTint.rgb);
    else if (vShape == 2)
        light = ring(vLocal, vTint.rgb);
    else
        light = flash(vLocal, vTint.rgb);
    outColor = vec4(light * vTint.a * u._BloomTint.rgb * u._BloomIntensity, 1.0);
}
