#version 450

// 春泉涌流：地面湿润层 + 水底柔粉水彩暗纹弧（queue 3100，在抓屏 3151 之前）。
// 预乘混合（One / OneMinusSrcAlpha）：alpha 压暗地面，rgb 叠入清凉春碧底色与水底柔粉暗纹；
// 紧随其后的水面折射层会连同湿润草地、暗纹弧和水底手绘花一起折射。

layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;         // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _BloomTint;     // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    // x: 半径（格）, y: 运行秒数, z: 中心脉动 0..1, w: 场随机种子
    vec4 _SpringMeta;    // @default = vec4(6.0, 0.0, 0.0, 0.0)
    // x: 开场漫延半径, y: 收尾退水半径, z: 光幕高度比例, w: 锋面亮棱衰减
    vec4 _SpringTiming;  // @default = vec4(8.0, 8.0, 1.0, 0.0)
    // x: 花旋转弧度, y: 中心花显隐 0..1, z: 中圈暗纹显隐 0..1, w: 水花显隐 0..1
    vec4 _SpringWave;    // @default = vec4(0.0, 1.0, 1.0, 1.0)
    // xy: 四边形覆盖尺寸（格），由 FieldRenderer 传入
    vec4 _FieldSize;     // @default = vec4(15.0, 15.0, 0.0, 0.0)
    float _BloomIntensity; // @default = 1.0
} u;

const float PI = 3.14159265;
const vec3 PINK = vec3(1.00, 0.62, 0.80);
const vec3 PALE_PINK = vec3(1.00, 0.82, 0.90);
const vec3 CREAM = vec3(1.00, 0.96, 0.98);
const vec3 SPRING_JADE = vec3(0.08, 0.23, 0.23);

#include "MX_Noise.glsl"
#include "MX_SpringCellField.glsl"

void main()
{
    float R = u._SpringMeta.x;
    float t = u._SpringMeta.y;
    float pulse = u._SpringMeta.z;
    float seed = u._SpringMeta.w;
    if (R <= 0.05)
    {
        discard;
    }

    vec2 p = (vUv - 0.5) * u._FieldSize.xy;
    float X = p.x;
    float Z = p.y;
    gR2 = R * R;

    bool inside = cellInside(X, Z);
    if (!inside)
    {
        discard;
    }

    buildLevels(X, Z);
    float dEdge = sqrt(dist2At(Z));
    float cellMask = smoothstep(0.0, 0.06, dEdge);

    // 有机液体锋面：开场向外漫延 + 收尾向内退水
    float r = length(p) + 1.0e-5;
    float frontNoise = 0.34 * vnoise(p * 0.75 + vec2(2.1 + seed, -1.3))
        + 0.16 * vnoise(p * 1.80 + vec2(-4.0, 2.7 + seed));
    float rOrg = r + frontNoise;
    float spreadR = u._SpringTiming.x;
    float recedeR = u._SpringTiming.y;
    float spreadMask = 1.0 - smoothstep(spreadR - 0.55, spreadR + 0.05, rOrg);
    float recedeMask = 1.0 - smoothstep(recedeR - 0.55, recedeR + 0.05, rOrg);
    float waterMask = cellMask * spreadMask * recedeMask * vColor.a;
    if (waterMask < 0.002)
    {
        discard;
    }

    // 1) 清亮浅水湿润底：保持比干地面更深润的湿感，只渗入极薄的清凉青碧，避免发灰发雾
    float rimDepth = exp(-dEdge / 0.52) * waterMask;
    float darken = 0.22 * waterMask + 0.06 * rimDepth;
    vec3 light = SPRING_JADE * (0.14 * waterMask + 0.05 * rimDepth);

    // 2) 泉眼中心清透柔粉底晕（克制亮度，保留手绘花蕊与花脉层次不过曝）
    float flowerVis = u._SpringWave.y;
    float centerHalo = exp(-sq(r / 1.65)) * waterMask * flowerVis * (0.09 + 0.05 * pulse);
    float centerCore = exp(-sq(r / 0.72)) * waterMask * flowerVis * (0.04 + 0.03 * pulse);
    light += PALE_PINK * centerHalo + CREAM * centerCore;

    // 3) 中圈若隐若现的断续柔粉水彩暗纹弧（与主花分离、呼应礼裙蕾丝暗纹感）
    float laceVis = u._SpringWave.z;
    if (laceVis > 0.005)
    {
        float rotRad = u._SpringWave.x;
        float ang = atan(Z, X);
        float angL = ang - rotRad * 0.45;
        float lobeSoft = cos(5.0 * (ang - rotRad + PI * 0.5));
        float rScale = R / 6.0;
        float rArc1 = (3.05 + 0.14 * lobeSoft) * rScale;
        float rArc2 = (4.35 - 0.12 * lobeSoft) * rScale;

        float dash1 = smoothstep(-0.15, 0.55, cos(5.0 * (angL + PI * 0.5)));
        float dash2 = smoothstep(-0.05, 0.65, cos(5.0 * (angL + PI * 0.7)));

        float arc1 = exp(-sq((r - rArc1) / 0.056)) * dash1;
        float arc2 = exp(-sq((r - rArc2) / 0.050)) * dash2;
        float midBlush = exp(-sq((r - 3.65 * rScale) / (1.15 * rScale))) * (0.35 + 0.65 * dash1) * 0.038;

        float breath = 0.80 + 0.20 * sin(t * 1.4);
        float laceGlow = (arc1 * 0.18 + arc2 * 0.14 + midBlush) * breath * waterMask * laceVis;
        light += mix(PINK, CREAM, 0.42) * laceGlow;
    }

    vec3 col = light * u._Color.rgb * u._Color.a * vColor.rgb * u._BloomTint.rgb * u._BloomIntensity;
    outColor = vec4(max(col, vec3(0.0)), clamp(darken * u._Color.a, 0.0, 0.92));
}
