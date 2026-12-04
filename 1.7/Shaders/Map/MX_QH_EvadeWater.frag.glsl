#version 450

// Flower Bell ranged evade: SpringFlow-grade flowing crystal shallow-water silhouette.
// Uses exact 32-bit integer hash + C2 quintic value noise (zero Slang sin-hash artifacts),
// 3-layer domain-warped flowing water waves, concentric propagating impact crests/troughs,
// pure scene-grab refraction with subtle RGB chromatic dispersion, and sunlit pastel surface
// shimmer — zero opaque blue paint.
layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;         // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _MainTex_ST;    // @default = vec4(0.0, 0.0, 1.0, 1.0)
    // xy: normalized projectile travel direction on the map plane (world X/Z = UV X/Y).
    vec4 _ImpactDir;     // @default = vec4(1.0, 0.0, 0.0, 0.0)
    // x: disperse amount (0 = solid, ~1 = peak water), y: smooth flow time, z: seed, w: reform sheen
    vec4 _WaterParams;   // @default = vec4(0.0, 0.0, 0.0, 0.0)
    // xy: screen UV per cell (y signed for the grab image's orientation)
    vec4 _DistortScale;  // @default = vec4(0.0, 0.0, 0.25, 0.05)
    vec4 _BloomTint;     // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    float _BloomIntensity; // @default = 1.0
    // 1 for the bloom-only pass: emits only crisp sunlit wave sparkles and water meniscus (alpha = 0).
    float _GlowOnly;     // @default = 0.0
} u;

layout(set = 2, binding = 1) uniform sampler2D _MainTex;
layout(set = 2, binding = 2) uniform sampler2D _GrabDistortionBackground;

const float PI = 3.14159265;
const vec3 CREAM = vec3(1.00, 0.96, 0.98);
const vec3 AQUA = vec3(0.66, 0.94, 0.90);
const vec3 PALE_PINK = vec3(1.00, 0.80, 0.90);

#include "MX_Noise.glsl"

// 3-layer domain-warped flowing shallow-water heightfield in world cells.
vec3 springWaterSample(vec2 p, vec2 dir, float t, float seed)
{
    vec2 flow = p - dir * (t * 0.95);
    float wx = vnoise(flow * 2.8 + vec2(t * 0.85 + 3.1 + seed, -t * 0.65 + 7.4));
    float wy = vnoise(flow * 2.8 + vec2(-t * 0.70 + 11.7, t * 0.90 + 1.9 + seed));

    vec2 p1 = rot2(flow + vec2(wx, wy) * 0.16, 0.48);
    vec2 p2 = rot2(p + vec2(wx, wy) * 0.12, -1.08);

    float nMed = vnoise(p1 * 4.4 + vec2(t * 1.45, -t * 1.15));
    float nFine = vnoise(p2 * 7.8 + vec2(-t * 2.05, t * 1.75));
    float nMicro = vnoise(p1 * 12.0 + vec2(nFine * 0.30 + t * 2.6, -nMed * 0.30 - t * 2.2));

    float h = 0.020 * nMed + 0.0105 * nFine + 0.0042 * nMicro;
    return vec3(h, nMed, nFine);
}

vec4 sampleShot(vec2 uv)
{
    if (uv.x < 0.0 || uv.x > 1.0 || uv.y < 0.0 || uv.y > 1.0)
    {
        return vec4(0.0);
    }
    return texture(_MainTex, uv * u._MainTex_ST.zw + u._MainTex_ST.xy);
}

