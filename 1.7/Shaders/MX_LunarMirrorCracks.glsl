// 霜月镜 3D 球面硬折冰面裂纹模块（依赖 MX_Noise.glsl）：
//   - evalLocalImpact：单个 3D 受击点的放射状硬折蛛网与多边形横桥裂纹
//   - evalDamageCracks：随耐久降低从底脚向上蔓延并斜向分叉的 12 道硬折主裂纹

// 1D 分段直线折线（段内笔直、节点处拐角尖锐）
float jaggedLine(float x, int seedA, int seedB)
{
    float fi = floor(x);
    float t = x - fi;
    int i = int(fi);
    float v0 = hashInt(ivec2(i + seedA, seedB)) * 2.0 - 1.0;
    float v1 = hashInt(ivec2(i + 1 + seedA, seedB)) * 2.0 - 1.0;
    return mix(v0, v1, t);
}

void evalLocalImpact(vec4 imp, vec3 p3, float seed, float slotIdx, float pxInCells, inout float darkSum, inout float litSum, inout vec2 refractSnap)
{
    float age = imp.w;
    if (age < 0.0 || age > 0.46)
    {
        return;
    }
    float fEnv = pow(1.0 - age / 0.46, 1.4);
    vec3 d3 = p3 - imp.xyz;
    float r3 = length(d3) + 1e-5;
    if (r3 > 1.0)
    {
        return;
    }

    vec2 lp = vec2(d3.x, d3.y * 0.88 + d3.z * 0.92);
    float rLoc = length(lp) + 1e-5;
    vec2 L2 = normalize(vec2(-0.62, 0.78));
    int sBase = int(seed * 53.0 + slotIdx * 29.0);

    float minD = 1e6;
    vec2 bestN = vec2(0.0, 1.0);
    float bestReach = 0.75;
    for (int k = 0; k < 6; k++)
    {
        float hA = hashInt(ivec2(sBase + k * 17, 11));
        float hL = hashInt(ivec2(sBase + k * 23, 37));
        float ang = (float(k) + 0.18 + 0.64 * hA) * (MX_TAU / 6.0);
        float maxL = 0.46 + 0.46 * hL;
        vec2 dir = vec2(cos(ang), sin(ang));
        vec2 perp = vec2(-dir.y, dir.x);
        float along = dot(lp, dir);
        if (along > -0.01 && along < maxL)
        {
            float kink = jaggedLine(along * 4.5, sBase + k * 31, 71) * 0.055 * clamp(along / 0.18, 0.0, 1.0);
            float across = dot(lp, perp) - kink;
            float d = abs(across);
            if (d < minD)
            {
                minD = d;
                bestN = across >= 0.0 ? perp : -perp;
                bestReach = maxL;
            }
        }
    }

    float angLoc = atan(lp.y, lp.x);
    float polySec = floor((angLoc + MX_PI) / (MX_TAU / 6.0));
    float secF = fract((angLoc + MX_PI) / (MX_TAU / 6.0)) - 0.5;
    float chordCos = cos(secF * (MX_TAU / 6.0));
    float ringR1 = (0.19 + 0.07 * hashInt(ivec2(int(polySec) + sBase, 91))) / max(chordCos, 0.5);
    float ringR2 = (0.37 + 0.09 * hashInt(ivec2(int(polySec) + sBase, 127))) / max(chordCos, 0.5);
    float dRing1 = abs(rLoc - ringR1);
    float dRing2 = abs(rLoc - ringR2);
    float hasRing2 = step(0.45, hashInt(ivec2(int(polySec) + sBase, 151)));
    float dRing = min(dRing1, hasRing2 > 0.5 ? dRing2 : 1e6);

    float taper = 1.0 - 0.72 * clamp(rLoc / max(bestReach, 0.2), 0.0, 1.0);
    float wRay = max(0.004, 0.013 * taper);
    float rayCut = 1.0 - smoothstep(wRay * 0.20, wRay + pxInCells * 1.25, minD);
    float ringCut = (1.0 - smoothstep(0.002, 0.008 + pxInCells * 1.25, dRing)) * step(0.08, rLoc) * step(rLoc, 0.52);
    float chipCore = (1.0 - smoothstep(0.03, 0.065 + pxInCells, rLoc)) * 0.70;

    float cutAll = max(rayCut, ringCut * 0.85);
    float litSide = clamp(dot(bestN, L2), -1.0, 1.0);
    darkSum = max(darkSum, cutAll * (0.42 + 0.22 * max(-litSide, 0.0)) * fEnv);
    litSum += (cutAll * (0.62 + 0.48 * max(litSide, 0.0)) + chipCore) * fEnv;
    refractSnap += bestN * (0.016 * cutAll * fEnv);
}

