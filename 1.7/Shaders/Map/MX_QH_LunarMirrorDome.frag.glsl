#version 450

// 霜月镜 3D 微雾面冰穹顶（queue 3151，复用 DistortionBackground 抓屏点，Alpha 混合，不进泛光）。
// 沿用 MX_QH_BellWave 的精确俯视视线与压扁半球求交逻辑（x^2 + z^2 + (h/k)^2 = r^2）：
//   - 轻微 5-tap 雾面磨砂抓屏折射 + 微弱 RGB 色散
//   - 内部冰絮、大块微切面光影、底脚轻爬霜、左上柔弧高光、背光侧内部焦散与暗边轮廓
//   - 随耐久在 3D 球面上渐显的内折残血冰裂（临界破盾前闪白）
//   - 至多 3 个局部 3D 受击点的蛛网细冰裂（绝不画跨球能量传导环）
layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;         // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    // x: 半径（格）, y: 穹顶高度比 k (默认 0.52), z: 显隐强度 0..1, w: 种子
    vec4 _DomeMeta;      // @default = vec4(4.0, 0.52, 1.0, 0.0)
    // x: 残血受损度 0..1 (1-hpFrac), y: 临界碎镜闪白 0..1, z: 雾面磨砂强度 (默认 1.0), w: 保留
    vec4 _DomeState;     // @default = vec4(0.0, 0.0, 1.0, 0.0)
    // xy: 相机中心相对冰穹中心的格偏移 (camX-originX, camZ-originZ), z: 虚拟视点高度, w: 正交半高
    vec4 _CamOffset;     // @default = vec4(0.0, 0.0, 22.0, 16.0)
    // xyz: 游戏内实时太阳/月亮单位方向, w: 天体光照强度
    vec4 _SunLight;      // @default = vec4(-0.56, 0.42, 0.71, 0.85)
    // rgb: 游戏内实时天空色 (SkyManager.CurSky.colors.sky), a: 天空亮度 curSky.glow
    vec4 _SkyColor;      // @default = vec4(0.84, 0.92, 1.00, 1.0)
    // 三个并发局部 3D 受击点：xyz = 相对圆心的 3D 撞击点 (ix, iz, ih)，w = 受击经过秒数（<0 表示空闲）
    vec4 _Impact0;       // @default = vec4(0.0, 0.0, 0.0, -1.0)
    vec4 _Impact1;       // @default = vec4(0.0, 0.0, 0.0, -1.0)
    vec4 _Impact2;       // @default = vec4(0.0, 0.0, 0.0, -1.0)
    // xy: 每格对应屏幕 UV（y 带方向符号），由 frame.screenPerCell 自动传入
    vec4 _DistortScale;  // @default = vec4(0.0, 0.0, 0.25, 0.05)
    // xy: 四边形覆盖尺寸（格）, z: 向北额外高度 extraHeight（格），由 FieldRenderer 传入
    vec4 _FieldSize;     // @default = vec4(10.0, 13.0, 3.0, 0.0)
} u;

layout(set = 2, binding = 1) uniform sampler2D _MainTex; // @default = white
layout(set = 2, binding = 2) uniform sampler2D _GrabDistortionBackground;

const float PI = 3.14159265;
const float TAU = 6.28318530;
const float T_WALL = 0.15;

#include "MX_Noise.glsl"
#include "MX_LunarMirrorCracks.glsl"
#include "MX_LunarMirrorFlare.glsl"

bool chords(float X, float Y, float rho, float k, out float z1, out float z2u, out float z2)
{
    float k2 = k * k;
    float A = 1.0 + 1.0 / k2;
    float B = -2.0 * Y / k2;
    float C = X * X + Y * Y / k2 - rho * rho;
    float D = B * B - 4.0 * A * C;
    float sq = sqrt(max(D, 0.0));
    z1 = (-B - sq) / (2.0 * A);
    z2u = (-B + sq) / (2.0 * A);
    z2 = min(z2u, Y);
    return rho > 0.0 && D > 0.0 && z1 < Y;
}

