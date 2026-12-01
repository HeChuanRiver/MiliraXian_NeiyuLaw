#version 450

layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;
layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color; // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _BeheadingState; // 进度、阶段、种子、亮度
    vec4 _BeheadingShape; // 条带的半长、半宽
} u;

// 与 NeiyuBeheadingPhase 一致。
const int WARMUP = 0;
const int DASH = 1;
const int HEAD_CUT = 2;

const float TAU = 6.28318531;
const vec3 ICE = vec3(0.35, 0.80, 1.0);
const vec3 PINK = vec3(1.0, 0.43, 0.72);
const vec3 WHITE = vec3(0.95, 0.98, 1.0);
const vec3 RIFT = vec3(0.10, 0.08, 0.28);

float stroke(float distance, float width, float soft)
{
    return 1.0 - smoothstep(width, width + soft, abs(distance));
}

float diamond(vec2 p, vec2 size)
{
    return 1.0 - smoothstep(0.72, 1.0, dot(abs(p), 1.0 / size));
}

void paint(inout vec4 color, vec3 tint, float alpha)
{
    color += vec4(tint, 1.0) * alpha;
}

vec4 drawWarmup(vec2 p, float t, float seed, float aa)
{
    vec4 light = vec4(0.0);
    float gather = smoothstep(0.06, 0.92, t);
    vec2 focus = vec2(0.46, -0.17);
    for (int i = 0; i < 5; ++i)
    {
        float side = i % 2 == 0 ? 1.0 : -1.0;
        float phase = clamp(t * 1.34 - float(i) * 0.08, 0.0, 1.0);
        float offset = 1.0 - phase;
        vec2 feather = focus + vec2(-offset * (0.82 + float(i) * 0.15),
            side * offset * (0.62 + seed * 0.22)) + vec2(0.0, side * 0.23 * sin(phase * 3.14159));
        vec2 q = p - feather;
        q.y -= q.x * side * 0.53;
        float flicker = smoothstep(0.0, 0.22, phase) * (1.0 - smoothstep(0.66, 1.0, phase));
        paint(light, side > 0.0 ? ICE : PINK, diamond(q, vec2(0.24, 0.074)) * flicker);
    }
    vec2 point = p - focus;
    paint(light, ICE, exp(-dot(point, point) * 19.0) * gather * 0.42);
    paint(light, PINK, diamond(point, vec2(0.58, 0.07)) * gather * 0.72);
    paint(light, WHITE, stroke(point.y, 0.013, aa) * diamond(point, vec2(0.5, 0.24)) * gather);
    return light;
}

vec4 drawDash(vec2 p, float t, float seed, float aa)
{
    vec4 light = vec4(0.0);
    float halfPath = u._BeheadingShape.x - 0.38;
    float route = (p.x + halfPath) / (2.0 * halfPath);
    float taper = (0.35 + 0.65 * sin(clamp(route, 0.0, 1.0) * 3.14159));
    float ends = smoothstep(-0.32, 0.04, halfPath - abs(p.x));
    float fade = 1.0 - smoothstep(0.11, 1.0, t);
    float pulse = 1.0 - smoothstep(0.015, 0.22, abs(route - min(1.0, t * 7.5)));

    float seam = sin(p.x * 4.7 + seed * TAU) * 0.062 * taper;
    float gap = (0.027 + 0.12 * sin(t * 3.14159)) * taper;
    float y = p.y - seam;
    paint(light, RIFT, stroke(y, gap, aa + 0.025) * ends * fade * 0.91);
    paint(light, ICE, stroke(y - gap, 0.015, aa + 0.065) * ends * fade);
    paint(light, PINK, stroke(y + gap, 0.014, aa + 0.073) * ends * fade * 0.93);
    paint(light, WHITE, stroke(y - gap, 0.022, aa) * ends * (0.23 + pulse * 0.76) * fade);

    float segment = p.x * 1.52 + seed * 5.0;
    float side = mod(floor(segment), 2.0) * 2.0 - 1.0;
    float offset = fract(segment) - 0.5;
    vec2 shard = vec2(offset * 0.66, y - side * (gap + 0.15 + t * 0.35));
    shard.y -= shard.x * side * 0.68;
    paint(light, side > 0.0 ? ICE : PINK, diamond(shard, vec2(0.19, 0.071)) * ends * taper * fade * 0.83);
    paint(light, ICE, diamond(vec2(p.x + halfPath, p.y), vec2(0.43, 0.63)) * fade * fade * 0.68);
    return light;
}