void evalDamageCracks(
    vec3 p3, float r, float k, float dmg, float seed, float pxInCells,
    out float darkCrack, out float litCrack, out vec2 shardShift, out float shardBright)
{
    darkCrack = 0.0;
    litCrack = 0.0;
    shardShift = vec2(0.0);
    shardBright = 0.0;
    if (dmg <= 0.08)
    {
        return;
    }

    float az = atan(p3.y, p3.x);
    float hNorm = clamp(p3.z / max(r * k, 1e-4), 0.0, 1.0);
    float horizR = max(length(p3.xy), 0.5);
    int seedI = int(seed * 37.0);

    float sectorF = (az + MX_PI) / MX_TAU * 12.0;
    int baseIdx = int(floor(sectorF));
    float sectorArc = (MX_TAU / 12.0) * horizR;

    float bestCut = 0.0;
    float bestDark = 0.0;
    float bestLitSide = 0.0;
    vec2 bestDir = vec2(0.0);

    for (int off = -1; off <= 1; off++)
    {
        int idx = (baseIdx + off + 12) % 12;
        float hRand = hashInt(ivec2(idx + seedI, 17));
        float thresh = 0.08 + hRand * 0.70;
        if (dmg < thresh)
        {
            continue;
        }
        float rev = clamp((dmg - thresh) / 0.20, 0.0, 1.0);
        float reachH = 0.34 + 0.60 * rev;
        if (hNorm > reachH)
        {
            continue;
        }

        float startJitter = (hashInt(ivec2(idx + seedI, 43)) - 0.5) * 0.42;
        float relSec = sectorF - (floor(sectorF) + float(off)) - 0.5 - startJitter;

        float kink = jaggedLine(hNorm * 7.0, idx * 29 + seedI, 61) * 0.22;
        float signedMain = (relSec - kink) * sectorArc;
        float dMain = abs(signedMain);

        float tipFade = 1.0 - smoothstep(reachH - 0.05, reachH, hNorm);
        float taper = 1.0 - 0.70 * (hNorm / max(reachH, 0.1));
        float wMain = max(0.004, 0.015 * taper);

        float cutMain = (1.0 - smoothstep(wMain * 0.20, wMain + pxInCells * 1.25, dMain)) * tipFade;
        float dDark = abs(signedMain - (wMain + pxInCells * 0.9));
        float dkMain = (1.0 - smoothstep(0.0, wMain * 0.9 + pxInCells * 1.2, dDark)) * tipFade;

        float bStart1 = 0.18 + 0.18 * hRand;
        float bSgn1 = mod(float(idx), 2.0) < 0.5 ? 1.0 : -1.0;
        float bLen1 = 0.26 + 0.24 * hashInt(ivec2(idx + seedI, 83));
        float bProg1 = (hNorm - bStart1) / max(bLen1, 0.05);
        float cutBranch1 = 0.0;
        float dkBranch1 = 0.0;
        if (bProg1 > 0.0 && bProg1 < 1.0 && hNorm < reachH)
        {
            float baseKink1 = jaggedLine(bStart1 * 7.0, idx * 29 + seedI, 61) * 0.22;
            float bKink1 = jaggedLine(bProg1 * 3.0, idx * 41 + seedI, 107) * 0.05;
            float bOff1 = baseKink1 + bSgn1 * (hNorm - bStart1) * 0.85 + bKink1;
            float sB1 = (relSec - bOff1) * sectorArc;
            float wB1 = max(0.003, wMain * 0.72 * (1.0 - 0.65 * bProg1));
            float bTip1 = 1.0 - smoothstep(0.88, 1.0, bProg1);
            cutBranch1 = (1.0 - smoothstep(wB1 * 0.20, wB1 + pxInCells * 1.2, abs(sB1))) * bTip1;
            dkBranch1 = (1.0 - smoothstep(0.0, wB1 * 0.85 + pxInCells * 1.1, abs(sB1 - (wB1 + pxInCells * 0.7)))) * bTip1;
        }

        float bStart2 = 0.42 + 0.18 * hashInt(ivec2(idx + seedI, 131));
        float bSgn2 = -bSgn1;
        float bLen2 = 0.20 + 0.20 * hashInt(ivec2(idx + seedI, 163));
        float bProg2 = (hNorm - bStart2) / max(bLen2, 0.05);
        float cutBranch2 = 0.0;
        float dkBranch2 = 0.0;
        if (bProg2 > 0.0 && bProg2 < 1.0 && hNorm < reachH)
        {
            float baseKink2 = jaggedLine(bStart2 * 7.0, idx * 29 + seedI, 61) * 0.22;
            float bOff2 = baseKink2 + bSgn2 * (hNorm - bStart2) * 0.95;
            float sB2 = (relSec - bOff2) * sectorArc;
            float wB2 = max(0.003, wMain * 0.62 * (1.0 - 0.70 * bProg2));
            float bTip2 = 1.0 - smoothstep(0.88, 1.0, bProg2);
            cutBranch2 = (1.0 - smoothstep(wB2 * 0.20, wB2 + pxInCells * 1.2, abs(sB2))) * bTip2;
            dkBranch2 = (1.0 - smoothstep(0.0, wB2 * 0.85 + pxInCells * 1.1, abs(sB2 - (wB2 + pxInCells * 0.7)))) * bTip2;
        }

        float cAll = max(cutMain, max(cutBranch1 * 0.92, cutBranch2 * 0.85)) * rev;
        float dkAll = max(dkMain, max(dkBranch1 * 0.88, dkBranch2 * 0.80)) * rev;
        if (cAll > bestCut)
        {
            bestCut = cAll;
            bestLitSide = signedMain >= 0.0 ? 1.0 : -1.0;
            bestDir = normalize(vec2(-p3.y, p3.x));
        }
        bestDark = max(bestDark, dkAll);
    }

    darkCrack = bestDark * 0.56;
    litCrack = bestCut * (0.78 + 0.22 * bestLitSide);
    shardShift = bestDir * (0.018 * bestCut * bestLitSide);
}
