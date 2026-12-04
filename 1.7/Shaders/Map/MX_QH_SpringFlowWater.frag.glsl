#version 450

// 春泉涌流：柔润卡通水彩活水面（queue 3151，复用 DistortionBackground 抓屏点）。
// 包含：
//   - C2 五次平滑域扭曲柔滑折射（中心差分，近景无晶格折痕与撕裂）
//   - 对齐五片手绘花瓣方向的五瓣花形涌泉波（中心最强、向外缓衰）
//   - 稀疏七处程序化清透水花涟漪
//   - 水底发光大花的微色散发光折射
//   - 单调柔边水彩表层波光与贴边春粉光幕倒影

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
    // xy: 每格对应屏幕 UV（x 正、y 负）
    vec4 _DistortScale;  // @default = vec4(0.0, 0.0, 0.25, 0.05)
    // xy: 四边形覆盖尺寸（格）
    vec4 _FieldSize;     // @default = vec4(15.0, 15.0, 0.0, 0.0)
    float _BloomIntensity; // @default = 1.0
} u;

layout(set = 2, binding = 1) uniform sampler2D _MainTex; // @default = white
layout(set = 2, binding = 2) uniform sampler2D _GrabDistortionBackground;

const float PI = 3.14159265;
const float TAU = 6.28318530;
const int SPLASH_COUNT = 7;

const vec3 PINK = vec3(1.00, 0.62, 0.80);
const vec3 PALE_PINK = vec3(1.00, 0.82, 0.90);
const vec3 CREAM = vec3(1.00, 0.96, 0.98);
const vec3 AQUA = vec3(0.66, 0.92, 0.88);

#include "MX_Noise.glsl"
#include "MX_SpringCellField.glsl"

float hash1(float n)
{
    return fract(sin(n * 127.1 + 311.7) * 43758.5453123);
}

// 精确还原 v2.9 预览的三层柔润卡通水波高度（搭配精确整数哈希 hashInt，杜绝晶格跳变）
vec3 baseWaterSample(vec2 p, vec2 dir, float r, float t, float seed)
{
    vec2 flow = p - dir * (t * 0.18);
    float wx = vnoise(flow * 1.15 + vec2(t * 0.14 + 3.1 + seed, -t * 0.12 + 7.4));
    float wz = vnoise(flow * 1.15 + vec2(-t * 0.13 + 11.7, t * 0.15 + 1.9 + seed));

    vec2 p1 = rot2(flow + vec2(wx, wz) * 0.24, 0.48);
    vec2 p2 = rot2(p + vec2(wx, wz) * 0.18, -1.08);

    float nMed = vnoise(p1 * 1.95 + vec2(t * 0.24, -t * 0.20));
    float nFine = vnoise(p2 * 3.55 + vec2(-t * 0.34, t * 0.30));
    float nMicro = vnoise(p1 * 5.20 + vec2(nFine * 0.35 + t * 0.40, -nMed * 0.35 - t * 0.36));

    float microW = 0.25 + 0.75 * smoothstep(0.60, 1.95, r);
    float h = 0.015 * nMed + 0.0072 * nFine * (0.60 + 0.40 * microW) + 0.0022 * nMicro * microW;
    return vec3(h, nMed, nFine);
}

