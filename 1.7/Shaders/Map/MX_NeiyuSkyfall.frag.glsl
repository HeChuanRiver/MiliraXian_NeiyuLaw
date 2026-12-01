#version 450

layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;
layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color; // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _FieldSize;
    vec4 _Timing; // 进度和初相
    float _Phase;
    float _Radius;
} u;

// 与 NeiyuSkyfallEffect 的顺序一致。
const int TAKEOFF = 1;
const int WARNING = 2;
const int ASCENT = 3;
const int DIVE = 4;
const int IMPACT = 5;

const float TAU = 6.28318531;
const vec3 SHADOW = vec3(0.32, 0.39, 0.65);
const vec3 ICE = vec3(0.52, 0.82, 1.0);
const vec3 PINK = vec3(1.0, 0.65, 0.83);
const vec3 WHITE = vec3(0.94, 0.97, 1.0);

float softBand(float distanceToCenter, float width, float aa)
{
    return 1.0 - smoothstep(0.0, width + aa, abs(distanceToCenter));
}

float ovalGlow(vec2 p, vec2 extent, float aa)
{
    return 1.0 - smoothstep(0.0, 1.0, length(p / (extent + vec2(aa * 0.5))));
}

void paint(inout vec4 ink, vec3 color, float amount)
{
    ink += vec4(color * amount, amount);
}

vec2 sector(vec2 p, float angle, float offset, float count, out float index)
{
    float stepAngle = TAU / count;
    index = floor((angle - offset) / stepAngle + 0.5);
    float axisAngle = offset + index * stepAngle;
    vec2 axis = vec2(cos(axisAngle), sin(axisAngle));
    return vec2(dot(p, axis), dot(p, vec2(-axis.y, axis.x)));
}

// 光点的变化取决于扇区和初相，同一次施放中的光点沿固定方向飘散。
float sectorNoise(float index, float count, float seed)
{
    return fract(sin(mod(index, count) * 127.1 + seed * 73.3) * 4375.381);
}

vec4 gathering(vec2 p, float r, float angle, float radius, float t, float seed, float aa, bool takeoff)
{
    vec4 ink = vec4(0.0);
    float strength = takeoff ? pow(1.0 - t, 0.8) : smoothstep(0.0, 0.46, t);
    float flow = takeoff ? 1.0 - pow(1.0 - t, 2.0) : 1.0 - t;
    float reach = radius * mix(0.18, 0.96, flow);
    float index;
    vec2 ray = sector(p, angle, seed + (takeoff ? 0.3 : t * 0.95), 8.0, index);
    vec2 glint = ray - vec2(reach, 0.045 * sin(index * TAU / 8.0 + seed));
    float shape = ovalGlow(glint, vec2(0.23 + 0.28 * flow, 0.14), aa) * smoothstep(0.15, 0.62, reach);
    vec3 tint = mix(ICE, PINK, 0.5 + 0.5 * cos(angle * 3.0 + seed));
    paint(ink, tint, softBand(r - reach, 0.205, aa) * strength * 0.52);
    paint(ink, mix(tint, WHITE, 0.30), shape * strength * 0.77);
    paint(ink, PINK, ovalGlow(p, vec2(0.42, 0.61), aa) * strength * (takeoff ? 0.61 : 0.28));
    paint(ink, WHITE, ovalGlow(p, vec2(0.19, 0.32), aa) * strength * 0.68);
    return ink;
}

vec4 warning(vec2 p, float r, float angle, float radius, float t, float seed, float aa)
{
    vec4 ink = vec4(0.0);
    float arrival = smoothstep(0.0, 0.12, t);
    float pulse = 0.89 + 0.11 * cos(t * TAU);
    float edge = r - radius;
    float sweep = 0.5 + 0.5 * cos(angle * 4.0 + seed - t * TAU);
    vec3 rim = mix(ICE, PINK, 0.28 + sweep * 0.54);
    // 柔光铺在边缘两侧，最亮的一线仍与实际半径重合。
    paint(ink, SHADOW, softBand(edge, 0.19, aa) * arrival * 0.61);
    paint(ink, rim, softBand(edge, 0.25, aa) * arrival * pulse * 0.55);
    paint(ink, WHITE, softBand(edge, 0.072, aa) * arrival * 0.53);
    float inner = r - radius * mix(0.84, 0.26, t);
    paint(ink, mix(PINK, ICE, sweep), softBand(inner, 0.17, aa) * arrival * (0.10 + 0.25 * sweep));
    paint(ink, WHITE, ovalGlow(p, vec2(0.20, 0.28), aa) * arrival * pulse * 0.72);
    paint(ink, PINK, ovalGlow(p, vec2(0.66, 0.72), aa) * arrival * (0.16 + 0.35 * t * t));
    return ink;
}

