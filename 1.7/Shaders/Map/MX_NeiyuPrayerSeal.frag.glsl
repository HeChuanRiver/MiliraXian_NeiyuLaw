#version 450

layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;
layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color; // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _FieldSize;
    vec4 _Prayer;    // radius in cells, elapsed seconds, normalized progress, seed angle
    float _PrayerMode;
} u;

const float PI = 3.14159265;
const float TAU = 6.28318531;
const vec3 ICE = vec3(0.43, 0.83, 1.0);
const vec3 PINK = vec3(1.0, 0.54, 0.77);
const vec3 PEARL = vec3(1.0, 0.96, 0.87);

float stroke(float distance, float width, float aa)
{
    return 1.0 - smoothstep(width, width + aa, abs(distance));
}

void paint(inout vec4 ink, vec3 color, float amount)
{
    ink += vec4(color * amount, amount);
}

vec2 axisAt(float angle)
{
    return vec2(cos(angle), sin(angle));
}

float angleAt(vec2 p)
{
    return atan(p.y, p.x + 0.000001);
}

vec2 inSector(vec2 p, float angle, float offset, float count)
{
    float stepAngle = TAU / count;
    float direction = floor((angle - offset) / stepAngle + 0.5) * stepAngle + offset;
    vec2 axis = axisAt(direction);
    return vec2(dot(p, axis), dot(p, vec2(-axis.y, axis.x)));
}

float leaf(vec2 local, float size)
{
    float lengthwise = local.x / size;
    float width = 0.24 * sin(PI * clamp(lengthwise, 0.0, 1.0));
    return max(max(-lengthwise, lengthwise - 1.0), abs(local.y) / size - width) * size;
}

float blossom(vec2 p, float size)
{
    float angle = angleAt(p);
    float outline = size * (0.72 + 0.24 * cos(5.0 * angle));
    return length(p) - outline;
}

float diamond(vec2 p, vec2 size, float aa)
{
    float d = abs(p.x) / size.x + abs(p.y) / size.y;
    return 1.0 - smoothstep(1.0, 1.0 + aa / min(size.x, size.y), d);
}

vec4 recipient(vec2 p, float radius, float progress, float seed, float aa)
{
    vec4 ink = vec4(0.0);
    float shine = smoothstep(0.0, 0.11, progress) * (1.0 - smoothstep(0.46, 1.0, progress));
    float r = length(p);
    float spread = mix(0.32, 1.0, 1.0 - pow(1.0 - progress, 3.0));
    paint(ink, ICE, stroke(r - radius * spread, 0.026, aa) * shine * 0.86);
    paint(ink, PINK, stroke(r - radius * spread * 0.78, 0.020, aa) * shine * 0.50);

    vec2 bud = p - vec2(0.0, 0.30 + progress * 0.67);
    float size = 0.22 + 0.095 * sin(PI * progress);
    float d = blossom(bud, size);
    paint(ink, PINK, (1.0 - smoothstep(-aa, aa, d)) * shine * 0.62);
    paint(ink, PEARL, stroke(d, 0.021, aa) * shine);
    paint(ink, PEARL, diamond(bud, vec2(0.06, 0.10), aa) * shine);

    vec2 spin = inSector(p, angleAt(p), seed + progress * 1.4, 5.0);
    spin.x -= radius * (0.57 + 0.39 * progress);
    paint(ink, PEARL, diamond(spin, vec2(0.055, 0.033), aa) * shine);
    return ink;
}

