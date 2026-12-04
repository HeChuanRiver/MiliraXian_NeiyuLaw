#version 450

// 霜月镜 & 冬季共鸣风铃地面白霜层（queue 3100，抓屏前，预乘混合 One / OneMinusSrcAlpha）。
// 支持两种模式（由 _FrostParams.x 切换）：
//   0 = 霜月镜圆环底脚：穹顶与地面接触处（r == R）温度最低、白冰晶霜最厚，向内外柔和渐消，
//       底脚霜带内半融着清雅的六角雪花装饰；
//   1 = 冬音风铃短时结霜地：实心小圆白冰晶霜，中心略实、向边缘柔和渐消，点缀少量淡雪花。
layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;           // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _BloomTint;       // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    // x: 半径（格）, y: 展开/显隐进度 0..1, z: 运行秒数, w: 随机种子
    vec4 _Meta;            // @default = vec4(4.0, 1.0, 0.0, 0.0)
    // x: 模式(0=霜月镜底脚环, 1=冬音实心霜圆), y: 白霜峰值强度, z: 内渐消宽度(格), w: 外渐消宽度(格)
    vec4 _FrostParams;     // @default = vec4(0.0, 0.60, 0.90, 0.62)
    // xy: 四边形覆盖尺寸（格），由 FieldRenderer 传入
    vec4 _FieldSize;       // @default = vec4(10.0, 10.0, 0.0, 0.0)
    float _BloomIntensity; // @default = 1.0
} u;

const float PI = 3.14159265;
const float TAU = 6.28318530;

#include "MX_Noise.glsl"
#include "MX_SnowflakeShapes.glsl"

