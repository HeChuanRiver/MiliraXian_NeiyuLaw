#version 450

// 3D 冰穹内慢速飘雪雪片（queue 3152，Alpha 混合，不进泛光）。
// 通过粒子颜色的蓝色通道微差区分柔白雪絮与极轻柔的六角雪片，无刺眼光晕。
layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color; // @color @default = vec4(0.95, 0.98, 1.00, 1.0)
} u;

const float PI = 3.14159265;

void main()
{
    vec2 p = vUv * 2.0 - 1.0;
    float r = length(p);
    if (r > 1.0)
    {
        discard;
    }

    // 粒子颜色 r < 0.96 表示带轻柔六角轮廓的小雪片，否则为柔白雪絮
    float m;
    if (vColor.r < 0.96)
    {
        float a = atan(p.y, p.x);
        float sec = abs(mod(a + PI / 6.0, PI / 3.0) - PI / 6.0);
        float starR = 0.56 + 0.42 * pow(cos(sec * 3.0), 2.0);
        m = 1.0 - smoothstep(starR * 0.42, starR, r);
    }
    else
    {
        m = exp(-r * r * 3.8) * (1.0 - smoothstep(0.72, 1.0, r));
    }

    float alpha = clamp(m * vColor.a * u._Color.a, 0.0, 1.0);
    if (alpha < 0.004)
    {
        discard;
    }
    outColor = vec4(u._Color.rgb, alpha);
}
