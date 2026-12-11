using MiliraXian.Characters.Common.Vfx.BladeBody;
using UnityEngine;

namespace MiliraXian.Characters.Mingyuan;

internal static class MingyuanTimeBurnGeometry
{
    internal const float SecondaryCutAngle = 2.18f;
    internal const float BladeFlameLength = 1.55f;
    private const float DashBladeAngle = -48f;
    private const float WindupBladeAngle = -103f;

    internal static float Random(int seed, int index)
    {
        uint n = unchecked((uint)(seed * 747796405 + index * 2891336453L));
        n = ((n >> (int)((n >> 28) + 4)) ^ n) * 277803737u;
        return ((n >> 22) ^ n) / (float)uint.MaxValue;
    }

    internal static Vector3 Forward(float degrees)
    {
        float angle = degrees * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
    }

    internal static Vector3 Across(Vector3 direction) => new(direction.z, 0f, -direction.x);

    // The derivative of the sweep at the contact point sets the glass incision.
    internal static float CutAngle(float aim) => (aim + 28f) * Mathf.Deg2Rad;

    internal static float FinisherTravel(CompProperties_AbilityMingyuanTimeBurn p, float tick)
    {
        if (tick <= p.CutAt)
            return .5f * Mathf.Pow(Mathf.InverseLerp(p.FinisherAt, p.CutAt, tick), 1.9f);
        float through = Mathf.InverseLerp(p.CutAt + 2, p.FinisherAt + p.finisherTicks - 3, tick);
        return .5f + .5f * (1f - Mathf.Pow(1f - through, 2.6f));
    }

    internal static float DrawBack(CompProperties_AbilityMingyuanTimeBurn p, float tick) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(p.PrepareAt, p.PrepareAt + p.preparationTicks * .82f, tick));

    internal static Vector3 BodyOffset(CompProperties_AbilityMingyuanTimeBurn p, float tick, float aim)
    {
        Vector3 forward = Forward(aim);
        if (tick < p.chargeTicks)
            return -forward * (.19f * Mathf.Pow(Mathf.Clamp01(tick / p.chargeTicks), 2f));
        if (tick < p.PrepareAt || tick >= p.RewindAt) return Vector3.zero;
        float pull = DrawBack(p, tick);
        float strike = FinisherTravel(p, tick);
        float settle = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(p.CutAt + 7, p.RewindAt, tick));
        return (forward * (-.36f * pull + .87f * strike)
            + Across(forward) * (-.22f * pull + .54f * strike)) * settle;
    }

    internal static Vector3 DashPosition(CompProperties_AbilityMingyuanTimeBurn p, Vector3 origin,
        Vector3 landing, float tick, float aim)
    {
        float progress = Mathf.SmoothStep(0f, 1f, (tick - p.chargeTicks) / p.dashTicks);
        return Vector3.Lerp(origin, landing, progress) - Forward(aim) * (.19f * (1f - progress));
    }

    internal static BladePose BladePose(CompProperties_AbilityMingyuanTimeBurn p, float tick, float aim)
    {
        float angle;
        float lift = .15f;
        if (tick < p.chargeTicks)
            angle = Mathf.Lerp(-28f, -115f, Mathf.SmoothStep(0f, 1f, tick / p.chargeTicks));
        else if (tick < p.PrepareAt)
            angle = Mathf.Lerp(-115f, DashBladeAngle, Mathf.SmoothStep(0f, 1f, (tick - p.chargeTicks) / p.dashTicks));
        else if (tick < p.FinisherAt)
        {
            float pull = DrawBack(p, tick);
            angle = Mathf.Lerp(DashBladeAngle, WindupBladeAngle, pull);
            lift = Mathf.Lerp(.15f, .48f, pull);
        }
        else
        {
            float swing = FinisherTravel(p, tick) * 2f;
            angle = Mathf.Lerp(WindupBladeAngle, 0f, swing) + Mathf.Lerp(0f, 112f, swing - 1f);
            lift = Mathf.Lerp(.48f, .08f, swing) - Mathf.Lerp(0f, .23f, swing - 1f);
            float recover = Mathf.SmoothStep(0f, 1f, (tick - p.RewindAt) / p.rewindTicks);
            angle = Mathf.Lerp(angle, 0f, recover);
            lift = Mathf.Lerp(lift, .15f, recover);
        }
        Vector3 direction = Forward(aim + angle);
        return new BladePose
        {
            grip = direction * .33f + Vector3.forward * (.12f + lift),
            dir = direction,
            edge = Across(direction),
            heightToScreen = 1f,
            depthToScreen = 1f,
            reveal = 0f
        };
    }

    internal static float RewindProgress(float progress) =>
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.08f, .88f, progress));
}
