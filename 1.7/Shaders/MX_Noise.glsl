// 公共噪声与基础数学工具（供 1.7/Shaders/Map/ 下的着色器通过 #include "MX_Noise.glsl" 引用）。
// 全部采用 32 位整数位混哈希 + 五次平滑曲线，避免 Slang 优化导致相邻晶格边界撕裂。

const float MX_PI = 3.14159265;
const float MX_TAU = 6.28318530;

float sq(float x)
{
    return x * x;
}

vec2 rot2(vec2 p, float a)
{
    float c = cos(a);
    float s = sin(a);
    return vec2(p.x * c - p.y * s, p.x * s + p.y * c);
}

float hashInt(ivec2 p)
{
    uvec2 q = uvec2(p) * uvec2(1597334677u, 3812015801u);
    uint n = (q.x ^ q.y) * 1597334677u;
    n ^= (n >> 16u);
    return float(n & 16777215u) * (1.0 / 16777216.0);
}

float hash1(int k)
{
    uint n = uint(k) * 1597334677u + 3812015801u;
    n ^= (n >> 16u);
    n *= 2246822519u;
    n ^= (n >> 13u);
    return float(n & 16777215u) * (1.0 / 16777216.0);
}

// 五次 Perlin 曲线值噪声（输出 [-1, 1]，在晶格边界一二阶导数均为 0，适合水波法线与云絮）。
float vnoise(vec2 p)
{
    vec2 fi = floor(p);
    vec2 f = p - fi;
    vec2 w = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
    ivec2 i = ivec2(fi);
    float a = hashInt(i);
    float b = hashInt(i + ivec2(1, 0));
    float c = hashInt(i + ivec2(0, 1));
    float d = hashInt(i + ivec2(1, 1));
    return mix(mix(a, b, w.x), mix(c, d, w.x), w.y) * 2.0 - 1.0;
}

float fbm(vec2 p)
{
    return 0.55 * vnoise(p)
        + 0.30 * vnoise(p * 2.07 + vec2(7.3, -4.1))
        + 0.15 * vnoise(p * 4.19 + vec2(-2.9, 9.4));
}
