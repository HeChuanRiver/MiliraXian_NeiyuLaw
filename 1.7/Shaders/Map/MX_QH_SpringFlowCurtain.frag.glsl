#version 450

// 春泉涌流：动态周向丝带阶梯光幕（queue 3153，加法混合，进泛光）。
// 沿用 MX_QH_SpringFlowBoundary 精确解析格边 SDF（圆滑拐角、零贴图锯齿），
// 新增：开场随水头托起/收尾沉落的动态幕高，以及两道沿边界周向游动的丝带流光波。

layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;         // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _Glow;          // @color @default = vec4(1.0, 0.62, 0.80, 1.0)
    vec4 _BloomTint;     // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    // x: 基准幕高（格）, y: 线宽 σ（格）, z: 光幕增益, w: 保留
    vec4 _Params;        // @default = vec4(0.48, 0.022, 4.20, 0.0)
    // x: 半径（格）, y: 运行秒数, z: 中心脉动 0..1, w: 场随机种子
    vec4 _SpringMeta;    // @default = vec4(6.0, 0.0, 0.0, 0.0)
    // x: 开场漫延半径, y: 收尾退水半径, z: 光幕高度比例 0..1, w: 保留
    vec4 _SpringTiming;  // @default = vec4(8.0, 8.0, 1.0, 0.0)
    // x: 宽（格）, y: 总高（宽 + extraHeight）, z: extraHeight（格）
    vec4 _FieldSize;     // @default = vec4(15.0, 15.65, 0.65, 0.0)
    float _BloomIntensity; // @default = 1.0
} u;

const int CURTAIN_STEPS = 20;
const vec3 CREAM = vec3(1.00, 0.96, 0.98);

#include "MX_SpringCellField.glsl"

float lineFromSquared(float d2, float sigma)
{
    float s2 = max(sigma * sigma, 1.0e-6);
    return exp(-d2 / s2);
}

void main()
{
    float curtainScale = u._SpringTiming.z;
    if (curtainScale <= 0.004)
    {
        discard;
    }

    float R = u._SpringMeta.x;
    float t = u._SpringMeta.y;
    float baseH = u._Params.x;
    float sigma = u._Params.y;
    float gain = u._Params.z;
    gR2 = R * R;

    // FieldRenderer 的四边形：x 居中、z 向北溢出 extraHeight（u._FieldSize.z）。
    float baseSideZ = u._FieldSize.y - u._FieldSize.z;
    float X = (vUv.x - 0.5) * u._FieldSize.x;
    float Z = -baseSideZ * 0.5 + vUv.y * u._FieldSize.y;

    buildLevels(X, Z);
    float ground2 = dist2At(Z);

    // 沿周向游动的两道丝带流光波：轻轻托高幕影并顺着台阶边界流转
    float ang = atan(Z, X);
    float wave1 = pow(max(0.0, 0.5 + 0.5 * cos(2.0 * ang - t * 2.15)), 2.8);
    float wave2 = pow(max(0.0, 0.5 + 0.5 * cos(3.0 * ang + t * 1.35)), 3.6);
    float perimEnergy = 0.62 + 0.65 * wave1 + 0.32 * wave2;
    float localH = baseH * curtainScale * (0.80 + 0.38 * wave1 + 0.16 * wave2);

    float horizon = localH + 4.0 * sigma;
    if (ground2 > horizon * horizon)
    {
        discard;
    }

    float baseLine = lineFromSquared(ground2, sigma) * min(1.0, curtainScale * 1.15)
        * (0.68 + 0.56 * wave1 + 0.24 * wave2);

    float curt = 0.0;
    for (int i = 0; i < CURTAIN_STEPS; i++)
    {
        float uH = (float(i) + 0.5) / float(CURTAIN_STEPS);
        float h = localH * uH;
        float sampleLine = lineFromSquared(dist2At(Z - h), sigma);
        float sw = max(0.0, sin(ang * 7.0 - uH * 5.2 - t * 2.9));
        float silkBand = 0.60 + 0.72 * sw * sw;
        curt += sampleLine * pow(max(1.0 - uH, 0.0), 1.45) * silkBand;
    }
    curt *= (localH / float(CURTAIN_STEPS)) * gain * perimEnergy;

    vec3 col = u._Glow.rgb * (baseLine * 0.78 + curt)
        + CREAM * (baseLine * (0.28 + 0.40 * wave1));
    col *= u._Color.rgb * u._Color.a * vColor.rgb * vColor.a * u._BloomTint.rgb * u._BloomIntensity;
    outColor = vec4(max(col, vec3(0.0)), 1.0);
}
