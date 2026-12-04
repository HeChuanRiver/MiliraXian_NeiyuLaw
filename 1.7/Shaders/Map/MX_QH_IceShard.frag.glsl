#version 450

// 折射多边形冰晶碎片（queue 3153，复用 DistortionBackground 抓屏点，Alpha 混合，不进泛光）。
// 用于受击崩冰、光束命中碎冰与 3D 碎镜下坠：每片不对称棱镜冰片折射背景、带暗边对比与迎光白切棱。
layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;         // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    vec4 _AccentColor;   // @color @default = vec4(0.76, 0.92, 1.00, 1.0)
    vec4 _DistortScale;  // @default = vec4(0.0, 0.0, 0.25, 0.05)
} u;

layout(set = 2, binding = 1) uniform sampler2D _MainTex; // @default = white
layout(set = 2, binding = 2) uniform sampler2D _GrabDistortionBackground;

void main()
{
    vec2 p = vUv * 2.0 - 1.0;

    vec2 dpx = dFdx(p);
    vec2 dpy = dFdy(p);
    float lenX = length(dpx);
    float lenY = length(dpy);
    vec2 uScreenX = lenX > 1e-6 ? dpx / lenX : vec2(1.0, 0.0);
    vec2 uScreenY = lenY > 1e-6 ? dpy / lenY : vec2(0.0, 1.0);

    // 不对称尖锐菱形冰镜片（前尖更长、侧宽较窄）
    float ax = p.y >= 0.0 ? 0.92 : 0.56;
    float m = abs(p.y) / ax + abs(p.x) / 0.42;
    float body = 1.0 - smoothstep(0.88, 1.0, m);
    if (body < 0.002)
    {
        discard;
    }

    float edge = exp(-pow((m - 0.90) / 0.14, 2.0)) * body;
    float trough = smoothstep(0.62, 0.96, m) * 0.24;

    // 左右两切面反向微微折射背景
    float side = p.x >= 0.0 ? 1.0 : -1.0;
    vec2 nScreen = uScreenX * (side * 0.55) + uScreenY * 0.25;
    float ySign = u._DistortScale.y < 0.0 ? -1.0 : 1.0;
    vec2 dispCells = -vec2(nScreen.x, nScreen.y * ySign) * 0.12;
    vec2 grabUv = gl_FragCoord.xy / vec2(textureSize(_GrabDistortionBackground, 0));
    vec3 refr = texture(_GrabDistortionBackground, grabUv + dispCells * u._DistortScale.xy).rgb;

    // 亮暗双切面（随粒子颜色通道携带翻滚闪光强度）
    float glint = clamp(vColor.r, 0.35, 1.0);
    float facetTint = p.x >= 0.0 ? (0.34 + 0.26 * glint) : 0.14;
    vec3 iceCol = u._AccentColor.rgb * u._Color.rgb;
    vec3 col = refr * (1.0 - trough) * (1.0 - facetTint * 0.55) + iceCol * (facetTint * 0.72);
    col += vec3(1.0) * (edge * 0.62 * glint);

    float alpha = clamp(body * vColor.a * u._Color.a, 0.0, 1.0);
    outColor = vec4(max(col, vec3(0.0)), alpha);
}
