using System;
using System.Collections.Generic;
using MiliraXian.Characters.Common.Vfx.Emitter;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Mingyuan;

[DefOf]
public static class MingyuanVisualDefOf
{
    public static VfxDef MX_MY_SkillBurst;
    public static VfxDef MX_MY_RebirthRings;
    public static VfxDef MX_MY_Bow;
    public static VfxDef MX_MY_WhiteFlame;
    public static VfxDef MX_MY_Fire;
}

// Handles are transient. Each owner writes its visual data on the main thread.
internal struct MingyuanVisualBinding
{
    private VfxEmitterHandle handle;

    internal MingyuanVisualEmitter Get(Thing owner, VfxDef def)
    {
        if (!owner.Spawned) return null;
        var host = owner.Map.GetComponent<MapComponent_VfxEmitterHost>();
        if (handle.Host != host || !host.TryGetEmitter(handle, out MingyuanVisualEmitter live))
        {
            handle.Host?.Destroy(handle);
            handle = host.Spawn(def, VfxAnchor.Attached(owner));
            return host.TryGetEmitter(handle, out live) ? live : null;
        }
        host.Maintain(handle);
        return live;
    }

    internal MingyuanVisualEmitter BeginFrame(Thing owner, VfxDef def)
    {
        var emitter = Get(owner, def);
        emitter?.BeginFrame();
        return emitter;
    }

    internal void End()
    {
        handle.Host?.Destroy(handle);
        handle = default;
    }
}

// Only layers with a custom vertex layout live here. Standard Sprite and Ribbon
// passes stay in VfxDef.passes and keep their original renderers and bindings.
public sealed class MingyuanMeshLayers : DefModExtension
{
    public List<VfxPassDef> layers = new();

    public override IEnumerable<string> ConfigErrors()
    {
        var names = new HashSet<string>();
        foreach (var layer in layers)
        {
            if (layer == null)
            {
                yield return "明渊特效包含空网格层。";
                continue;
            }
            if (layer.name.NullOrEmpty() || !names.Add(layer.name))
                yield return $"明渊网格层名称缺失或重复：{layer.name}";
            if (layer.texture.NullOrEmpty())
                yield return $"{layer.name} 未指定贴图，纯着色图层请填写 White。";
            if (layer.shaderDef.NullOrEmpty() || DefDatabase<ShaderDef>.GetNamedSilentFail(layer.shaderDef) == null)
                yield return $"{layer.name} 缺少 ShaderDef {layer.shaderDef}";
            if (!layer.bloomGroup.NullOrEmpty() && DefDatabase<MiliraXian.Characters.Common.Vfx.ScreenBloomGroupDef>.GetNamedSilentFail(layer.bloomGroup) == null)
                yield return $"{layer.name} 缺少泛光组 {layer.bloomGroup}";
        }
    }

    internal static VfxPass Compile(VfxPassDef layer, IVfxRenderer renderer) => new()
    {
        Name = layer.name,
        Renderer = renderer,
        Layer = layer.layer,
        ShaderDefName = layer.shaderDef,
        Material = layer.texture == "White"
            ? VfxMaterialCache.FromShader(BaseContent.WhiteTex, layer.shaderDef)
            : VfxMaterialCache.FromTexture(layer.texture, layer.shaderDef),
        BloomGroup = layer.bloomGroup,
        BloomTint = layer.bloomTint,
        BloomIntensity = layer.bloomIntensity,
        BloomOnly = layer.bloomOnly
    };
}

internal sealed class MingyuanVisualEffect : VfxEffect
{
    internal MingyuanVisualEffect(VfxDef def) : base(def) { }

    internal VfxPass[] FirePasses { get; private set; }
    internal int ScorchIndex { get; private set; }
    private Mesh[] previewParticles;