vec4 field(vec2 p, float radius, float progress, float seconds, float seed, float mode, float aa)
{
    vec4 ink = vec4(0.0);
    float r = length(p);
    if (r > radius + 0.26)
        return ink;

    float angle = angleAt(p);
    vec2 sector = inSector(p, angle, seed, 8.0);
    float border = stroke(r - radius, 0.031, aa);
    float rim = stroke(r - radius * 0.90, 0.018, aa);
    float petals = blossom(sector - vec2(radius * 0.91, 0.0), min(radius * 0.10, 0.48));
    float petalEdge = stroke(petals, 0.023, aa);
    float petalFill = 1.0 - smoothstep(-aa, aa, petals);
    float jewels = diamond(sector - vec2(radius * 0.91, 0), vec2(0.075, 0.055), aa);

    float sweep = abs(fract((angle - seed) / TAU + 0.5) - 0.5) * 2.0;
    if (mode < 0.5)
    {
        float traced = 1.0 - smoothstep(progress - 0.01, progress + 0.06, sweep);
        float tip = stroke(sweep - progress, 0.012, 0.035);
        float gather = stroke(r - radius * mix(0.73, 0.12, progress), 0.025, aa);
        paint(ink, ICE, (0.64 * border + 0.38 * rim) * traced + 0.23 * gather * progress);
        paint(ink, PINK, (0.68 * petalEdge + 0.22 * petalFill) * traced);
        paint(ink, PEARL, (0.40 * jewels * traced + 0.48 * border * tip));
        return ink * smoothstep(0.0, 0.12, progress);
    }

    float opening = smoothstep(0.015, 0.64, seconds);
    float front = radius * mix(0.075, 1.0, opening);
    float reveal = 1.0 - smoothstep(front - 0.30, front + 0.11, r);
    float fade = smoothstep(0.0, 0.08, seconds) * (1.0 - smoothstep(0.82, 1.68, seconds));
    float crest = stroke(r - front, 0.04, aa) * (1.0 - smoothstep(0.58, 0.88, seconds));
    float wake = stroke(r - front, 0.16, aa) * (1.0 - smoothstep(0.53, 0.88, seconds));
    float edgeLight = max(reveal, 0.48 * (1.0 - smoothstep(0.15, 0.56, seconds)));
    float vineA = radius * (0.82 + 0.027 * sin((angle - seed) * 8.0));
    float vineB = radius * (0.82 - 0.027 * sin((angle - seed) * 8.0));
    float vines = stroke(r - vineA, 0.024, aa) + stroke(r - vineB, 0.017, aa);

    vec2 outer = inSector(p, angle, seed + PI / 8.0, 8.0);
    float outerPetal = leaf(outer - vec2(radius * 0.14, 0.0), radius * 0.61);
    float innerPetal = leaf(sector, radius * 0.49);
    float bud = blossom(p, radius * 0.21);
    float satin = 1.0 - smoothstep(-aa, aa, min(innerPetal, outerPetal));
    float canopy = 1.0 - smoothstep(radius * 0.05, radius * 0.76, r);
    float halo = stroke(r - radius, 0.042, aa + 0.15);
    float studs = diamond(outer - vec2(radius * 0.70, 0.0), vec2(0.13, 0.073), aa);
    float sparkle = pow(0.5 + 0.5 * cos(seconds * 13.0 - angle * 8.0), 3.0);

    paint(ink, ICE, (0.68 * border + 0.38 * rim + 0.16 * halo) * edgeLight + 0.23 * wake);
    paint(ink, ICE, (0.31 * stroke(outerPetal, 0.024, aa) + 0.32 * vines + 0.16 * canopy) * reveal);
    paint(ink, PINK, (0.50 * stroke(innerPetal, 0.030, aa) + 0.68 * petalEdge +
        0.32 * petalFill + 0.11 * satin) * reveal);
    paint(ink, PEARL, 0.90 * crest + (0.83 * stroke(bud, 0.030, aa) +
        0.78 * jewels + studs * (0.35 + 0.60 * sparkle)) * reveal);
    return ink * fade;
}

void main()
{
    vec2 p = (vUv - 0.5) * u._FieldSize.xy;
    float aa = max(0.012, 0.65 * fwidth(p.x) + 0.45 * fwidth(p.y));
    float radius = u._Prayer.x;
    float seconds = u._Prayer.y;
    float progress = u._Prayer.z;
    float seed = u._Prayer.w;
    float mode = u._PrayerMode; // NeiyuPrayerPhase
    vec4 ink = mode > 1.5 ? recipient(p, radius, progress, seed, aa)
        : field(p, radius, progress, seconds, seed, mode, aa);
    float alpha = min(0.95, ink.a) * vColor.a;
    if (alpha < 0.003)
        discard;
    outColor = vec4(ink.rgb / max(ink.a, 0.001), alpha) * u._Color;
}
