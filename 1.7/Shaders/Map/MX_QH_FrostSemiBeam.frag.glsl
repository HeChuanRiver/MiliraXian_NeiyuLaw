#version 450

// 霜月镜反击：修长棱晶折射半光束（queue 3153，复用 DistortionBackground 抓屏点，预乘混合）。
// 与水滴截然不同：不做圆鼓鼓的液滴轮廓，而是细长平直的六棱晶折射光束——
//   - 前端利落收尖（无笨重矛头横刺、无圆钝水珠头），中段平直纤细，尾端拉出丝滑光雾尾迹；
//   - 横截面为三面棱晶（中平面 + 左右斜切棱），产生干脆的线性棱镜折射、细微冷色散与纵向晶棱光带；
//   - 内部一条收敛的冷白细光芯 + 高速流动的纵纹折射光丝，拉近看仍是利落的光晶束而非水滴；
//   - 当 _GlowOnly > 0.5 时仅输出细光芯与棱边微泛光，绝不采样抓屏纹理。
layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;           // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _BloomTint;       // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _AccentColor;     // @color @default = vec4(0.58, 0.88, 1.00, 1.0)
    vec4 _CrestColor;      // @color @default = vec4(0.96, 0.99, 1.00, 1.0)
    vec4 _DistortScale;    // @default = vec4(0.0, 0.0, 0.25, 0.05)
    float _GlowOnly;       // @default = 0.0
    float _BloomIntensity; // @default = 1.0
    float _Time;           // @default = 0.0
} u;

layout(set = 2, binding = 1) uniform sampler2D _MainTex; // @default = white
layout(set = 2, binding = 2) uniform sampler2D _GrabDistortionBackground;

#include "MX_Noise.glsl"

void main()
{
    // p.x ∈ [-1, 1] 为横向，p.y ∈ [0, 1] 为尾端(0)到前端(1)
    vec2 p = vec2(vUv.x * 2.0 - 1.0, vUv.y);

    // 还原旋转面片的屏幕横向基向量
    vec2 dpx = dFdx(p);
    vec2 dpy = dFdy(p);
    float lenX = length(dpx);
    float lenY = length(dpy);
    vec2 uScreenX = lenX > 1e-6 ? dpx / lenX : vec2(1.0, 0.0);
    vec2 uScreenY = lenY > 1e-6 ? dpy / lenY : vec2(0.0, 1.0);

    // 纤细平直的棱晶光束包络：前端 12% 利落削尖，主体平直修长，后半段丝滑拉细成光尾
    float y = clamp(p.y, 0.0, 1.0);
    float frontW = smoothstep(1.0, 0.87, y);
    float shaftW = mix(0.22, 0.84, pow(y, 0.52));
    float halfW = max(0.035, shaftW * frontW);

    float q = p.x / halfW;
    float absQ = abs(q);
    float tailFade = smoothstep(0.0, 0.24, y);
    float tipCut = 1.0 - smoothstep(0.985, 1.0, y);
    float bodyMask = (1.0 - smoothstep(0.78, 1.0, absQ)) * tailFade * tipCut;
    if (bodyMask < 0.002)
    {
        discard;
    }

    // 细微纵向高速流光纹（贴着光束向尾端疾掠，赋予光束速度感）
    float flow = 0.5 + 0.5 * vnoise(vec2(q * 3.2, y * 10.0 + u._Time * 28.0));
    float flowFine = 0.5 + 0.5 * vnoise(vec2(q * 6.5, y * 18.0 + u._Time * 42.0));

    // 六棱晶三切面横截面：中央平棱 (|q|<0.38) + 左右斜切棱 (0.38..1.0)
    float bevelRegion = smoothstep(0.30, 0.44, absQ);
    float ridgeLine = exp(-pow((absQ - 0.38) / 0.075, 2.0));
    float outerRim = exp(-pow((absQ - 0.86) / 0.11, 2.0));

    // 前端聚光能量，向尾端自然衰减
    float headEnergy = smoothstep(0.05, 0.92, y);
    float coreFilament = exp(-pow(q / 0.19, 2.0)) * (0.42 + 0.58 * headEnergy) * (0.82 + 0.18 * flow);
    float tipSpark = exp(-pow((y - 0.90) / 0.085, 2.0)) * exp(-pow(q / 0.32, 2.0)) * 0.55;
    float prismEdge = (ridgeLine * (0.38 + 0.28 * flowFine) + outerRim * 0.26) * (0.35 + 0.65 * headEnergy);

    float alpha = clamp(bodyMask * vColor.a * u._Color.a, 0.0, 1.0);
    vec3 accCol = u._AccentColor.rgb * vColor.rgb * u._Color.rgb;
    vec3 crestCol = u._CrestColor.rgb;

    // 泛光专属 Pass：仅对纤细内芯、棱脊微光与前沿小亮点给克制泛光
    if (u._GlowOnly > 0.5)
    {
        vec3 glowCol = crestCol * (coreFilament * 0.72 + tipSpark * 0.68)
            + accCol * (prismEdge * 0.48);
        glowCol *= alpha * u._BloomTint.rgb * u._BloomIntensity;
        outColor = vec4(max(glowCol, vec3(0.0)), 0.0);
        return;
    }

    // 主棱晶折射 Pass：仅在斜切棱面产生干净的线性横折与轻微棱镜色散，中央平棱保持通透锐利
    float side = q >= 0.0 ? 1.0 : -1.0;
    float ySign = u._DistortScale.y < 0.0 ? -1.0 : 1.0;
    vec2 refrDir = uScreenX * (side * bevelRegion * 0.85) + uScreenY * (0.14 * (flow - 0.5));
    vec2 dispCells = -vec2(refrDir.x, refrDir.y * ySign) * (0.095 * (0.45 + 0.55 * headEnergy));

    vec2 grabUv = gl_FragCoord.xy / vec2(textureSize(_GrabDistortionBackground, 0));
    vec2 uvOff = dispCells * u._DistortScale.xy;
    vec3 refrR = texture(_GrabDistortionBackground, grabUv + uvOff * 1.32).rgb;
    vec3 refrG = texture(_GrabDistortionBackground, grabUv + uvOff).rgb;
    vec3 refrB = texture(_GrabDistortionBackground, grabUv + uvOff * 0.68).rgb;
    vec3 refr = vec3(refrR.r, refrG.g, refrB.b);

    // 冷晶棱染色与纤细暗边轮廓（保证在亮地和暗地上都像一把利落的冷光刃）
    float prismTint = clamp(0.14 + 0.30 * bevelRegion + 0.14 * headEnergy, 0.0, 0.52);
    vec3 col = refr * (1.0 - prismTint * 0.42) + accCol * (prismTint * 0.52);

    float crispDark = smoothstep(0.72, 0.97, absQ) * 0.28;
    col *= (1.0 - crispDark);

    // 叠加纤细冷白光芯、六棱晶脊反射与前沿聚光
    col += crestCol * (coreFilament * 0.95 + tipSpark)
        + accCol * (prismEdge * 0.72 + flowFine * bevelRegion * 0.16 * headEnergy);

    outColor = vec4(max(col, vec3(0.0)) * alpha, alpha);
}
