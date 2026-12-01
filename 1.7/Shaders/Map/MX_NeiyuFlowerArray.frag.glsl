#version 450

layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;
layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color; // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _FieldSize;
    vec4 _FlowerArray; // 半径、游戏秒、进度和初相
    float _FlowerArrayPhase;
} u;

// 与 NeiyuFlowerArrayPhase 的数值一致。
const int PRAYER_WARMUP = 0;
const int PRAYER_BLOOM = 1;
const int BLESSED = 2;
const int TOXIN_WARMUP = 3;
const int TOXIN_BLOOM = 4;
const int POISONED = 5;
const int BERSERK = 6;

const float PI = 3.14159265;
const float TAU = 6.28318531;
const vec3 ICE = vec3(0.43, 0.83, 1.0);
const vec3 PINK = vec3(1.0, 0.54, 0.77);
const vec3 PEARL = vec3(1.0, 0.96, 0.87);
const vec3 VIOLET = vec3(0.68, 0.42, 0.94);
const vec3 MIST = vec3(0.55, 0.92, 0.62);
const vec3 SHADE = vec3(0.22, 0.10, 0.34);
const vec3 AMBER = vec3(1.0, 0.61, 0.26);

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

vec4 prayerRecipient(vec2 p, float radius, float progress, float seed, float aa)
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

vec4 prayerField(vec2 p, float radius, float progress, float seconds, float seed, bool warmup, float aa)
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
    if (warmup)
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

vec4 toxinField(vec2 p, float radius, float progress, float seconds, float seed, bool warmup, float aa)
{
    vec4 ink = vec4(0.0);
    float r = length(p);
    if (r > radius + 0.23)
        return ink;

    float angle = angleAt(p);
    float t = (angle - seed) / TAU;
    float dial = abs(fract(t * 16.0 + 0.5) - 0.5);
    float trace = abs(fract(t + 0.5) - 0.5) * 2.0;
    float arc = 1.0 - smoothstep(0.37, 0.46, dial);
    float tick = 1.0 - smoothstep(0.026, 0.072, dial);
    float rim = stroke(r - radius, 0.035, aa) * arc;
    float dialMarks = tick * smoothstep(radius * 0.91, radius * 0.94, r)
        * (1.0 - smoothstep(radius - 0.025, radius + aa, r));
    float inner = stroke(r - radius * 0.91, 0.020, aa) * (1.0 - arc);
    vec2 tips = inSector(p, angle, seed, 8.0) - vec2(radius * 0.83, 0.0);
    float tip = diamond(tips, vec2(0.13, 0.095), aa);
    float bud = blossom(p, radius * 0.15);

    if (warmup)
    {
        float lit = 1.0 - smoothstep(progress - 0.025, progress + 0.08, trace);
        float head = stroke(trace - progress, 0.016, 0.028);
        float closeIn = stroke(r - radius * mix(0.82, 0.20, progress), 0.026, aa)
            * (1.0 - smoothstep(0.31, 0.44, dial));
        paint(ink, VIOLET, (0.22 + 0.54 * lit) * rim + 0.43 * closeIn + 0.38 * stroke(bud, 0.028, aa));
        paint(ink, ICE, (dialMarks * 0.67 + inner * 0.50 + tip * 0.45) * lit + 0.55 * head * rim);
        return ink * smoothstep(0.0, 0.10, progress);
    }

    float fade = smoothstep(0.0, 0.07, progress) * (1.0 - smoothstep(0.48, 0.98, progress));
    float pull = smoothstep(0.035, 0.56, progress);
    float front = radius * mix(1.0, 0.13, pull);
    float opened = smoothstep(front - 0.27, front + 0.14, r);
    float curl = r * 1.15 + seconds * 2.8;
    vec2 thorn = inSector(p, angle, seed + curl * 0.14, 8.0);
    float thornEdge = stroke(leaf(thorn - vec2(radius * 0.15, radius * 0.025), radius * 0.65), 0.032, aa);
    float wave = stroke(r - front - 0.085 * sin(t * TAU * 8.0), 0.047, aa)
        * (1.0 - smoothstep(0.42, 0.69, progress));

    // 翻卷的雾带与贴地薄雾共用一个四边形。
    float plume = sin(t * TAU * 6.0 + curl) * 0.55 + cos(t * TAU * 11.0 - curl * 0.67) * 0.22;
    float bank = stroke(r - front - radius * 0.09 * plume, 0.14, 0.17 + radius * 0.075);
    float haze = (0.28 + 0.72 * smoothstep(-0.60, 0.80, plume))
        * (1.0 - smoothstep(radius * 0.90, radius, r)) * opened;
    float sparks = diamond(tips - vec2(-0.18 - pull * 0.28, sin(seconds * 5.0) * 0.08),
        vec2(0.055, 0.065), aa);
    float core = stroke(bud, 0.034, aa)
        * (0.40 + 0.56 * smoothstep(0.30, 0.57, progress));

    paint(ink, SHADE, 0.22 * haze + 0.28 * bank);
    paint(ink, VIOLET, 0.76 * rim + 0.59 * thornEdge * opened + 0.26 * inner);
    paint(ink, ICE, 0.40 * dialMarks + 0.42 * tip + 0.45 * core);
    paint(ink, MIST, 0.67 * wave + 0.32 * bank + 0.20 * haze + 0.62 * sparks * opened + 0.56 * core);
    return ink * fade;
}