void paintFollowThrough(inout vec4 light, vec2 p, float age, float aa, vec2 axis, float reach, vec3 tint)
{
    if (age < 0.0 || age >= 0.34)
        return;

    vec2 local = vec2(dot(p, axis), dot(p, vec2(-axis.y, axis.x)));
    float along = local.x / reach;
    float taper = max(0.0, 1.0 - abs(along));
    float advance = mix(-0.48, 1.0, smoothstep(0.0, 0.075, age));
    float reveal = 1.0 - smoothstep(advance, advance + 0.20, along);
    float fade = 1.0 - smoothstep(0.07, 0.34, age);
    float opacity = reveal * smoothstep(0.0, 0.29, taper) * fade;

    float edge = local.y - (0.23 * along * along - 0.06);
    float width = (0.12 + fade * 0.10) * taper;
    float blade = (1.0 - smoothstep(0.0, aa, edge)) * smoothstep(-width - aa, -aa, edge);
    paint(light, tint, (blade * 0.94 + stroke(edge, 0.016, aa + 0.08) * 0.31) * opacity);
    paint(light, WHITE, stroke(edge, 0.026 * taper, aa) * opacity);
}

vec4 drawImpact(vec2 p, float t, float seed, float aa, bool headCut)
{
    vec4 light = vec4(0.0);
    float bow = p.x * p.x;
    float edge = p.y - (headCut ? 0.16 : 0.31) * bow - p.x * 0.16;
    float reach = headCut ? 2.37 : 1.26;
    float point = 1.0 - smoothstep(0.24, reach, abs(p.x));
    float flash = 1.0 - smoothstep(0.035, 0.25, t);
    float fade = 1.0 - smoothstep(0.14, 0.82, t);
    float spread = 0.03 + t * (headCut ? 0.37 : 0.23);
    float edgeWidth = (headCut ? 0.09 : 0.16) * point;

    paint(light, RIFT, stroke(edge, spread * point, aa + 0.045) * point * fade * 0.94);
    paint(light, ICE, stroke(edge - spread * point, edgeWidth, aa + 0.10) * point * fade * 0.87);
    paint(light, PINK, stroke(edge + spread * point, edgeWidth * 0.52, aa + 0.075) * point * fade);
    paint(light, WHITE, stroke(edge - spread * point, edgeWidth * 0.46, aa) * point * (flash + fade * 0.58));
    paint(light, PINK, diamond(p, vec2(0.74, 0.78)) * flash * 0.73);
    paint(light, WHITE, diamond(vec2(p.x - p.y * 0.25, p.y), vec2(0.19, 0.92)) * flash);

    float angle = atan(p.y, p.x + 0.00001);
    float stepAngle = TAU / (headCut ? 11.0 : 8.0);
    float sector = floor((angle - seed) / stepAngle + 0.5);
    float ray = sector * stepAngle + seed;
    vec2 axis = vec2(cos(ray), sin(ray));
    float variation = fract(sin(mod(sector, headCut ? 11.0 : 8.0) * 12.9898 + seed * 78.23) * 43758.5453);
    vec2 shard = vec2(dot(p, axis), dot(p, vec2(-axis.y, axis.x)));
    shard.x -= 0.22 + (0.54 + variation * 1.20) * (1.0 - (1.0 - t) * (1.0 - t));
    float drift = 1.0 - smoothstep(0.37, 1.0, t);
    vec2 size = vec2(headCut ? 0.29 : 0.20, headCut ? 0.086 : 0.125) * (0.46 + drift * 0.54);
    paint(light, mix(ICE, PINK, variation), diamond(shard, size) * drift);
    paint(light, WHITE, diamond(shard, size * 0.49) * drift * 0.92);

    paintFollowThrough(light, p, t, aa, vec2(0.84, 0.54), headCut ? 2.08 : 1.46, ICE);
    paintFollowThrough(light, p, t - 0.055, aa, vec2(-0.67, 0.74), headCut ? 1.68 : 1.14, PINK);
    return light;
}

void main()
{
    vec2 p = (vUv * 2.0 - 1.0) * u._BeheadingShape.xy;
    float aa = max(0.025, 0.65 * max(fwidth(p.x), fwidth(p.y)));
    float t = u._BeheadingState.x;
    int phase = int(u._BeheadingState.y);
    float seed = u._BeheadingState.z;
    vec4 light;
    if (phase == WARMUP)
        light = drawWarmup(p, t, seed, aa);
    else if (phase == DASH)
        light = drawDash(p, t, seed, aa);
    else
        light = drawImpact(p, t, seed, aa, phase == HEAD_CUT);

    vec2 border = 1.0 - smoothstep(vec2(0.91), vec2(1.0), abs(vUv * 2.0 - 1.0));
    outColor = vec4(light.rgb / max(light.a, 0.0001),
        clamp(light.a * u._BeheadingState.w, 0.0, 1.0) * border.x * border.y) * vColor * u._Color;
}