    internal override void Build(VfxDef def)
    {
        base.Build(def);
        Passes.Insert(0, new VfxPass { Name = "prepare", Renderer = Prepare.Instance });
        var extension = def.GetModExtension<MingyuanMeshLayers>();
        if (extension == null)
        {
            if (def == MingyuanVisualDefOf.MX_MY_Fire)
                throw new InvalidOperationException($"{def.defName} 缺少明渊火焰网格层。");
            return;
        }
        FirePasses = new VfxPass[(int)MingyuanFireLayer.Count];
        foreach (var source in extension.layers)
        {
            if (!Enum.TryParse(source.name, out MingyuanFireLayer layer)
                || (uint)layer >= (uint)MingyuanFireLayer.Count || layer.ToString() != source.name
                || FirePasses[(int)layer] != null)
                throw new InvalidOperationException($"{def.defName} 的网格层未知或重复：{source.name}");
            string expected = layer switch
            {
                MingyuanFireLayer.Scorch => "Scorch",
                >= MingyuanFireLayer.CombustionSigil => "Combustion",
                _ => "FireInstances"
            };
            if (source.renderer != expected)
                throw new InvalidOperationException($"{def.defName} 的 {layer} 应使用 {expected}");
            var pass = MingyuanMeshLayers.Compile(source, null);
            if (layer == MingyuanFireLayer.Scorch)
            {
                ScorchIndex = Passes.Count;
                pass.Renderer = MingyuanScorchRenderer.Instance;
            }
            else if (layer >= MingyuanFireLayer.CombustionSigil)
                pass.Renderer = MingyuanFireLayerRenderer.Instance;
            else
            {
                // Prepare queues the two custom rows for the host's shared instance batch.
                if (source.instanceVectors != 2 || source.bloomOnly)
                    throw new InvalidOperationException($"{def.defName} 的 {layer} 需要两行实例数据和主画面。");
                pass.InstanceVectors = 2;
                string mesh = layer switch
                {
                    MingyuanFireLayer.Funnel => "funnel",
                    MingyuanFireLayer.Sparks => "sparks",
                    _ => "quad"
                };
                if (source.instanceMesh != mesh)
                    throw new InvalidOperationException($"{def.defName} 的 {layer} 需要 {mesh} 网格。");
                if (mesh == "quad") pass.Mesh = MeshPool.plane10;
            }
            FirePasses[(int)layer] = pass;
            Passes.Add(pass);
        }
        for (int i = 0; i < FirePasses.Length; i++)
            if (FirePasses[i] == null)
                throw new InvalidOperationException($"{def.defName} 缺少网格层 {(MingyuanFireLayer)i}");

        // Create owned templates only after the complete set has passed validation.
        FirePasses[(int)MingyuanFireLayer.Funnel].Mesh = MingyuanFireVfx.BuildFunnel();
        FirePasses[(int)MingyuanFireLayer.Sparks].Mesh = MingyuanFireVfx.BuildParticles();
    }

    internal Mesh PreviewParticles(int quality, int count)
    {
        previewParticles ??= new Mesh[3];
        return previewParticles[quality] ??= MingyuanFireVfx.BuildParticles(count);
    }

    internal override void Release()
    {
        if (FirePasses != null)
        {
            UnityEngine.Object.Destroy(FirePasses[(int)MingyuanFireLayer.Funnel].Mesh);
            UnityEngine.Object.Destroy(FirePasses[(int)MingyuanFireLayer.Sparks].Mesh);
        }
        if (previewParticles != null)
            foreach (var mesh in previewParticles)
                if (mesh != null) UnityEngine.Object.Destroy(mesh);
        base.Release();
    }

    private sealed class Prepare : IVfxRenderer
    {
        internal static readonly Prepare Instance = new();
        public void Render(VfxEmitter emitter, VfxPass pass, int passIndex, in VfxRenderContext context) =>
            ((MingyuanVisualEmitter)emitter).PrepareFrame(context.Engine);
    }
}

internal enum MingyuanSprite { GoldLine, RedLine, BowEmber, BowGold, Crown, Wake, Arrow, ArrowGlow, Incoming, Halo, Core, Inner }

internal class MingyuanVisualEmitter : VfxEmitter
{
    private int stripSlot;
    private int stripId;
    private readonly MingyuanFireBatch[] batches = new MingyuanFireBatch[(int)MingyuanFireLayer.Count - (int)MingyuanFireLayer.CombustionSigil];

    private readonly record struct Instance(MingyuanFireLayer Layer, Matrix4x4 Matrix, Vector4 Frame, Vector4 Shape);
    private List<Instance> instances;
    private List<(Material material, Matrix4x4 matrix, float alpha)> fallback;
    private readonly Vector4[] instanceRow = new Vector4[2];
    private int pushedFrame = -1;
    internal int ScorchDuration;
    internal Mesh ScorchMesh => MeshAt(((MingyuanVisualEffect)Effect).ScorchIndex);

    internal override void Reset(VfxEffect effect, VfxAnchor anchor, int version, int nowTick, Vector3 position)
    {
        base.Reset(effect, anchor, version, nowTick, position);
        stripSlot = effect.ParticleFloatSlot("strip");
        pushedFrame = -1;
        ClearGeometry();
    }

    internal override bool Advance(float deltaSeconds, int nowTick, Map map)
    {
        // Owner-supplied ribbon edges and sprites already have final positions for this frame.
        int count = Count;
        Count = 0;
        bool alive = base.Advance(deltaSeconds, nowTick, map);
        Count = count;
        return alive;
    }

