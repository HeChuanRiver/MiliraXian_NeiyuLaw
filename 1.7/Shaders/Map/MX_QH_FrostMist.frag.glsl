#version 450

// 干冷翻涌寒雾（queue 3152，Alpha 混合，不进泛光）。
// 支持受击/命中团雾（_MistMeta.w = 0）和碎镜 5.5 格贴地翻涌寒雾气浪（_MistMeta.w = 1）。
layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;      // @color @default = vec4(0.86, 0.94, 0.98, 1.0)
    // x: 当前半径（格）, y: 运行秒数, z: 淡入淡出强度 0..1, w: 模式(0=团雾, 1=碎镜翻涌气浪)
    vec4 _MistMeta;   // @default = vec4(1.3, 0.0, 1.0, 0.0)
    // x: 峰值透明度, y: 随机种子, z/w: 保留
    vec4 _MistExtra;  // @default = vec4(0.48, 0.0, 0.0, 0.0)
    // xy: 四边形覆盖尺寸（格）
    vec4 _FieldSize;  // @default = vec4(4.0, 4.0, 0.0, 0.0)
} u;

#include "MX_Noise.glsl"

void main()
{
    float rNow = u._MistMeta.x;
    float age = u._MistMeta.y;
    float fade = clamp(u._MistMeta.z, 0.0, 1.0) * vColor.a * u._Color.a;
    bool isWave = u._MistMeta.w > 0.5;
    float peakAlpha = u._MistExtra.x;
    float seed = u._MistExtra.y;
    if (rNow <= 0.05 || fade <= 0.002)
    {
        discard;
    }

    vec2 p = (vUv - 0.5) * u._FieldSize.xy;
    float dist = length(p) + 1e-5;
    vec2 dir = p / dist;
    float adv = age * 1.35;

    float n1 = fbm((p - dir * adv) * 1.15 + vec2(seed * 3.7, -seed * 2.1));
    float n2 = fbm((p - dir * adv * 0.6) * 2.50 + vec2(-seed * 1.9, seed * 4.3));
    float billow = smoothstep(-0.42, 0.62, 0.62 * n1 + 0.38 * n2);

    float radial;
    if (isWave)
    {
        // 不规则翻涌的干冷寒雾气浪（绝不做死板的圆形音爆泡）
        float plume = 0.5 + 0.5 * fbm(p * 0.65 + vec2(-seed * 1.3, seed * 2.1));
        float rIrreg = dist + (0.42 * rNow) * (0.48 - billow) + (0.22 * rNow) * (0.5 - plume);
        float outerM = 1.0 - smoothstep(rNow * 0.64, rNow * 1.08, rIrreg);
        float innerClear = smoothstep(rNow * 0.12, rNow * 0.52, rIrreg);
        radial = outerM * (0.28 + 0.72 * innerClear) * (0.55 + 0.45 * plume);
    }
    else
    {
        float rWarped = dist + (0.28 * rNow) * (0.5 - billow);
        radial = 1.0 - smoothstep(rNow * 0.25, rNow * 1.08, rWarped);
    }

    float dust = smoothstep(0.62, 0.92, vnoise(p * 14.0 + vec2(seed, -seed))) * radial;
    float alpha = clamp(radial * (0.38 + 0.62 * billow) * fade * peakAlpha, 0.0, 0.62);
    if (alpha < 0.003)
    {
        discard;
    }

    vec3 col = u._Color.rgb * vColor.rgb * (0.90 + 0.10 * billow) + vec3(1.0) * (dust * 0.28);
    outColor = vec4(max(col, vec3(0.0)), alpha);
}