// 按屏幕像素尺寸做极轻微的 1px 柔化（只用在冰壁厚边，绝不按格子偏移，避免把小人照出重影散光）
vec3 sampleRimSoftBg(vec2 uv, vec2 pxStep, float blend)
{
    vec3 c0 = texture(_GrabDistortionBackground, uv).rgb;
    if (blend <= 0.01)
    {
        return c0;
    }
    vec3 c1 = texture(_GrabDistortionBackground, uv + vec2(pxStep.x, 0.0)).rgb;
    vec3 c2 = texture(_GrabDistortionBackground, uv - vec2(pxStep.x, 0.0)).rgb;
    vec3 c3 = texture(_GrabDistortionBackground, uv + vec2(0.0, pxStep.y)).rgb;
    vec3 c4 = texture(_GrabDistortionBackground, uv - vec2(0.0, pxStep.y)).rgb;
    vec3 avg = (c0 * 4.0 + c1 + c2 + c3 + c4) * (1.0 / 8.0);
    return mix(c0, avg, blend);
}

void main()
{
    float r = u._DomeMeta.x;
    float k = max(u._DomeMeta.y, 0.08);
    float env = clamp(u._DomeMeta.z, 0.0, 1.0) * vColor.a * u._Color.a;
    float seed = u._DomeMeta.w;
    if (r <= 0.05 || env <= 0.002)
    {
        discard;
    }

    vec2 p = vec2(
        (vUv.x - 0.5) * u._FieldSize.x,
        vUv.y * u._FieldSize.y - 0.5 * (u._FieldSize.y - u._FieldSize.z));

    // 提前算出实时天体方向、天色与远距视点（球外区域也能平滑叠加镜头虹彩眩光）
    vec3 L = normalize(u._SunLight.xyz);
    float sunIntensity = clamp(u._SunLight.w, 0.35, 1.25);
    vec3 rawSky = clamp(u._SkyColor.rgb, vec3(0.08), vec3(1.15));
    float skyGlow = clamp(u._SkyColor.a, 0.0, 1.0);
    vec3 celestCol = mix(vec3(0.88, 0.93, 1.00), mix(rawSky * 1.12, vec3(1.00, 0.99, 0.97), 0.58), skyGlow);

    float eyeH = max(u._CamOffset.z, 36.0);
    vec2 camRel = clamp(u._CamOffset.xy, vec2(-22.0), vec2(22.0)) * 0.78;
    vec3 eyePos = vec3(camRel.x, camRel.y - eyeH * 0.88, eyeH);

    float quadEdgeDist = min(min(vUv.x, 1.0 - vUv.x), min(vUv.y, 1.0 - vUv.y));
    float quadFade = smoothstep(0.0, 0.12, quadEdgeDist);
    vec3 lensFlare = evalReflectionVeil(
        p, r, k, L, eyePos, u._CamOffset.xy, u._CamOffset.w, celestCol, sunIntensity, env, quadFade);

    float a1, a2u, a2;
    if (!chords(p.x, p.y, r, k, a1, a2u, a2))
    {
        if (max(lensFlare.r, max(lensFlare.g, lensFlare.b)) <= 0.002)
        {
            discard;
        }
        // 球面之外以预乘加法叠加纯光学镜头虹彩，绝不压暗背景
        outColor = vec4(lensFlare, 0.0);
        return;
    }

    float b1, b2u, b2;
    bool vi = chords(p.x, p.y, max(r - T_WALL, 0.01), k, b1, b2u, b2);
    float f1 = vi ? b1 : a2;
    float k0 = vi ? b2u : a2;
    float fl = max(min(f1, p.y) - a1, 0.0);
    float bl = max(a2 - k0, 0.0);

    float h1 = max(p.y - a1, 0.0);
    vec3 p3 = vec3(p.x, a1, h1);
    vec3 nGeom = normalize(vec3(p.x, a1, h1 / (k * k)));

    // 内部柔和冰絮与细微冰晶尘点（完全去掉会造成浴室磨砂玻璃凹凸感的法线噪波）
    vec2 uIce = vec2(p.x * 0.85, (a1 * 0.72 + h1 * 0.95) * 0.85) + vec2(seed * 3.1, -seed * 2.3);
    float w1 = fbm(uIce * 1.1 + vec2(2.3, -1.7));
    float w2 = fbm(uIce * 2.3 + vec2(-4.1, 3.2) + 0.35 * vec2(w1, -w1));
    float internalCloud = smoothstep(0.06, 0.70, 0.55 * w1 + 0.45 * w2);
    float microSpeck = smoothstep(0.66, 0.93, vnoise(uIce * 13.5 + vec2(1.1, -2.4))) * (0.35 + 0.65 * internalCloud);

    // 纯净平滑的 3D 完整半球法线
    vec3 nIce = nGeom;

    // ---- 1) 远距正交视点：与俯视角基本对齐，平移镜头只产生自然的轻微视角偏转（反射远方天光而非镜头自发光） ----
    const float invS2 = 0.70710678;
    const vec3 V_geom = vec3(0.0, -invS2, invS2); // 固定几何投影方向（保证外轮廓平滑连续）
    vec3 V_cam = normalize(eyePos - p3 * 0.25);
    // 保证反射光线始终留在球面外侧，避免在最外轮廓处穿进球内
    vec3 V_refl = normalize(V_cam + nIce * max(0.0, 0.04 - dot(nIce, V_cam)));

    float ndotvGeom = clamp(dot(nIce, V_geom), 0.0, 1.0);
    float ndotvCam = clamp(dot(nIce, V_refl), 0.0, 1.0);
    float graze = 1.0 - ndotvGeom;
    float fresnelCam = 0.04 + 0.96 * pow(1.0 - ndotvCam, 2.8);
    float fresnelGeom = 0.04 + 0.96 * pow(graze, 2.3);

    float s2 = 1.41421356 / T_WALL;
    float nearThick = min(fl * s2, 4.2);
    float smoothDepth = 1.25 + 3.45 * pow(graze, 1.30);
    float rimBendWeight = smoothstep(0.24, 0.92, graze);

    vec2 texSize = vec2(textureSize(_GrabDistortionBackground, 0));
    float pxInCells = 1.0 / max(abs(u._DistortScale.x) * texSize.x, 12.0);

    // 提前算出残血硬折冰裂与局部 3D 受击裂纹，让裂口边缘的微错位也参与背景折射
    float dmg = clamp(u._DomeState.x, 0.0, 1.0);
    float windup = clamp(u._DomeState.y, 0.0, 1.0);
    float darkCrack, litCrack, shardBright;
    vec2 shardShift;
    evalDamageCracks(p3, r, k, max(dmg, windup), seed, pxInCells, darkCrack, litCrack, shardShift, shardBright);

    float impDark = 0.0;
    float impLit = 0.0;
    vec2 impRefractSnap = vec2(0.0);
    evalLocalImpact(u._Impact0, p3, seed, 1.0, pxInCells, impDark, impLit, impRefractSnap);
    evalLocalImpact(u._Impact1, p3, seed, 2.0, pxInCells, impDark, impLit, impRefractSnap);
    evalLocalImpact(u._Impact2, p3, seed, 3.0, pxInCells, impDark, impLit, impRefractSnap);

    // ---- 2) 连续顺滑的三维半球斯涅尔折射（透射层） ----
    const float ETA_AIR_ICE = 1.0 / 1.31;
    vec3 I_geom = -V_geom;
    vec3 rFront = refract(I_geom, nIce, ETA_AIR_ICE);
    vec3 dFront3 = rFront - I_geom;
    vec2 dFrontScreen = vec2(dFront3.x, dFront3.y + dFront3.z);
    float lensStrength = 0.24 + 0.44 * pow(graze, 1.35) + (h1 / max(r, 0.5)) * 0.26;
    vec2 snellOff = dFrontScreen * lensStrength;

    vec2 rawInward = (snellOff - shardShift - impRefractSnap) * env;
    float offMag = length(rawInward) + 1e-6;
    vec2 inwardCells = rawInward * (min(offMag, 0.29) / offMag);

    vec2 grabUv = gl_FragCoord.xy / texSize;
    vec2 uvShift = inwardCells * u._DistortScale.xy;
    float mistLift = clamp(u._DomeState.z, 0.0, 1.5);
    vec2 pxStep = 1.15 / texSize;
    float rimSoftMix = clamp(0.36 * mistLift * rimBendWeight, 0.0, 0.40);

    float dispSplit = 0.024 + 0.125 * rimBendWeight;
    float bgR = sampleRimSoftBg(grabUv + uvShift * (1.0 - dispSplit), pxStep, rimSoftMix).r;
    float bgG = sampleRimSoftBg(grabUv + uvShift, pxStep, rimSoftMix).g;
    float bgB = sampleRimSoftBg(grabUv + uvShift * (1.0 + dispSplit), pxStep, rimSoftMix).b;
    vec3 refrBg = vec3(bgR, bgG, bgB);

    // ---- 3) 清透银白带微冷月色的实时天色 ----
    vec3 skyZenith = mix(vec3(0.24, 0.30, 0.39), mix(rawSky, vec3(0.86, 0.92, 0.98), 0.45), skyGlow);
    vec3 skyHorizon = mix(vec3(0.50, 0.58, 0.68), mix(rawSky * 1.08, vec3(0.95, 0.97, 1.00), 0.45), skyGlow);

    float ndotl = dot(nIce, L);
    vec3 R_refl = reflect(-V_refl, nIce);

    // ---- 4) 解析屏幕空间反射（SSR）：保留球壁外侧真实周边树木/地面倒影，平滑融入柔天光，彻底消除“水底视窗”硬环 ----
    vec3 skyRefl = mix(skyHorizon * 0.80, skyZenith * 0.90, smoothstep(-0.18, 0.82, R_refl.z));

    vec3 envRefl = skyRefl;
    if (R_refl.z < 0.18)
    {
        float tHit = clamp(-p3.z / min(R_refl.z, -0.035), 0.0, 8.5);
        vec2 hitGround = vec2(p3.x + R_refl.x * tHit, p3.y + R_refl.y * tHit);
        vec2 reflUv = grabUv + (hitGround - p) * u._DistortScale.xy;
        vec2 edgeD = min(reflUv, vec2(1.0) - reflUv);
        float inScreen = smoothstep(0.0, 0.06, min(edgeD.x, edgeD.y));
        float distFade = 1.0 - smoothstep(4.2, 8.5, tHit);
        float groundMix = smoothstep(0.18, -0.34, R_refl.z) * inScreen * distFade;

        if (groundMix > 0.005)
        {
            vec2 dispRefl = normalize(hitGround - p + vec2(1e-5)) * (0.095 * u._DistortScale.xy);
            vec2 ssrStep = 1.4 / texSize;
            float ssrR = sampleRimSoftBg(reflUv + dispRefl, ssrStep, 0.55).r;
            float ssrG = sampleRimSoftBg(reflUv, ssrStep, 0.55).g;
            float ssrB = sampleRimSoftBg(reflUv - dispRefl, ssrStep, 0.55).b;
            vec3 ssrCol = vec3(ssrR, ssrG, ssrB) * mix(vec3(0.88, 0.93, 0.97), vec3(0.96, 0.98, 1.00), skyGlow);
            envRefl = mix(skyRefl, ssrCol, groundMix * 0.90);
        }
    }

    // ---- 5) 贴合球面弧度的弯曲天光月牙带 + 更鲜明的冰晶棱镜色散 ----
    vec3 V_arc = normalize(mix(V_geom, V_refl, 0.55));
    float arcGraze = 1.0 - clamp(dot(nIce, V_arc), 0.0, 1.0);
    vec3 nProj = nIce - V_arc * dot(nIce, V_arc);
    vec3 lProj = L - V_arc * dot(L, V_arc);
    float nProjLen = length(nProj);
    float lProjLen = length(lProj);
    float azCos = (nProjLen > 1e-4 && lProjLen > 1e-4)
        ? dot(nProj / nProjLen, lProj / lProjLen)
        : 0.0;

    // 顺着半球外肩弧线弯曲收尖的月牙高光带（外侧与内侧析出鲜明棱镜虹边）
    float azMask = smoothstep(0.54, 0.985, azCos);
    float azTap = pow(azMask, 1.30);
    float arcCenter = 0.56 + 0.06 * (1.0 - azMask);
    float radW = mix(0.017, 0.045, azMask);
    float dArc = arcGraze - arcCenter;

    float arcCore   = exp(-pow(dArc / (radW * 0.66), 2.0)) * azTap;
    float arcSoft   = exp(-pow(dArc / (radW * 1.50), 2.0)) * azTap;
    float arcWarm   = exp(-pow((dArc + 0.028) / (radW * 0.72), 2.0)) * azTap;
    float arcGold   = exp(-pow((dArc + 0.016) / (radW * 0.66), 2.0)) * azTap;
    float arcCyan   = exp(-pow((dArc - 0.028) / (radW * 0.72), 2.0)) * azTap;
    float arcViolet = exp(-pow((dArc - 0.050) / (radW * 0.82), 2.0)) * azTap;

    vec3 arcBeam = (celestCol * (arcCore * 0.56 + arcSoft * 0.14)
        + vec3(1.00, 0.36, 0.24) * (arcWarm * 0.34)
        + vec3(1.00, 0.80, 0.34) * (arcGold * 0.20)
        + vec3(0.20, 0.86, 1.00) * (arcCyan * 0.40)
        + vec3(0.64, 0.38, 1.00) * (arcViolet * 0.24)) * sunIntensity * env;

    // 所有反光统一归于球肩弯曲天光月牙带（不再在球心平缓处另起一颗割裂的白点）
    vec3 specBeam = arcBeam;

    // 清透纯净的冰晶光学透射（大幅收敛偏蓝着色，更贴近纯冰/水晶清透感）
    vec3 absorb = 1.0 - exp(-smoothDepth * vec3(0.18, 0.12, 0.07));
    vec3 transmitted = refrBg * (1.0 - 0.30 * env * absorb);
    transmitted = clamp(transmitted * (1.0 + shardBright * env), vec3(0.0), vec3(1.5));

    // 银白清冷冰体与底脚爬霜、内部冰絮（去蓝化，仅留淡淡月光冷调）
    vec3 iceShadow = mix(vec3(0.32, 0.38, 0.46), vec3(0.50, 0.58, 0.68), skyGlow);
    vec3 iceMid = mix(vec3(0.68, 0.76, 0.84), vec3(0.86, 0.91, 0.96), skyGlow);
    vec3 iceFrostWhite = mix(vec3(0.84, 0.89, 0.95), vec3(0.96, 0.98, 1.00), skyGlow);

    vec3 iceBody = mix(iceShadow, iceMid, smoothstep(-0.35, 0.72, ndotl));

    float hFrac = h1 / max(r * k, 1e-4);
    float baseWave = 0.040 * fbm(vec2(p.x * 1.1 - 1.5, a1 * 1.1 + 2.2));
    float baseFrostClimb = 1.0 - smoothstep(0.0, 0.22 + baseWave, hFrac);
    float baseSparkle = smoothstep(0.54, 0.88, vnoise(vec2(p.x * 15.0 + 2.0, (a1 + h1) * 15.0))) * baseFrostClimb;

    float rimFrost = smoothstep(0.42, 0.96, graze);
    float cloudAmt = internalCloud * (0.14 + 0.44 * fresnelGeom + 0.36 * baseFrostClimb);
    float frostMix = clamp(0.05 * mistLift + rimFrost * 0.40 + baseFrostClimb * 0.48 + cloudAmt * 0.46, 0.0, 0.82);
    iceBody = mix(iceBody, iceFrostWhite, frostMix);
    iceBody = clamp(iceBody + shardBright, vec3(0.0), vec3(1.0));

    // 先叠透射与厚冰体，再按平滑曲率菲涅尔把 SSR 周边倒影与天光融到球面上
    float baseOp = 0.032 + 0.022 * mistLift;
    float bodyAlpha = clamp(
        baseOp + 0.38 * pow(graze, 1.75) + 0.18 * baseFrostClimb + 0.15 * cloudAmt,
        0.0, 0.66) * env;
    vec3 col = mix(transmitted, iceBody, bodyAlpha);

    float reflFresnel = clamp(fresnelGeom * (0.72 + 0.28 * fresnelCam), 0.0, 1.0);
    float reflWeight = clamp((0.04 + 0.56 * reflFresnel) * (1.0 - 0.38 * baseFrostClimb), 0.0, 0.62) * env;
    col = mix(col, envRefl, reflWeight);

    // 厚实冰壁内缘的深邃折射暗带（厚冰/水晶球壳的体积感锚点）
    float innerDark = exp(-pow((graze - 0.78) / 0.14, 2.0)) * (0.22 + 0.16 * clamp(-ndotl, 0.0, 1.0)) * env;
    col *= (1.0 - innerDark);

    // 背光侧内部聚焦焦散月牙（增强三通道棱镜色散，析出清晰红金/青/紫弧边）
    float opp = clamp(-(nIce.x * L.x + nIce.y * L.y), 0.0, 1.0);
    float oppPow = pow(opp, 1.8);
    float caustR = smoothstep(0.46, 0.90, graze - 0.044) * (1.0 - smoothstep(0.90, 0.99, graze - 0.044));
    float caustG = smoothstep(0.46, 0.90, graze) * (1.0 - smoothstep(0.90, 0.99, graze));
    float caustB = smoothstep(0.46, 0.90, graze + 0.044) * (1.0 - smoothstep(0.90, 0.99, graze + 0.044));
    vec3 causticCol = (vec3(caustR, caustG, caustB) * vec3(0.84, 0.94, 1.00)
        + vec3(1.00, 0.42, 0.26) * max(caustR - caustG, 0.0) * 0.85
        + vec3(0.32, 0.62, 1.00) * max(caustB - caustG, 0.0) * 0.92
        + vec3(0.68, 0.38, 1.00) * max(caustB - caustR, 0.0) * 0.38)
        * oppPow * (0.56 * sunIntensity * env);

    // 区分“凌空穹顶边”与“贴地底脚线”：只作用于最贴地的极窄一截，保持固态冰壳利落清晰、绝不糊成雾边
    float groundContact = 1.0 - smoothstep(0.0, 0.085, hFrac);
    float baseEdgeNoise = vnoise(vec2(p.x * 9.5 + seed * 5.0, a1 * 9.5 - seed * 3.0)) * 0.5 + 0.5;

    // 紧贴外轮廓的一线晶亮厚冰外缘（凌空上半弧保持晶亮，贴地底脚收敛高光让接触暗线立得住）
    float rimEdge = smoothstep(0.82, 0.985, graze) * (0.34 + 0.66 * smoothstep(-0.20, 0.75, ndotl)) * env;
    rimEdge *= (1.0 - 0.62 * groundContact);

    col += specBeam;
    col += celestCol * (rimEdge * 0.46);
    col += vec3(0.97, 0.99, 1.00) * ((baseSparkle * 0.18 + microSpeck * 0.15) * env);
    col += causticCol;

    // 贴地最底沿 2~4 像素的柔和接触暗折边（折中压暗，自然坐实进地霜阴影）
    float baseGroundDark = groundContact * (0.14 + 0.05 * baseEdgeNoise) * env;
    col = mix(col, refrBg * vec3(0.76, 0.84, 0.90), groundContact * 0.18 * env);
    col *= (1.0 - baseGroundDark);

    // 刀口级锐利冰裂与碎镜前闪白
    col *= (1.0 - darkCrack * (1.0 - windup * 0.85));
    col += mix(vec3(0.94, 0.98, 1.00) * 0.78, vec3(1.0) * 1.25, windup) * litCrack;
    col += vec3(0.94, 0.98, 1.00) * (windup * 0.22);

    col *= (1.0 - impDark);
    col += vec3(0.96, 0.99, 1.00) * impLit;

    // 全程保持清晰利落的固态冰壳抗锯齿边界（撤掉导致下沿发雾的大羽化值）
    float domeAlpha = clamp(smoothstep(0.0, 0.085, nearThick) * env, 0.0, 1.0);
    outColor = vec4(max(col, vec3(0.0)) * domeAlpha + lensFlare, domeAlpha);
}
