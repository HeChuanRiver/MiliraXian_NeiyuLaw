using System.Collections.Generic;
using MiliraXian.Characters.Common.Vfx.Emitter;
using UnityEngine;

namespace MiliraXian.Characters.Mingyuan;

// Separate shader/material and bloom profiles have separate, pooled pass meshes.
internal enum MingyuanFireLayer
{
    Fire, FireGlow, TimeGlow, Takeoff, Dive, Sword, SwordGlow, Sparks, Funnel, Scorch,
    CombustionSigil, CombustionImpact, CombustionBody, CombustionParticles, Count
}

internal sealed class MingyuanScorchRenderer : IVfxRenderer
{
    internal static readonly MingyuanScorchRenderer Instance = new();

    public void Render(VfxEmitter emitter, VfxPass pass, int passIndex, in VfxRenderContext context)
    {
        int duration = ((MingyuanVisualEmitter)emitter).ScorchDuration;
        if (duration <= 0 || pass.Material == null) return;
        var block = context.Engine.Block;
        block.Clear();
        MingyuanFireVfx.SetScorchTime(block, duration);
        Mesh mesh = emitter.MeshAt(passIndex);
        context.Engine.Bloom(context.Assets.Bloom(pass), mesh, pass.Material);
        if (!pass.BloomOnly) context.Engine.Draw(mesh, pass.Material, pass.Layer);
        block.Clear();
    }
}

internal sealed class MingyuanFireBatch
{
    private readonly VfxMeshWriter geometry = new();
    private readonly List<Vector4> frames = new();
    private readonly List<Vector4> shapes = new();
    // UV1 = bloom weight, particle id, world-space local X basis. UV2 and UV3 carry the animation.
    private readonly List<Vector4> details = new();
    private float boundsPadding;
    internal bool HasGeometry => !geometry.IsEmpty;
    internal bool HasGlow { get; private set; }

    internal void Clear()
    {
        geometry.Clear();
        frames.Clear();
        shapes.Clear();
        details.Clear();
        boundsPadding = 0f;
        HasGlow = false;
    }

    internal void Add(Matrix4x4 matrix, Vector4 frame, Vector4 shape, float intensity,
        int segments = 1, bool particles = false)
    {
        Vector3 center = matrix.MultiplyPoint3x4(Vector3.zero);
        Vector3 right = matrix.MultiplyVector(Vector3.right);
        Vector3 forward = matrix.MultiplyVector(Vector3.forward);
        Vector3 half = right * .5f;
        bool strip = segments > 1 && !particles;
        if (particles || strip)
            boundsPadding = Mathf.Max(boundsPadding, right.magnitude * (particles ? 1.5f : Mathf.Abs(shape.z)));
        for (int n = 0; n < segments; n++)
        {
            float t0 = strip ? n / (float)segments : 0f;
            float t1 = strip ? (n + 1) / (float)segments : 1f;
            Vector3 a = center + forward * (t0 - .5f);
            Vector3 b = center + forward * (t1 - .5f);
            geometry.AddQuad(a - half, b - half, b + half, a + half,
                new Vector2(0, t0), new Vector2(0, t1), new Vector2(1, t1), new Vector2(1, t0), Color.white);
            var data = particles || strip ? new Vector4(intensity, n, right.x, right.z)
                : new Vector4(intensity, 0f, 0f, 0f);
            for (int i = 0; i < 4; i++)
            {
                frames.Add(frame);
                shapes.Add(shape);
                details.Add(data);
            }
        }
        HasGlow |= intensity > 0f;
    }

    internal void Upload(Mesh mesh)
    {
        geometry.Upload(mesh);
        mesh.SetUVs(1, details);
        mesh.SetUVs(2, frames);
        mesh.SetUVs(3, shapes);
        if (boundsPadding > 0f)
        {
            var bounds = mesh.bounds;
            bounds.Expand(2f * boundsPadding);
            mesh.bounds = bounds;
        }
    }
}

internal sealed class MingyuanFireLayerRenderer : IVfxRenderer
{
    internal static readonly MingyuanFireLayerRenderer Instance = new();
    private static readonly int Batched = Shader.PropertyToID("_MxBatched");
    private static readonly int CombustionCapture = Shader.PropertyToID("_CombustionCapture");

    public void Render(VfxEmitter emitter, VfxPass pass, int passIndex, in VfxRenderContext context)
    {
        var passes = ((MingyuanVisualEffect)emitter.Effect).FirePasses;
        var layer = (MingyuanFireLayer)System.Array.IndexOf(passes, pass, (int)MingyuanFireLayer.CombustionSigil);
        var batch = ((MingyuanVisualEmitter)emitter).ExistingBatch(layer);
        if (batch?.HasGeometry != true || pass.Material == null) return;
        Mesh mesh = emitter.MeshAt(passIndex);
        batch.Upload(mesh);
        var block = context.Engine.Block;
        block.Clear();
        block.SetFloat(Batched, 1f);
        if (batch.HasGlow)
        {
            block.SetFloat(CombustionCapture, 1f);
            context.Engine.Bloom(context.Assets.Bloom(pass), mesh, pass.Material);
            block.SetFloat(CombustionCapture, 0f);
        }
        if (!pass.BloomOnly) context.Engine.Draw(mesh, pass.Material, pass.Layer);
        block.Clear();
    }
}