void main()
{
    float R = u._Meta.x;
    float env = clamp(u._Meta.y, 0.0, 1.0) * vColor.a * u._Color.a;
    float seed = u._Meta.w;
    if (R <= 0.05 || env <= 0.002)
    {
        discard;
    }

    vec2 p = (vUv - 0.5) * u._FieldSize.xy;
    float r = length(p);
    bool isPatch = u._FrostParams.x > 0.5;
    float peakStrength = u._FrostParams.y;
    float sigInBase = max(u._FrostParams.z, 0.15);
    float sigOutBase = max(u._FrostParams.w, 0.12);

    vec2 ps = p + vec2(seed * 7.13, -seed * 5.37);
    float nMacro = fbm(ps * 0.78 + vec2(1.4, -2.6));
    float nMed = fbm(ps * 2.4 + vec2(-3.5, 4.1));
    float nFine = vnoise(ps * 10.5 + vec2(1.2, -3.4));
    float nSpark = vnoise(ps * 19.0 + vec2(-4.7, 2.1));

    float frostThick = 0.0;
    float chillDarken = 0.0;
    float footShadow = 0.0;
    vec2 flakeAcc = vec2(0.0);

    if (!isPatch)
    {
        // ---- 模式 0：霜月镜接触圆白霜（主要向罩内铺开，罩外仅保留一圈很薄的溢霜） ----
        float dContact = r - (R - 0.10);
        float sigma = dContact <= 0.0
            ? max(0.35, sigInBase + 0.28 * nMacro)
            : max(0.14, sigOutBase + 0.10 * nMacro);

        float coldProfile = exp(-pow(dContact / sigma, 2.0));
        float insideFloor = 1.0 - smoothstep(R - 0.18, R + 0.12, r);
        // 罩内只留很淡的冰晶凉意底纱，避免把穹顶中央糊成一层平雾，把视觉重点留给底脚霜环与冰壳折射
        float interiorVeil = insideFloor * (0.055 + 0.050 * smoothstep(-0.30, 0.55, nMacro) + 0.030 * smoothstep(-0.1, 0.6, nMed));
        float edgeBreakup = 0.18 * nMed + 0.08 * nFine;

        // 1) 紧贴冰壳底脚的适度接触阴影（折中收敛，南侧前弧略实，自然托出接地重量而不发黑）
        float frontArc = smoothstep(0.35, -0.45, p.y / max(R, 0.1));
        float dFoot = r - (R + 0.015 + 0.018 * nMed);
        float creaseShadow = exp(-pow(dFoot / (dFoot < 0.0 ? 0.042 : 0.080), 2.0)) * (0.24 + 0.10 * frontArc);
        float softDropShadow = exp(-pow(max(r - (R - 0.01), 0.0) / 0.19, 2.0))
                             * smoothstep(R - 0.05, R + 0.03, r)
                             * (0.10 + 0.08 * frontArc);
        footShadow = clamp(max(creaseShadow, softDropShadow) * (0.86 + 0.14 * smoothstep(-0.35, 0.55, nFine)), 0.0, 0.36);

        // 2) 沿接缝外缘顺着地表纹理微微爬出的细碎霜晶针（轻柔打破正圆硬边，不抢接触阴影）
        float seamAng = atan(p.y, p.x);
        float tendrilN = vnoise(vec2(seamAng * 22.0 + seed * 13.0, r * 7.5)) * 0.5 + 0.5;
        float tendrilF = vnoise(vec2(seamAng * 54.0 - seed * 19.0, r * 14.0)) * 0.5 + 0.5;
        float outReach = 0.10 + 0.20 * pow(tendrilN, 1.35) * (0.55 + 0.45 * tendrilF);
        float dOut = r - (R - 0.01);
        float needleMask = smoothstep(0.01, 0.07, dOut)
                         * (1.0 - smoothstep(outReach * 0.45, outReach, dOut))
                         * smoothstep(0.36, 0.80, tendrilF * 0.65 + tendrilN * 0.35);

        frostThick = clamp(
            coldProfile * 0.96 + interiorVeil * (1.0 - 0.55 * coldProfile)
                + edgeBreakup * smoothstep(0.05, 0.58, coldProfile) * (1.0 - 0.55 * coldProfile)
                + needleMask * 0.26,
            0.0, 1.0);
        frostThick *= smoothstep(0.04, 0.22, coldProfile + interiorVeil + needleMask * 0.40);

        // 外侧接触阴影槽内温和让出白霜，既显影又不割出硬暗沟
        float shadowFrostCut = smoothstep(R - 0.04, R + 0.04, r) * clamp(footShadow * 1.05, 0.0, 0.45);
        frostThick *= (1.0 - shadowFrostCut);

        // 仅保留极轻的底脚冷色衬底，接触暗沟由 footShadow 独立压实
        chillDarken = clamp(insideFloor * 0.05 + coldProfile * 0.05, 0.0, 0.09);

        // 自然错落分布的多尺度镂空雪花（打破等距正八边形，分为中、小、微三档大小与疏密层次，且整体收小避免透镜放大后显笨重）
        float flakeBand = (1.0 - smoothstep(R - 0.08, R + 0.06, r)) * smoothstep(R * 0.34, R * 0.62, r);
        if (flakeBand > 0.005)
        {
            int seedI = int(seed * 97.0);
            float baseAngle = hash1(seedI + 5) * TAU;
            for (int i = 0; i < 11; i++)
            {
                float h1 = hash1(seedI + i * 29 + 3);
                float h2 = hash1(seedI + i * 47 + 11);
                float h3 = hash1(seedI + i * 71 + 23);
                float h4 = hash1(seedI + i * 97 + 37);

                float ang;
                float rr;
                float rad;
                if (i < 3)
                {
                    // 3 朵中等主雪花：按不等距大弧散开，径向深浅不一
                    float slotA = i == 0 ? 0.0 : (i == 1 ? 2.18 : 4.08);
                    ang = baseAngle + slotA + (h1 - 0.5) * 0.85;
                    rr = R - (0.58 + 0.58 * h2);
                    rad = (0.21 + 0.08 * h3) * (R / 4.0);
                }
                else if (i < 7)
                {
                    // 4 朵精巧小雪花：一部分自然偎在主雪花附近形成疏密错落，一部分落在空隙处
                    int pairIdx = i - 3;
                    float anchorA = pairIdx < 3
                        ? (baseAngle + (pairIdx == 0 ? 0.0 : (pairIdx == 1 ? 2.18 : 4.08)) + (h1 - 0.5) * 1.15)
                        : (baseAngle + 5.25 + (h1 - 0.5) * 1.10);
                    ang = anchorA;
                    rr = R - (0.36 + 0.88 * h2);
                    rad = (0.13 + 0.06 * h3) * (R / 4.0);
                }
                else
                {
                    // 4 朵细碎小冰晶花：用黄金角散落到较宽的内圈与近边处，丰富大小节奏
                    ang = baseAngle + float(i) * 2.3999632 + (h1 - 0.5) * 0.90;
                    rr = R * (0.46 + 0.44 * h2);
                    rad = (0.075 + 0.045 * h3) * (R / 4.0);
                }

                // 三朵主雪花各自对应三种不同造型，其余小雪花随机混搭三种造型，保证花样层次丰富
                int style = i < 3 ? i : int(mod(floor(h4 * 3.0) + float(i), 3.0));
                vec2 fl = evalSnowflake(p, vec2(cos(ang), sin(ang)) * rr, rad, h2 * (PI / 3.0), style);
                float wgt = (0.40 + 0.30 * h1) * flakeBand;
                flakeAcc = max(flakeAcc, fl * wgt);
            }
        }
    }
    else
    {
        // ---- 模式 1：冬音风铃短时结霜地（中心清晰、向边缘柔和渐消） ----
        float rEff = R + 0.26 * nMacro + 0.10 * nMed;
        float core = 1.0 - smoothstep(R * 0.24, rEff + 0.18, r);
        float rimSoft = 1.0 - smoothstep(R * 0.62, rEff + 0.36, r);
        float edgeBreakup = 0.18 * nMed + 0.08 * nFine;
        frostThick = clamp((core * 0.72 + rimSoft * 0.46 + edgeBreakup * rimSoft * (1.0 - 0.45 * core)), 0.0, 1.0);
        frostThick *= smoothstep(0.05, 0.26, rimSoft);
        chillDarken = rimSoft * 0.08;

        // 4 朵大小错落、造型各异的镂空小雪花融在霜地里
        if (rimSoft > 0.02)
        {
            int seedI = int(seed * 131.0);
            float baseA = hash1(seedI + 9) * TAU;
            for (int i = 0; i < 4; i++)
            {
                float h1 = hash1(seedI + i * 29 + 5);
                float h2 = hash1(seedI + i * 43 + 17);
                float h3 = hash1(seedI + i * 67 + 29);
                float ang = baseA + float(i) * 2.3999632 + (h1 - 0.5) * 0.85;
                float rr = R * (0.20 + 0.48 * h2);
                float rad = i < 2
                    ? clamp(R * (0.14 + 0.06 * h1), 0.16, 0.28)
                    : clamp(R * (0.08 + 0.04 * h1), 0.10, 0.18);
                int style = int(mod(float(i) + floor(h3 * 3.0), 3.0));
                vec2 fl = evalSnowflake(p, vec2(cos(ang), sin(ang)) * rr, rad, h1 * (PI / 3.0), style);
                flakeAcc = max(flakeAcc, fl * ((0.42 + 0.20 * h3) * rimSoft));
            }
        }
    }

    float sparkle = smoothstep(0.50, 0.86, nSpark)
        * smoothstep(0.10, 0.72, nFine)
        * smoothstep(0.18, 0.72, frostThick);

    vec3 frostThinCol = vec3(0.90, 0.96, 1.00);
    vec3 frostThickCol = vec3(0.97, 0.99, 1.00);
    vec3 frostCol = mix(frostThinCol, frostThickCol, smoothstep(0.25, 0.78, frostThick));

    // 纯净预乘输出：保证白霜清透柔和，贴边接触阴影真实压暗深土而不被白霜冲淡
    float frostAlpha = clamp(frostThick * peakStrength, 0.0, 0.74);
    float flakeAlpha = clamp(flakeAcc.x * 0.36 + flakeAcc.y * 0.24, 0.0, 0.54);
    float baseDark = clamp(chillDarken + footShadow * (1.0 - chillDarken * 0.5), 0.0, 0.40);
    float outA = clamp(baseDark + frostAlpha * (1.0 - baseDark) + flakeAlpha * (1.0 - frostAlpha) * 0.60, 0.0, 0.86) * env;

    vec3 coolBase = vec3(0.14, 0.22, 0.32) * chillDarken + vec3(0.02, 0.035, 0.055) * footShadow;
    float frostShadowAtten = 1.0 - footShadow * 0.40;
    vec3 rgb = coolBase
        + frostCol * (frostAlpha * 0.94 * frostShadowAtten)
        + vec3(0.98, 1.00, 1.00) * (sparkle * 0.28 * (peakStrength / 0.60) * frostShadowAtten)
        + vec3(0.92, 0.97, 1.00) * (flakeAcc.x * 0.38)
        + vec3(0.99, 1.00, 1.00) * (flakeAcc.y * 0.42);

    rgb *= env * vColor.rgb * u._Color.rgb * u._BloomTint.rgb * u._BloomIntensity;
    if (outA < 0.002 && dot(rgb, rgb) < 1e-6)
    {
        discard;
    }
    outColor = vec4(max(rgb, vec3(0.0)), outA);
}