    private void ClearGeometry()
    {
        Count = stripId = ScorchDuration = 0;
        instances?.Clear();
        fallback?.Clear();
        foreach (var batch in batches) batch?.Clear();
    }

    protected override void OnRelease()
    {
        ClearGeometry();
        base.OnRelease();
    }

    internal void BeginFrame()
    {
        ClearGeometry();
        pushedFrame = Time.frameCount;
    }

    internal void AddInstance(MingyuanFireLayer layer, Matrix4x4 matrix, Vector4 frame, Vector4 shape) =>
        (instances ??= new()).Add(new Instance(layer, matrix, frame, shape));

    internal void AddFallback(Material material, Matrix4x4 matrix, float alpha)
    {
        if (material != null) (fallback ??= new()).Add((material, matrix, alpha));
    }

    internal virtual void PrepareFrame(VfxEngine engine)
    {
        // MapComponentUpdate runs after DrawDynamicThings. Never reuse a stale sample.
        if (pushedFrame != Time.frameCount || !DebugViewSettings.drawThingsDynamic
            || !Anchor.TryResolve(engine.Map, out _))
        {
            ClearGeometry();
            return;
        }
        if (fallback is { Count: > 0 })
        {
            var block = engine.Block;
            block.Clear();
            foreach (var item in fallback)
            {
                block.SetColor(ShaderPropertyIDs.Color, Color.white.WithAlpha(item.alpha * Alpha));
                engine.Draw(MeshPool.plane10, item.matrix, item.material, 0);
            }
            block.Clear();
        }
        if (instances == null) return;
        var passes = ((MingyuanVisualEffect)Effect).FirePasses;
        foreach (var item in instances)
        {
            instanceRow[0] = item.Frame;
            instanceRow[1] = item.Shape;
            engine.AddInstance(passes[(int)item.Layer], item.Matrix, instanceRow, 0);
        }
    }

    internal MingyuanFireBatch Batch(MingyuanFireLayer layer) =>
        batches[(int)layer - (int)MingyuanFireLayer.CombustionSigil] ??= new MingyuanFireBatch();

    internal MingyuanFireBatch ExistingBatch(MingyuanFireLayer layer) => batches[(int)layer - (int)MingyuanFireLayer.CombustionSigil];

    // A two-edge ribbon represents an arbitrarily proportioned, rotated quad. U runs across
    // the picture, V along it, matching plane10's four UVs even on non-square bow textures.
    internal void Quad(MingyuanSprite group, Vector3 center, Vector3 right, Vector3 forward, Color color)
    {
        if (color.a <= 0.001f) return;
        int id = ++stripId;
        Edge(group, center - right, forward, color, id);
        Edge(group, center + right, forward, color, id);
    }

    private void Edge(MingyuanSprite group, Vector3 point, Vector3 halfHeight, Color color, int id)
    {
        int i = Emit(point, 0f, 1f, color, (int)group);
        if (i < 0) return;
        Particles[i].Side = -halfHeight;
        SetChannel(i, stripSlot, id);
    }

    internal void Line(MingyuanSprite group, Vector3 a, Vector3 b, float width, Color color)
    {
        Vector3 length = (a - b).Yto0();
        if (Mathf.Abs(length.x) < 0.01f && Mathf.Abs(length.z) < 0.01f) return;
        Vector3 right = new Vector3(length.z, 0f, -length.x).normalized * (width * 0.5f);
        Quad(group, (a + b) * 0.5f, right, length * 0.5f, color);
    }

    internal void Sprite(MingyuanSprite group, Vector3 position, float size, float rotation, Color tint)
    {
        int i = Emit(position, 0f, size, tint, (int)group);
        if (i >= 0) Particles[i].RotationDegrees = -rotation;
    }
}

internal abstract class MingyuanTimedEmitter : MingyuanVisualEmitter
{
    internal override void PrepareFrame(VfxEngine engine)
    {
        BeginFrame();
        var cell = Position.ToIntVec3();
        if (!DebugViewSettings.drawThingsDynamic || !cell.InBounds(engine.Map) || cell.Fogged(engine.Map)) return;
        var view = Find.CameraDriver.CurrentViewRect.ExpandedBy(1);
        if (WorldComponent_GravshipController.GravshipRenderInProgess)
            view = view.Encapsulate(WorldComponent_GravshipController.GravshipRenderBounds);
        if (Intersects(view)) PopulateBurst();
    }

    protected virtual bool Intersects(CellRect view) => view.Contains(Position.ToIntVec3());
    protected abstract void PopulateBurst();
}