vec4 flight(vec2 p, float t, float seed, float aa, bool diving)
{
    vec4 ink = vec4(0.0);
    // 坠落时剑尖在霓羽身前，光带向行进方向的后方拖长。
    vec2 q = diving ? p : -p;
    float rear = q.y + (diving ? 0.62 : 0.44);
    float trailLength = diving ? mix(2.25, 6.65, t) : 2.06;
    float body = clamp(rear / trailLength, 0.0, 1.0);
    float envelope = smoothstep(0.0, 0.28, rear) * (1.0 - body) * (1.0 - body);
    float spine = q.x + 0.13 * sin(body * 5.0);
    float strength = diving ? smoothstep(0.0, 0.13, t) : 1.0 - smoothstep(0.48, 1.0, t);
    float seam = sin(body * 7.4 - t * TAU + seed);

    float trail = envelope * strength;
    paint(ink, ICE, softBand(spine, 0.49, aa) * trail * 0.71);
    paint(ink, WHITE, softBand(spine, 0.14, aa) * trail * 0.75);
    float ribbon = (0.32 + 0.60 * body) * seam;
    paint(ink, PINK, softBand(q.x - ribbon, 0.24, aa) * trail * 0.81);
    paint(ink, ICE, softBand(q.x + ribbon, 0.20, aa) * trail * 0.70);

    vec2 blade = q - vec2(0.0, 0.12);
    float bladeProfile = smoothstep(-0.90, -0.04, blade.y) * (1.0 - smoothstep(0.29, 0.74, blade.y));
    float bladeWidth = mix(0.035, 0.34, bladeProfile);
    float guard = ovalGlow(blade - vec2(0.0, 0.41 + 0.25 * blade.x * blade.x), vec2(0.61, 0.17), aa);
    paint(ink, PINK, (softBand(blade.x, bladeWidth, aa) * bladeProfile * 0.72 + guard * 0.65) * strength);
    paint(ink, WHITE, softBand(blade.x, bladeWidth * 0.46, aa) * bladeProfile * strength * 0.85);

    float streakIndex = floor(rear / 0.56);
    float jitter = sectorNoise(streakIndex, 23.0, seed);
    float side = (jitter - 0.5) * (1.34 + body * 1.1);
    vec2 fragment = vec2(q.x - side, mod(rear, 0.56) - 0.28);
    paint(ink, mix(PINK, ICE, jitter),
        ovalGlow(fragment, vec2(0.084, 0.16), aa) * trail * 0.55);
    return ink;
}

vec4 impact(vec2 p, float r, float angle, float radius, float t, float seed, float aa)
{
    vec4 ink = vec4(0.0);
    float expanding = 1.0 - pow(1.0 - t, 4.0);
    float fade = 1.0 - smoothstep(0.25, 1.0, t);
    float flash = 1.0 - smoothstep(0.0, 0.21, t);
    float first = radius * mix(0.21, 1.06, expanding);
    float second = radius * mix(0.10, 0.92, expanding * expanding);
    float shimmer = 0.77 + 0.23 * cos(3.0 * angle + seed + expanding * 2.0);
    paint(ink, ICE, softBand(r - first, 0.30 + 0.14 * expanding, aa) * fade * 0.69);
    paint(ink, WHITE, softBand(r - first, 0.12, aa) * fade * shimmer * 0.58);
    paint(ink, PINK, softBand(r - second, 0.33, aa) * fade * 0.78);
    vec2 hazeExtent = vec2(0.90, 0.72) * radius * mix(0.44, 1.16, expanding);
    paint(ink, mix(ICE, PINK, 0.35), ovalGlow(p, hazeExtent, aa) * fade * (0.25 + 0.35 * flash));
    paint(ink, WHITE, ovalGlow(p, vec2(0.57, 0.69), aa) * flash * 0.93);

    float index;
    vec2 mote = sector(p, angle, seed + 0.17, 14.0, index);
    float jitter = sectorNoise(index, 14.0, seed);
    mote.x -= radius * mix(0.30 + 0.29 * jitter, 0.79 + 0.25 * jitter, expanding);
    mote.y -= 0.12 * sin(jitter * TAU) * expanding;
    float light = ovalGlow(mote, vec2(0.16 + 0.12 * fade, 0.09 + 0.05 * jitter), aa);
    float driftFade = smoothstep(0.04, 0.24, t) * fade * mix(0.58, 0.87, jitter);
    paint(ink, mix(PINK, ICE, jitter), light * driftFade);
    return ink;
}

void main()
{
    vec2 p = (vUv - 0.5) * u._FieldSize.xy + vec2(0.0, u._FieldSize.z * 0.5);
    float aa = max(0.014, max(fwidth(p.x), fwidth(p.y)) * 0.68);
    float t = u._Timing.x;
    float seed = u._Timing.y;
    int phase = int(u._Phase);
    vec4 ink;
    if (phase == ASCENT || phase == DIVE)
    {
        ink = flight(p, t, seed, aa, phase == DIVE);
    }
    else
    {
        float r = length(p);
        float angle = atan(p.y, p.x + 0.000001);
        if (phase == IMPACT)
            ink = impact(p, r, angle, u._Radius, t, seed, aa);
        else if (phase == WARNING)
            ink = warning(p, r, angle, u._Radius, t, seed, aa);
        else
            ink = gathering(p, r, angle, u._Radius, t, seed, aa, phase == TAKEOFF);
    }
    float alpha = min(0.97, ink.a) * vColor.a;
    if (alpha < 0.003)
        discard;
    outColor = vec4(ink.rgb / max(ink.a, 0.001), alpha) * u._Color;
}
