#version 450

layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;
layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color; // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
} u;

void main()
{
    vec2 p = vUv * 2.0 - 1.0;
    float y = p.y + 0.05;
    float x = p.x + 0.30 * y * y - 0.12 * y;
    float distance = length(vec2(x / (0.68 + 0.20 * y), y / 0.94)) - 1.0;
    distance = max(distance, 0.065 - length(vec2(x, (y - 0.90) * 0.8)));
    float aa = max(fwidth(distance), 0.025);
    float coverage = 1.0 - smoothstep(-aa, aa, distance);

    float fold = 1.0 - smoothstep(0.01, 0.24, abs(x + 0.13 * y));
    float rim = smoothstep(-0.24, -0.03, distance);
    vec3 shaded = vColor.rgb * mix(0.68, 1.05, smoothstep(-0.35, 0.2, x));
    vec3 color = mix(shaded, vec3(1.0, 0.96, 1.0), min(0.92, 0.54 * fold + 0.69 * rim));
    outColor = vec4(color, coverage * vColor.a) * u._Color;
}