void main()
{
    float kGlobal = max(0.0, u._WaterParams.x);
    float k01 = min(1.0, kGlobal);
    float t = u._WaterParams.y;
    float seed = u._WaterParams.z;
    float reformSheen = u._WaterParams.w;

    vec2 dir = u._ImpactDir.xy;
    float dirLen = length(dir);
    dir = dirLen > 1e-4 ? dir / dirLen : vec2(1.0, 0.0);
    vec2 perp = vec2(-dir.y, dir.x);

    // Quad spans 4x4 world cells centered on the pawn.
    vec2 pCell = (vUv - vec2(0.5)) * 4.0;
    float rCell = length(pCell) + 1e-4;
    float along = dot(pCell, dir);
    float across = dot(pCell, perp);

    // Progressive directional liquefaction wave sweeping across Qinghe's body (~[-0.65, +0.65] cells).
    float sweepU = clamp((along + 0.65) / 1.30, 0.0, 1.0);
    float localK = clamp(kGlobal * 1.28 - (1.0 - sweepU) * 0.28 * (1.0 - k01 * 0.40), 0.0, 1.05);
    float lk01 = clamp(localK, 0.0, 1.0);

    // Fast path when fully solid (frame 0 & final landing frames): exact 1:1 snapshot match, zero pop.
    if (lk01 <= 0.002 && reformSheen <= 0.002)
    {
        vec4 solid = sampleShot(vUv);
        float sa = clamp(solid.a * vColor.a * u._Color.a, 0.0, 1.0);
        if (sa < 0.002 || u._GlowOnly > 0.5)
        {
            discard;
        }
        vec3 sc = solid.rgb * u._Color.rgb * vColor.rgb * u._BloomTint.rgb * u._BloomIntensity;
        outColor = vec4(sc * sa, sa);
        return;
    }

    // 1) Central-difference slope normal of the 3-layer flowing shallow-water field.
    vec3 w0 = springWaterSample(pCell, dir, t, seed);
    float nMed = w0.y;
    float nFine = w0.z;
    const float eps = 0.025;
    float hx = (springWaterSample(pCell + vec2(eps, 0.0), dir, t, seed).x
        - springWaterSample(pCell - vec2(eps, 0.0), dir, t, seed).x) / (2.0 * eps);
    float hy = (springWaterSample(pCell + vec2(0.0, eps), dir, t, seed).x
        - springWaterSample(pCell - vec2(0.0, eps), dir, t, seed).x) / (2.0 * eps);
    vec2 baseN = vec2(-hx, -hy);

    // 2) Propagating impact wave rings & bullet-wake ripples across the liquid silhouette.
    float rWarped = rCell + 0.07 * nMed + 0.03 * nFine;
    vec2 radDir = pCell / rCell;
    vec2 waveN = vec2(0.0);
    float waveCrestMask = 0.0;
    for (int k = 0; k < 3; k++)
    {
        float age = t - float(k) * 0.14;
        if (age < 0.0)
        {
            continue;
        }
        float uu = fract(age / 0.56);
        float ringR = 0.06 + uu * 0.95;
        float fade = smoothstep(0.0, 0.08, uu) * pow(max(1.0 - uu, 0.0), 0.90) * lk01;
        float wc = 0.075 + 0.035 * uu;
        float crest = exp(-sq((rWarped - ringR) / wc)) * fade * 0.52;
        float trough = exp(-sq((rWarped - (ringR - 0.09)) / (wc * 1.15))) * fade * (-0.24);
        waveN += radDir * (crest + trough);
        waveCrestMask += clamp(crest / 0.42, 0.0, 1.0);
    }

    float wakeEnv = exp(-sq(across) / 0.14);
    float wakePhase = along * 11.5 - t * 18.0;
    waveN += dir * (sin(wakePhase) * wakeEnv * lk01 * 0.13);
    waveN += perp * ((across / (abs(across) + 0.12)) * cos(wakePhase) * wakeEnv * lk01 * 0.35);

    vec2 nTot = (baseN * 0.95 + waveN * 0.85) * lk01;
    float slopeTot = length(nTot);

    // 3) Silhouette sampling displaced gently by the live water wave normal (no ugly rubber smear).
    vec2 partSide = perp * (across / (abs(across) + 0.14)) * 0.085 * exp(-abs(across) * 2.4);
    vec2 shiftCell = (dir * (0.045 * wakeEnv) + partSide + nTot * 0.14) * lk01;

    vec4 tex = sampleShot(vUv - shiftCell * 0.25);
    vec4 echo = sampleShot(vUv - (shiftCell + dir * 0.055) * 0.25);
    float aSil = max(tex.a, echo.a * 0.38 * lk01);
    if (aSil < 0.002)
    {
        discard;
    }

    // Gentle organic parting along the bullet line at peak dispersion.
    float bulletPart = wakeEnv * smoothstep(0.45, 0.95, lk01) * (0.35 + 0.65 * smoothstep(-0.20, 0.50, nMed));
    float waterMask = clamp(aSil * (1.0 - bulletPart * 0.42), 0.0, 1.0);
    float a = clamp(waterMask * vColor.a * u._Color.a, 0.0, 1.0);
    if (a < 0.002)
    {
        discard;
    }

    float edgeRim = (1.0 - abs(clamp(aSil, 0.0, 1.0) * 2.0 - 1.0)) * smoothstep(0.06, 0.40, lk01);
    float frontier = sin(lk01 * PI);

    // 4) Sunlit SpringFlow surface specular, wave ribbons & meniscus rim.
    vec2 SUN2D = normalize(vec2(-0.58, 0.81));
    float towardSun = dot(nTot, SUN2D);
    vec3 n3 = normalize(vec3(-nTot.x, 0.30, -nTot.y));
    vec3 L3 = normalize(vec3(-0.42, 0.62, 0.66));
    vec3 H3 = normalize(L3 + vec3(0.0, 1.0, 0.0));
    float ndh3 = clamp(dot(n3, H3), 0.0, 1.0);

    float shimmer = smoothstep(0.91, 0.975, ndh3) * smoothstep(0.04, 0.18, slopeTot);
    float sparkle = smoothstep(0.968, 0.995, ndh3) * smoothstep(0.07, 0.22, slopeTot);
    float waveRibbon = smoothstep(0.05, 0.38, towardSun) * (0.35 + 0.65 * clamp(waveCrestMask, 0.0, 1.0));

    vec3 pastelAqua = CREAM * 0.52 + AQUA * 0.35 + PALE_PINK * 0.13;
    vec3 pastelPink = CREAM * 0.58 + PALE_PINK * 0.42;

    vec3 surfaceSpec = pastelAqua * (shimmer * 0.34 + edgeRim * 0.52)
        + pastelPink * (waveRibbon * 0.32 + frontier * (0.20 + 0.25 * shimmer) + reformSheen * 0.24)
        + CREAM * (sparkle * 0.62 + edgeRim * smoothstep(0.0, 0.40, towardSun) * 0.32);

    if (u._GlowOnly > 0.5)
    {
        // Bloom-only pass: emits only sparkling wave crests & meniscus without touching scene grab.
        vec3 glow = surfaceSpec * 0.58 * u._BloomTint.rgb * u._BloomIntensity;
        outColor = vec4(glow * a, 0.0);
        return;
    }

    // 5) Pure SpringFlow crystal-clear scene refraction + subtle RGB dispersion (zero painted blue mud).
    vec2 dispCells = clamp(-nTot * 0.28, vec2(-0.14), vec2(0.14));
    vec2 grabUv = gl_FragCoord.xy / vec2(textureSize(_GrabDistortionBackground, 0));
    vec2 uvOffset = dispCells * u._DistortScale.xy;
    vec3 refrG = texture(_GrabDistortionBackground, grabUv + uvOffset).rgb;
    vec3 refrR = texture(_GrabDistortionBackground, grabUv + uvOffset * 1.32).rgb;
    vec3 refrB = texture(_GrabDistortionBackground, grabUv + uvOffset * 0.68).rgb;
    vec3 refr = vec3(refrR.r, refrG.g, refrB.b);

    vec3 shallowAbsorb = mix(vec3(1.0), vec3(0.93, 1.01, 1.03), lk01 * 0.50);
    vec3 waterCol = refr * shallowAbsorb;
    float troughShade = clamp(-towardSun, 0.0, 0.85) * 0.10 * lk01;
    waterCol *= (1.0 - troughShade);
    waterCol += max(refr - refrG, vec3(0.0)) * (0.65 * smoothstep(0.06, 0.26, slopeTot));
    waterCol += surfaceSpec;

    vec3 solidRgb = tex.a > 0.05 ? tex.rgb : echo.rgb;
    float liquidMix = lk01 * 0.88;
    vec3 col = mix(solidRgb, waterCol * 0.92 + solidRgb * 0.08, liquidMix);
    col += surfaceSpec * (frontier * 0.45);
    col *= u._Color.rgb * vColor.rgb * u._BloomTint.rgb * u._BloomIntensity;

    outColor = vec4(max(col, vec3(0.0)) * a, a);
}