vec4 toxinRecipient(vec2 p, float radius, float progress, float seed, bool berserk, float aa)
{
    vec4 ink = vec4(0.0);
    float fade = smoothstep(0.0, 0.11, progress) * (1.0 - smoothstep(0.48, 0.97, progress));
    float r = length(p);
    float angle = angleAt(p);
    float gap = 1.0 - smoothstep(0.32, 0.48, abs(fract((angle - seed) * 3.0 / TAU) - 0.5));
    float coil = stroke(r - radius * mix(1.18, 0.52, progress), 0.026, aa) * gap;
    paint(ink, VIOLET, coil * fade * 0.91);
    paint(ink, MIST, stroke(r - radius * 0.53, 0.016, aa) * (1.0 - gap) * fade * 0.68);

    vec2 rising = p - vec2(0.0, 0.34 + 0.64 * progress);
    float seedMark = diamond(rising, vec2(0.105, 0.19), aa);
    vec2 side = vec2(abs(rising.x) - (0.21 + 0.17 * progress), rising.y + 0.17);
    float drops = diamond(side, vec2(0.053, 0.095), aa);
    paint(ink, SHADE, fade * stroke(length(rising), 0.12, 0.14) * 0.62);
    paint(ink, MIST, fade * (0.92 * seedMark + 0.74 * drops));

    if (berserk)
    {
        float flash = smoothstep(0.0, 0.08, progress) * (1.0 - smoothstep(0.24, 0.55, progress));
        vec2 ray = inSector(rising, angleAt(rising), PI / 6.0, 6.0);
        ray.x -= 0.19 + 0.43 * progress;
        float streaks = diamond(ray, vec2(0.15, 0.045), aa);
        paint(ink, AMBER, flash * (0.82 * seedMark + streaks));
        paint(ink, PEARL, flash * diamond(rising, vec2(0.045, 0.08), aa));
    }
    return ink;
}

void main()
{
    vec2 p = (vUv - 0.5) * u._FieldSize.xy;
    float aa = max(0.012, 0.65 * fwidth(p.x) + 0.45 * fwidth(p.y));
    float radius = u._FlowerArray.x;
    float seconds = u._FlowerArray.y;
    float progress = u._FlowerArray.z;
    float seed = u._FlowerArray.w;
    int phase = int(u._FlowerArrayPhase);
    vec4 ink = vec4(0.0);
    switch (phase)
    {
        case PRAYER_WARMUP:
        case PRAYER_BLOOM:
            ink = prayerField(p, radius, progress, seconds, seed, phase == PRAYER_WARMUP, aa);
            break;
        case BLESSED:
            ink = prayerRecipient(p, radius, progress, seed, aa);
            break;
        case TOXIN_WARMUP:
        case TOXIN_BLOOM:
            ink = toxinField(p, radius, progress, seconds, seed, phase == TOXIN_WARMUP, aa);
            break;
        case POISONED:
        case BERSERK:
            ink = toxinRecipient(p, radius, progress, seed, phase == BERSERK, aa);
            break;
    }
    float alpha = min(0.95, ink.a) * vColor.a;
    if (alpha < 0.003)
        discard;
    outColor = vec4(ink.rgb / max(ink.a, 0.001), alpha) * u._Color;
}
