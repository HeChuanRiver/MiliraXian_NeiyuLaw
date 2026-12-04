// 霜月镜冰面二次反射虹彩溢光模块（依赖 MX_Noise.glsl）：
// 与球肩弯曲天光月牙共享同一个物理反光脊，强度受冰面菲涅尔反射率约束，
// 并按真实相机水平偏移与高度差柔顺收放，只保留轻纱般的色散柔晕。

vec3 prismSpectrum(float t)
{
    vec3 c = 0.5 + 0.5 * cos(MX_TAU * (clamp(t, 0.0, 1.0) * 0.80 + vec3(0.00, 0.33, 0.67)));
    return pow(clamp(c, vec3(0.0), vec3(1.0)), vec3(1.15));
}

vec3 evalReflectionVeil(
    vec2 p, float r, float k, vec3 L, vec3 eyePos, vec2 camOffsetXY, float camOrtho,
    vec3 celestCol, float sunIntensity, float env, float quadFade)
{
    const float invS2 = 0.70710678;
    vec3 V_eyeDir = normalize(eyePos);
    vec3 V_arcCenter = normalize(mix(vec3(0.0, -invS2, invS2), V_eyeDir, 0.55));

    vec3 lPerp = L - V_arcCenter * dot(L, V_arcCenter);
    vec3 lDir = length(lPerp) > 1e-4 ? normalize(lPerp) : vec3(0.0, invS2, invS2);
    vec3 N_peak = normalize(V_arcCenter * 0.44 + lDir * 0.89799777);
    N_peak = normalize(vec3(N_peak.x, N_peak.y, max(N_peak.z, 0.08)));

    float denom = sqrt(max(N_peak.x * N_peak.x + N_peak.y * N_peak.y + k * k * N_peak.z * N_peak.z, 1e-4));
    vec3 g3 = vec3(N_peak.x, N_peak.y, k * k * N_peak.z) * (r / denom);
    vec2 pPeak = vec2(g3.x, g3.y + g3.z);

    vec3 V_peak = normalize(eyePos - g3 * 0.25);
    float ndotvPeak = clamp(dot(N_peak, V_peak), 0.0, 1.0);
    float iceFresnel = 0.018 + 0.982 * pow(1.0 - ndotvPeak, 3.8);
    float reflEnergy = clamp(iceFresnel * 2.2, 0.14, 0.72);

    vec2 dHoriz = camOffsetXY - pPeak;
    float hDist = length(dHoriz);
    float camHeight = max(camOrtho * 1.45, 7.5);
    float dZ = max(camHeight - g3.z, 2.2);
    float tiltSin = hDist / sqrt(hDist * hDist + dZ * dZ);
    float obliqueMask = smoothstep(0.08, 0.42, tiltSin);
    float span = r * 1.05 * smoothstep(0.05, 0.72, tiltSin);

    vec2 flareDir = hDist > 1e-3 ? (dHoriz / hDist) : vec2(0.0, 1.0);
    vec2 flarePerp = vec2(-flareDir.y, flareDir.x);

    vec2 dP = p - pPeak;
    float distG = length(dP);
    float along = dot(dP, flareDir);
    float across = dot(dP, flarePerp);

    float peakBloom = exp(-pow(distG / (r * 0.11), 2.0)) * 0.16
                    + exp(-pow(distG / (r * 0.28), 2.0)) * 0.055;
    vec3 veil = celestCol * peakBloom;

    float hazeT = clamp((distG - r * 0.10) / (r * 0.24), 0.0, 1.0);
    float hazeEnv = exp(-pow((distG - r * 0.21) / (r * 0.095), 2.0));
    float hazeBias = mix(1.0, 0.55 + 0.45 * smoothstep(-0.20, 0.85, along / max(distG, 1e-4)), obliqueMask);
    veil += mix(celestCol, prismSpectrum(1.0 - hazeT), 0.58) * (hazeEnv * hazeBias * 0.055);

    if (span > 0.05 && obliqueMask > 0.005)
    {
        float beamLen = max(span * 1.12, 0.16);
        float beamT = clamp(along / beamLen, 0.0, 1.0);
        float beamForward = smoothstep(-0.08 * r, 0.18 * beamLen, along)
                          * (1.0 - smoothstep(0.42 * beamLen, 1.12 * beamLen, along));
        float beamSpread = r * (0.068 + 0.23 * beamT);
        float beamProf = exp(-pow(across / beamSpread, 2.0));
        float specU = clamp(0.5 + across / (beamSpread * 1.65), 0.0, 1.0);
        veil += mix(celestCol, prismSpectrum(specU), 0.66) * (beamForward * beamProf * 0.12 * obliqueMask);

        vec2 qSoft = p - (pPeak + flareDir * (span * 0.78));
        float dSoft = length(qSoft);
        float softT = clamp(0.5 + dot(qSoft, flarePerp) / (r * 0.36), 0.0, 1.0);
        float softMist = exp(-pow(dSoft / (r * 0.19), 2.0));
        veil += mix(celestCol, prismSpectrum(softT), 0.72) * (softMist * 0.045 * obliqueMask);
    }

    return veil * (reflEnergy * sunIntensity * env * quadFade);
}
