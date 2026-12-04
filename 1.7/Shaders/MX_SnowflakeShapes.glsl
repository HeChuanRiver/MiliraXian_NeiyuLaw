// 三种清晰可辨的 60 度真实镂空雪花造型（依赖 MX_Noise.glsl 提供的 MX_PI）：
//   0 = 经典松枝羽状雪花（三层 60 度侧枝）
//   1 = 内凹六瓣菱星雪花（尖棱镂空菱瓣 + 中央叶脉）
//   2 = 菱尖十二芒冰棘雪花（长主枝菱形晶芽 + 宽羽叉 + 30 度间棱短晶刺）
// 返回值：x = 薄晶面遮罩，y = 细亮晶骨遮罩。

vec2 evalSnowflake(vec2 p, vec2 center, float radius, float rot, int style)
{
    vec2 d = p - center;
    if (dot(d, d) > radius * radius * 1.12)
    {
        return vec2(0.0);
    }
    float c = cos(rot);
    float s = sin(rot);
    vec2 lp = vec2(d.x * c + d.y * s, -d.x * s + d.y * c) / max(radius, 1e-4);
    float r = length(lp);
    float a = atan(lp.y, lp.x);
    float sec = abs(mod(a + MX_PI / 6.0, MX_PI / 3.0) - MX_PI / 6.0);
    float uu = r * cos(sec);
    float vv = r * sin(sec);
    float hexD = r * cos(MX_PI / 6.0 - sec) / 0.8660254;
    float aa = 0.042;

    if (style == 0)
    {
        float corePlate = 1.0 - smoothstep(0.24 - aa, 0.24 + aa, hexD);
        float coreRim = exp(-pow((hexD - 0.23) / 0.030, 2.0));
        float armW = 0.046 * (1.0 - 0.45 * clamp(uu, 0.0, 1.0)) + 0.028 * exp(-pow((uu - 0.88) / 0.10, 2.0));
        float armFill = (1.0 - smoothstep(armW - aa, armW + aa, vv)) * (1.0 - smoothstep(0.95 - aa, 1.0 + aa, uu));
        float armRib = exp(-pow(vv / 0.022, 2.0)) * (1.0 - smoothstep(0.94, 1.0, uu));

        float bPlate = 0.0;
        float bSpine = 0.0;
        for (int i = 0; i < 3; i++)
        {
            float u0 = i == 0 ? 0.30 : (i == 1 ? 0.56 : 0.78);
            float blen = i == 0 ? 0.52 : (i == 1 ? 0.36 : 0.19);
            float bw = i == 0 ? 0.040 : (i == 1 ? 0.034 : 0.026);
            float du = uu - u0;
            float alongB = du * 0.5 + vv * 0.8660254;
            float perpB = abs(-du * 0.8660254 + vv * 0.5);
            float wb = bw * (1.0 - 0.45 * clamp(alongB / blen, 0.0, 1.0));
            float inLen = smoothstep(-0.02, 0.04, alongB) * (1.0 - smoothstep(blen - aa, blen + aa, alongB));
            bPlate = max(bPlate, (1.0 - smoothstep(wb - aa, wb + aa, perpB)) * inLen);
            bSpine = max(bSpine, exp(-pow(perpB / 0.020, 2.0)) * inLen);
        }
        float plate = max(max(corePlate * 0.58, armFill * 0.70), bPlate * 0.66);
        float spine = max(max(coreRim * 0.82, armRib * 0.86), bSpine * 0.74);
        return vec2(plate, spine);
    }
    else if (style == 1)
    {
        float petalT = uu < 0.54
            ? clamp((uu - 0.14) / 0.40, 0.0, 1.0)
            : clamp((0.98 - uu) / 0.44, 0.0, 1.0);
        float petalW = 0.205 * pow(petalT, 0.85);
        float inPetal = (1.0 - smoothstep(petalW - aa, petalW + aa, vv)) * step(0.14, uu) * step(uu, 0.99);
        float innerCut = (1.0 - smoothstep(petalW * 0.48 - aa, petalW * 0.48 + aa, vv))
                       * smoothstep(0.32, 0.42, uu) * (1.0 - smoothstep(0.68, 0.78, uu));
        float petalEdge = exp(-pow((vv - petalW) / 0.032, 2.0)) * step(0.18, uu) * step(uu, 0.98);
        float midRib = exp(-pow(vv / 0.022, 2.0)) * (1.0 - smoothstep(0.92, 0.99, uu));
        float coreStar = 1.0 - smoothstep(0.20 - aa, 0.20 + aa, r * (0.78 + 0.32 * sin(sec * 3.0)));

        float plate = max(coreStar * 0.62, inPetal * (0.68 - 0.44 * innerCut));
        float spine = max(max(petalEdge * 0.86, midRib * 0.88), coreStar * 0.50);
        return vec2(plate, spine);
    }
    else
    {
        float innerRing = exp(-pow((hexD - 0.22) / 0.028, 2.0));
        float budT = uu < 0.82
            ? clamp((uu - 0.66) / 0.16, 0.0, 1.0)
            : clamp((0.99 - uu) / 0.17, 0.0, 1.0);
        float armW = max(0.034 * (1.0 - 0.35 * clamp(uu, 0.0, 1.0)), 0.125 * budT);
        float rayFill = (1.0 - smoothstep(armW - aa, armW + aa, vv)) * (1.0 - smoothstep(0.96 - aa, 1.0 + aa, uu));
        float rayRib = exp(-pow(vv / 0.020, 2.0)) * (1.0 - smoothstep(0.94, 1.0, uu));
        float budEdge = exp(-pow((vv - 0.125 * budT) / 0.026, 2.0)) * step(0.67, uu) * step(uu, 0.98);

        float du = uu - 0.42;
        float alongB = du * 0.5 + vv * 0.8660254;
        float perpB = abs(-du * 0.8660254 + vv * 0.5);
        float wb = 0.036 * (1.0 - 0.50 * clamp(alongB / 0.44, 0.0, 1.0));
        float inLen = smoothstep(-0.02, 0.03, alongB) * (1.0 - smoothstep(0.44 - aa, 0.44 + aa, alongB));
        float bPlate = (1.0 - smoothstep(wb - aa, wb + aa, perpB)) * inLen;
        float bSpine = exp(-pow(perpB / 0.018, 2.0)) * inLen;

        float midSec = abs(sec - MX_PI / 6.0);
        float subU = r * cos(midSec);
        float subV = r * sin(midSec);
        float subW = 0.036 * (1.0 - clamp((subU - 0.22) / 0.34, 0.0, 1.0));
        float subFill = (1.0 - smoothstep(subW - aa, subW + aa, subV))
                      * smoothstep(0.18, 0.24, subU) * (1.0 - smoothstep(0.54 - aa, 0.56 + aa, subU));
        float subSpine = exp(-pow(subV / 0.018, 2.0))
                       * smoothstep(0.20, 0.25, subU) * (1.0 - smoothstep(0.50, 0.56, subU));

        float plate = max(max(innerRing * 0.50, rayFill * 0.66), max(bPlate * 0.64, subFill * 0.58));
        float spine = max(max(innerRing * 0.82, max(rayRib * 0.86, budEdge * 0.78)), max(bSpine * 0.76, subSpine * 0.78));
        return vec2(plate, spine);
    }
}
