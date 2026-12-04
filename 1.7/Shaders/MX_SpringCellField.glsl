// 春泉涌流格边轮廓解析场（供地面湿润、活水面与周向光幕三个着色器共用）。
// 调用前先设置 gR2 = R * R 并执行 buildLevels(X, Z)，即可精确查询到阶梯格边的平方距离。

const int LEVELS = 5;

float gHz[LEVELS];
float gHdu[LEVELS];
float gVdu[LEVELS];
vec2 gVspan[LEVELS];
float gR2;

float wOf(int k)
{
    float kk = float(k);
    float v = gR2 - kk * kk;
    return v < 0.0 ? -1.0 : floor(sqrt(v) + 1.0e-4);
}

void buildLevels(float X, float Z)
{
    int kz = int(floor(Z));
    int kx = int(floor(X));
    for (int i = 0; i < LEVELS; i++)
    {
        int k = kz - 2 + i;
        float lo = wOf(k);
        float hi = wOf(k + 1);
        gHz[i] = float(k) + 0.5;
        if ((lo < 0.0 && hi < 0.0) || lo == hi)
        {
            gHdu[i] = 1.0e9;
        }
        else
        {
            float a = min(lo, hi) + 0.5;
            float b = max(lo, hi) + 0.5;
            float du = max(0.0, max(a - abs(X), abs(X) - b));
            gHdu[i] = du * du;
        }

        int k2 = kx - 2 + i;
        float lo2 = wOf(k2);
        float hi2 = wOf(k2 + 1);
        float du2 = X - (float(k2) + 0.5);
        if ((lo2 < 0.0 && hi2 < 0.0) || lo2 == hi2)
        {
            gVdu[i] = 1.0e9;
            gVspan[i] = vec2(1.0e9, 1.0e9);
        }
        else
        {
            gVdu[i] = du2 * du2;
            gVspan[i] = vec2(min(lo2, hi2) + 0.5, max(lo2, hi2) + 0.5);
        }
    }
}

float dist2At(float Z)
{
    float best = 1.0e9;
    float az = abs(Z);
    for (int i = 0; i < LEVELS; i++)
    {
        float dz = Z - gHz[i];
        best = min(best, gHdu[i] + dz * dz);

        float dv = max(0.0, max(gVspan[i].x - az, az - gVspan[i].y));
        best = min(best, gVdu[i] + dv * dv);
    }
    return best;
}

bool cellInside(float X, float Z)
{
    float cx = floor(X + 0.5);
    float cz = floor(Z + 0.5);
    return (cx * cx + cz * cz) <= gR2 + 1.0e-4;
}
