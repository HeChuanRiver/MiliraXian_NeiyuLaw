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
const int WARMUP = 0;
const int TAKEOFF = 1;
const int WARNING = 2;
const int ASCENT = 3;
const int DIVE = 4;
const int IMPACT = 5;

const float TAU = 6.28318531;
const vec3 SHADOW = vec3(0.19, 0.24, 0.47);
const vec3 ICE = vec3(0.42, 0.80, 1.0);
const vec3 PINK = vec3(1.0, 0.53, 0.79);
const vec3 WHITE = vec3(0.91, 0.99, 1.0);

float stroke(float d, float width, float aa)
{
    return 1.0 - smoothstep(width, width + aa, abs(d));
}

float diamond(vec2 p, vec2 extent, float aa)
{
    float d = dot(abs(p), 1.0 / extent) - 1.0;
    return 1.0 - smoothstep(0.0, aa / min(extent.x, extent.y), d);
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

// 碎光的变化取决于扇区和初相，同一次施放中的碎光沿固定方向飞散。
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
    vec2 glint = ray - vec2(reach, 0.0);
    float shape = diamond(glint, vec2(0.16 + 0.34 * flow, 0.060), aa);
    float ring = stroke(r - reach, 0.027, aa);
    paint(ink, ICE, ring * strength * 0.58);
    paint(ink, mix(ICE, PINK, mod(index, 2.0)), shape * strength * 0.95);
    paint(ink, WHITE, shape * strength * 0.45);
    paint(ink, PINK, exp(-6.3 * r * r) * strength * (takeoff ? 0.75 : 0.30));
    paint(ink, WHITE, diamond(p, vec2(0.11, 0.28), aa) * strength);
    return ink;
}

vec4 warning(vec2 p, float r, float angle, float radius, float t, float seed, float aa)
{
    vec4 ink = vec4(0.0);
    float arrival = smoothstep(0.0, 0.12, t);
    float pulse = 0.76 + 0.24 * cos(t * (TAU * 2.0));
    float edge = r - radius;
    float index;
    vec2 tick = sector(p, angle, seed, 12.0, index);
    float ticks = diamond(tick - vec2(radius - 0.12, 0.0), vec2(0.19, 0.066), aa);
    vec2 spoke = sector(p, angle, seed - t * 1.30, 6.0, index);
    float inward = diamond(spoke - vec2(radius * mix(0.79, 0.24, t), 0.0), vec2(0.31, 0.060), aa);

    paint(ink, SHADOW, stroke(edge, 0.091, aa) * arrival * 0.74);
    paint(ink, PINK, stroke(edge, 0.043, aa) * arrival * pulse);
    paint(ink, WHITE, stroke(edge, 0.015, aa) * arrival * 0.78);
    paint(ink, ICE, ticks * arrival * 0.85 + inward * arrival * 0.65);
    paint(ink, ICE, stroke(r - radius * mix(0.91, 0.25, t), 0.025, aa) * arrival * 0.38);
    float center = diamond(p, vec2(0.14, 0.23), aa);
    paint(ink, WHITE, center * arrival * pulse);
    paint(ink, PINK, exp(-4.9 * r * r) * arrival * (0.10 + 0.42 * t * t));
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
    float spine = abs(q.x + 0.09 * sin(body * 5.0));
    float strength = diving ? smoothstep(0.0, 0.13, t) : 1.0 - smoothstep(0.48, 1.0, t);
    float seam = sin(body * 7.4 - t * TAU + seed);

    paint(ink, ICE, stroke(spine, 0.18, aa + 0.22) * envelope * strength * 0.70);
    paint(ink, WHITE, stroke(spine, 0.053, aa) * envelope * strength);
    float ribbon = (0.38 + 0.55 * body) * seam;
    paint(ink, PINK, stroke(q.x - ribbon, 0.032, aa + 0.09) * envelope * strength);
    paint(ink, ICE, stroke(q.x + ribbon, 0.038, aa + 0.08) * envelope * strength);

    vec2 blade = q - vec2(0.0, 0.12);
    float bladeEdge = diamond(blade, vec2(0.32, 0.88), aa);
    float bladeCore = diamond(blade, vec2(0.14, 0.70), aa);
    float guard = diamond(blade - vec2(0.0, 0.45), vec2(0.57, 0.10), aa);
    paint(ink, SHADOW, bladeEdge * 0.38 * strength);
    paint(ink, PINK, (bladeEdge * 0.63 + guard * 0.55) * strength);
    paint(ink, WHITE, (bladeCore + guard * 0.30) * strength);

    float streakIndex = floor(rear / 0.56);
    float jitter = sectorNoise(streakIndex, 23.0, seed);
    float side = (jitter - 0.5) * (1.34 + body * 1.1);
    vec2 fragment = vec2(q.x - side, mod(rear, 0.56) - 0.28);
    paint(ink, mix(PINK, ICE, jitter),
        diamond(fragment, vec2(0.061, 0.21), aa) * envelope * strength * 0.70);
    return ink;
}

vec4 impact(vec2 p, float r, float angle, float radius, float t, float seed, float aa)
{
    vec4 ink = vec4(0.0);
    float expanding = 1.0 - pow(1.0 - t, 4.0);
    float fade = 1.0 - smoothstep(0.30, 1.0, t);
    float flash = 1.0 - smoothstep(0.0, 0.155, t);
    float first = radius * mix(0.21, 1.06, expanding);
    float second = radius * mix(0.10, 0.92, expanding * expanding);
    float wave = stroke(r - first, 0.052, aa + 0.10 * fade);
    paint(ink, ICE, wave * fade * 0.83);
    paint(ink, WHITE, stroke(r - first + 0.025, 0.020, aa) * fade);
    paint(ink, PINK, stroke(r - second, 0.035, aa + 0.065) * fade * 0.78);
    paint(ink, ICE, exp(-1.9 * r * r) * flash);
    paint(ink, WHITE, exp(-5.4 * r * r) * flash * 2.3);

    float index;
    vec2 cut = sector(p, angle, seed, 7.0, index);
    float edge = sectorNoise(index, 7.0, seed);
    float tip = radius * mix(0.55, 1.02, edge) * mix(0.50, 1.0, expanding);
    float along = clamp(cut.x / max(0.05, tip), 0.0, 1.0);
    float bend = 0.10 * sin(along * 9.0 + edge * TAU) * along;
    float fissure = stroke(cut.y - bend, 0.018 + 0.043 * (1.0 - along), aa)
        * smoothstep(0.03, 0.36, cut.x) * (1.0 - smoothstep(0.81, 1.0, along));
    paint(ink, mix(ICE, PINK, edge), fissure * fade * (0.71 + flash * 0.48));

    vec2 shard = sector(p, angle, seed + 0.17, 18.0, index);
    float jitter = sectorNoise(index, 18.0, seed);
    shard.x -= radius * mix(0.18 + 0.34 * jitter, 0.83 + 0.23 * jitter, expanding);
    float spark = diamond(shard, vec2(0.11 + 0.23 * fade, 0.035 + 0.025 * jitter), aa);
    paint(ink, mix(PINK, WHITE, jitter), spark * fade * (0.55 + 0.45 * cos(t * 16.0 + jitter * TAU)));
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