void main()
{
    float R = u._SpringMeta.x;
    float t = u._SpringMeta.y;
    float seed = u._SpringMeta.w;
    if (R <= 0.05)
    {
        discard;
    }

    vec2 p = (vUv - 0.5) * u._FieldSize.xy;
    float X = p.x;
    float Z = p.y;
    gR2 = R * R;

    if (!cellInside(X, Z))
    {
        discard;
    }

    buildLevels(X, Z);
    float dEdge = sqrt(dist2At(Z));
    float cellMask = smoothstep(0.0, 0.06, dEdge);

    float r = length(p) + 1.0e-5;
    vec2 dir = p / r;
    float ang = atan(Z, X);

    float frontNoise = 0.34 * vnoise(p * 0.75 + vec2(2.1 + seed, -1.3))
        + 0.16 * vnoise(p * 1.80 + vec2(-4.0, 2.7 + seed));
    float rOrg = r + frontNoise;
    float spreadR = u._SpringTiming.x;
    float recedeR = u._SpringTiming.y;
    float curtainH = u._SpringTiming.z;
    float frontFade = u._SpringTiming.w;

    float spreadMask = 1.0 - smoothstep(spreadR - 0.55, spreadR + 0.05, rOrg);
    float recedeMask = 1.0 - smoothstep(recedeR - 0.55, recedeR + 0.05, rOrg);
    float waterMask = cellMask * spreadMask * recedeMask * vColor.a;
    if (waterMask < 0.002)
    {
        discard;
    }

    float frontCrest = exp(-sq((rOrg - (spreadR - 0.18)) / 0.22)) * frontFade * cellMask;

    // ---- 1) 基础三层细噪声坡度法线（对称中心差分，与 v2.9 预览一致） ----
    vec3 base0 = baseWaterSample(p, dir, r, t, seed);
    float nMed = base0.y;
    float nFine = base0.z;
    const float eps = 0.025;
    float inv2Eps = 1.0 / (2.0 * eps);
    float hx = (baseWaterSample(p + vec2(eps, 0.0), dir, r, t, seed).x
        - baseWaterSample(p - vec2(eps, 0.0), dir, r, t, seed).x) * inv2Eps;
    float hz = (baseWaterSample(p + vec2(0.0, eps), dir, r, t, seed).x
        - baseWaterSample(p - vec2(0.0, eps), dir, r, t, seed).x) * inv2Eps;
    vec2 baseN = vec2(-hx, -hz) * waterMask;

    // ---- 2) 对齐五片手绘花瓣方向的五瓣花形涌泉波（精确还原 v2.9 参数，与 SpringFlowEmitter 2.15s 同拍） ----
    float rotRad = u._SpringWave.x;
    float petalPhase = 5.0 * (ang - rotRad + PI * 0.5);
    float petalLobe = cos(petalPhase);
    float petalDtheta = -5.0 * sin(petalPhase);
    float lobeAmp = 0.12;
    float denom = 1.0 + lobeAmp * petalLobe;
    float invDenom = 1.0 / max(denom, 0.5);
    float rWarped = (r * invDenom) + 0.13 * nMed + 0.045 * nFine;

    float tangK = -(lobeAmp * petalDtheta) * invDenom;
    vec2 wn = normalize(vec2(dir.x - dir.y * tangK, dir.y + dir.x * tangK));

    vec2 waveN = vec2(0.0);
    float waveCrestMask = 0.0;
    const float WAVE_START = 0.30;
    const float WAVE_INTERVAL = 2.15;
    const float WAVE_CYCLE = 4.30;
    for (int k = 0; k < 2; k++)
    {
        float age = (t - WAVE_START) - float(k) * WAVE_INTERVAL;
        if (age < 0.0)
        {
            continue;
        }
        float uu = fract(age / WAVE_CYCLE);
        float ringR = 0.25 + pow(max(uu, 0.0), 0.90) * max(R - 0.35, 1.0);
        float fade = smoothstep(0.0, 0.07, uu) * pow(max(1.0 - uu, 0.0), 0.85);
        float wc = 0.115 + 0.055 * uu;
        float crest = exp(-sq((rWarped - ringR) / wc)) * fade * 0.48;
        float trough = exp(-sq((rWarped - (ringR - 0.15 - 0.03 * uu)) / (wc * 1.15))) * fade * (-0.22);
        waveN += wn * ((crest + trough) * waterMask);
        waveCrestMask += clamp(crest / 0.44, 0.0, 1.0) * waterMask;
    }

    // ---- 3) 稀疏七处清透卡通水花涟漪（精确还原 v2.9 参数） ----
    vec2 splashN = vec2(0.0);
    float splashRingGlow = 0.0;
    float splashSpark = 0.0;
    float splashVis = u._SpringWave.w;
    float maxValidR = min(spreadR, recedeR) - 0.25;
    if (splashVis > 0.01 && R > 1.8)
    {
        for (int i = 0; i < SPLASH_COUNT; i++)
        {
            float fi = float(i);
            float h1 = hash1(fi * 17.3 + seed * 13.7);
            float h2 = hash1(fi * 31.1 + seed * 7.9);
            float h3 = hash1(fi * 47.7 + seed * 23.1);
            float sAng = (fi / float(SPLASH_COUNT)) * TAU + (h1 - 0.5) * 0.56;
            float sRad = mix(min(1.85, R * 0.45), max(R - 0.95, 2.0), h2);
            if (sRad > maxValidR)
            {
                continue;
            }
            vec2 sp = vec2(cos(sAng), sin(sAng)) * sRad;
            vec2 ds = p - sp;
            float maxR = mix(0.42, 0.62, h3);
            float d2 = dot(ds, ds);
            float bound = maxR + 0.24;
            if (d2 > bound * bound)
            {
                continue;
            }

            float dRaw = sqrt(d2) + 1.0e-4;
            vec2 uDir = ds / dRaw;
            float dLoc = dRaw + 0.024 * nFine;
            float rate = mix(0.30, 0.42, h1);
            float ph = fract(fi / float(SPLASH_COUNT) + (h3 - 0.5) * 0.16);
            float cyc = fract(t * rate + ph);

            float pop = pow(max(0.0, 1.0 - cyc / 0.22), 1.7);
            splashSpark += exp(-sq(dRaw / 0.055)) * pop * 0.58 * splashVis;

            float ringR0 = 0.11 + maxR * pow(max(cyc, 0.0), 0.85);
            float rFade = smoothstep(0.0, 0.09, cyc) * pow(max(0.0, 1.0 - cyc / 0.90), 1.35) * splashVis;
            for (int j = 0; j < 2; j++)
            {
                float rj = ringR0 - float(j) * 0.12;
                if (rj <= 0.07)
                {
                    continue;
                }
                float wj = max(0.028, rj * 0.095);
                float rv = exp(-sq((dLoc - rj) / wj)) * rFade * (j == 0 ? 1.0 : 0.50) * 0.46;
                float tilt = rv * (j == 0 ? 1.0 : -0.45);
                splashN += uDir * tilt;
                if (j == 0)
                {
                    splashRingGlow += rv * 0.55;
                }
            }
        }
    }

    // ---- 4) 合成法线与校准后的屏幕 UV 折射（精确还原 v2.9 参数） ----
    vec2 nTot = (baseN + waveN * 0.72 + splashN * 0.76) * waterMask;
    vec2 dispCells = clamp(-nTot * 0.24, vec2(-0.105), vec2(0.105)) * waterMask;

    vec2 grabUv = gl_FragCoord.xy / vec2(textureSize(_GrabDistortionBackground, 0));
    vec2 uvOffset = dispCells * u._DistortScale.xy;
    vec3 refr = texture(_GrabDistortionBackground, grabUv + uvOffset).rgb;

    // ---- 5) 清亮浅水微吸收 + 水底发光大花的微色散发光折射 ----
    vec3 refrR = texture(_GrabDistortionBackground, grabUv + uvOffset * 1.30).rgb;
    vec3 refrB = texture(_GrabDistortionBackground, grabUv + uvOffset * 0.70).rgb;
    vec3 refrDisp = vec3(refrR.r, refr.g, refrB.b);

    float flowerRegion = exp(-sq(r / 2.25)) * u._SpringWave.y;
    float brightFlower = smoothstep(0.28, 0.70, max(refr.r, refr.b)) * flowerRegion;
    float slopeTot = length(nTot);
    vec3 dispersionEdge = max(refrDisp - refr, vec3(0.0)) * (0.55 * brightFlower);
    vec3 crestGlow = refr * (0.28 * brightFlower * smoothstep(0.06, 0.25, slopeTot));
    vec3 pulseLuster = refr * (0.30 * brightFlower * u._SpringMeta.z);

    float poolRimWash = exp(-dEdge / 0.75) * waterMask;
    vec3 shallowAbsorb = mix(vec3(1.0), vec3(0.92, 1.00, 1.01), waterMask * (0.45 + 0.30 * poolRimWash));
    refr = refr * shallowAbsorb + dispersionEdge + crestGlow + pulseLuster;

    // ---- 6) 精确还原 v2.9 卡通水彩风表层波光与边界春粉倒影 ----
    vec2 SUN2D = normalize(vec2(-0.58, 0.81));
    float towardWs = dot(waveN * 0.90 + splashN * 0.95, SUN2D);
    float troughShade = clamp(-towardWs, 0.0, 0.85) * 0.07 * waterMask;
    refr *= (1.0 - troughShade);

    vec3 n3 = normalize(vec3(-nTot.x, 0.28, -nTot.y));
    vec3 L3 = normalize(vec3(-0.42, 0.62, 0.66));
    vec3 H3 = normalize(L3 + vec3(0.0, 1.0, 0.0));
    float ndh3 = clamp(dot(n3, H3), 0.0, 1.0);

    float toonShimmer = smoothstep(0.925, 0.975, ndh3) * smoothstep(0.05, 0.18, slopeTot) * waterMask;
    float toonSparkle = smoothstep(0.972, 0.995, ndh3) * smoothstep(0.08, 0.22, slopeTot) * waterMask;
    float waveRibbon = smoothstep(0.06, 0.42, towardWs) * (0.35 + 0.65 * clamp(waveCrestMask, 0.0, 1.0)) * waterMask;
    float splashRim = smoothstep(0.08, 0.36, splashRingGlow) * (0.50 + 0.50 * smoothstep(-0.1, 0.3, towardWs)) * waterMask;

    vec3 pastelAqua = CREAM * 0.55 + AQUA * 0.32 + PALE_PINK * 0.13;
    vec3 pastelPink = CREAM * 0.62 + PALE_PINK * 0.38;
    vec3 surfaceSpec = pastelAqua * (toonShimmer * 0.14 + splashRim * 0.13)
        + pastelPink * (waveRibbon * 0.16 + splashSpark * 0.50 * waterMask)
        + CREAM * (toonSparkle * 0.22);

    vec3 frontCol = pastelPink * (frontCrest * 0.30);

    float perimWave1 = pow(max(0.0, 0.5 + 0.5 * cos(2.0 * ang - t * 2.15)), 2.8);
    float perimWave2 = pow(max(0.0, 0.5 + 0.5 * cos(3.0 * ang + t * 1.35)), 3.6);
    float perimEnergy = 0.62 + 0.65 * perimWave1 + 0.32 * perimWave2;

    float edgeBand = exp(-dEdge / 0.46) * waterMask * curtainH;
    float edgeRipple = 0.58 + 0.42 * smoothstep(-0.35, 0.55, nFine);
    vec3 edgeRefl = PINK * (edgeBand * edgeRipple * perimEnergy * 0.24);

    vec3 finalRgb = refr + surfaceSpec + frontCol + edgeRefl;
    outColor = vec4(max(finalRgb, vec3(0.0)) * u._Color.rgb * vColor.rgb, u._Color.a * waterMask);
}
