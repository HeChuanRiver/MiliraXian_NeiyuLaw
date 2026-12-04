using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace MiliraXian.Characters.Common.Vfx.Emitter
{
    /// <summary>
    /// The authored definition of one effect: how long it lives and which strokes draw it.
    ///
    /// Content lives here rather than in C# constants: tuning, textures, layers and the pass list
    /// are what an author edits, and <see cref="ConfigErrors"/> turns every typo into a startup
    /// error instead of a silently missing effect.
    /// </summary>
    public class VfxDef : Def
    {
        /// <summary>How long the emitter takes to fade once <c>Maintain</c> stops or lifetime ends.</summary>
        public float fadeOutSeconds = 0.35f;

        /// <summary>Total life; zero or less means "until <c>Maintain</c> stops".</summary>
        public float lifetimeSeconds;

        /// <summary>When false, the emitter lives for <see cref="lifetimeSeconds"/> without per-tick Maintain calls.</summary>
        public bool requireMaintain = true;

        /// <summary>Upper bound on simultaneous particles; 0 is valid for pure Field effects.</summary>
        public int capacity;

        /// <summary>The strokes, drawn in order. Add new ones on the end; never rewrite the old ones.</summary>
        public List<VfxPassDef> passes = new();

        /// <summary>
        /// A <see cref="VfxSpec"/> subclass that backs this effect's per-vfx object — one instance
        /// for every effect of this def. Optional: defs whose look the data already describes leave
        /// it empty.
        /// </summary>
        public string vfxClass;

        /// <summary>
        /// A <see cref="VfxEmitter"/> subclass instantiated once per spawn, for code paths that keep
        /// state of their own. Optional.
        /// </summary>
        public string emitterClass;

        public override IEnumerable<string> ConfigErrors()
        {
            foreach (string error in base.ConfigErrors())
            {
                yield return error;
            }

            if (capacity < 0)
            {
                yield return "capacity must not be negative";
            }
            if (fadeOutSeconds < 0f)
            {
                yield return "fadeOutSeconds must not be negative";
            }
            if (lifetimeSeconds < 0f)
            {
                yield return "lifetimeSeconds must not be negative";
            }
            if (!requireMaintain && lifetimeSeconds <= 0f)
            {
                yield return "requireMaintain is false, so lifetimeSeconds must be positive";
            }
            if (!vfxClass.NullOrEmpty() && !VfxDefCompiler.IsValidVfxClass(vfxClass))
            {
                yield return "vfxClass '" + vfxClass + "' is not a VfxSpec";
            }
            if (!emitterClass.NullOrEmpty() && !VfxDefCompiler.IsValidEmitterClass(emitterClass))
            {
                yield return "emitterClass '" + emitterClass + "' is not a VfxEmitter";
            }
            if (passes.NullOrEmpty())
            {
                yield return "has no passes";
                yield break;
            }

            for (int i = 0; i < passes.Count; i++)
            {
                VfxPassDef pass = passes[i];
                if (pass == null)
                {
                    yield return "passes[" + i + "] is null";
                    continue;
                }

                string prefix = "passes[" + i + "] (" + pass.name + "): ";
                if (!VfxRenderers.TryGet(pass.renderer, out _))
                {
                    yield return prefix + "unknown renderer '" + pass.renderer + "'";
                }
                if (!pass.shaderDef.NullOrEmpty() && DefDatabase<ShaderDef>.GetNamedSilentFail(pass.shaderDef) == null)
                {
                    yield return prefix + "missing shader '" + pass.shaderDef + "'";
                }
                if (!pass.materialDef.NullOrEmpty() && DefDatabase<MaterialDef>.GetNamedSilentFail(pass.materialDef) == null)
                {
                    yield return prefix + "missing material '" + pass.materialDef + "'";
                }
                // Texture existence is deliberately not checked here: ConfigErrors may run off the
                // main thread, where ContentFinder is not allowed. The material compiler checks it
                // on the main thread and logs once.
                if (!pass.texture.NullOrEmpty() && pass.texture != "White" && pass.texture.Contains("\\"))
                {
                    yield return prefix + "texture path must use '/' separators: '" + pass.texture + "'";
                }
                if (!pass.bloomGroup.NullOrEmpty()
                    && DefDatabase<ScreenBloomGroupDef>.GetNamedSilentFail(pass.bloomGroup) == null)
                {
                    yield return prefix + "missing bloom group '" + pass.bloomGroup + "'";
                }

                if (pass.renderer == VfxRenderers.Field && pass.field == null)
                {
                    yield return prefix + "the Field renderer needs a <field> block";
                }
                if (pass.renderer == VfxRenderers.Sprite && pass.sprite == null)
                {
                    yield return prefix + "the Sprite renderer needs a <sprite> block";
                }
                if (pass.renderer == VfxRenderers.Streak && pass.streak == null)
                {
                    yield return prefix + "the Streak renderer needs a <streak> block";
                }
                if (pass.renderer == VfxRenderers.Ribbon && pass.ribbon == null)
                {
                    yield return prefix + "the Ribbon renderer needs a <ribbon> block";
                }

                foreach (string error in ValidateBindings(pass.field?.bindings, prefix + "field"))
                {
                    yield return error;
                }
                foreach (string error in ValidateBindings(pass.sprite?.bindings, prefix + "sprite"))
                {
                    yield return error;
                }
                foreach (string error in ValidateBindings(pass.streak?.bindings, prefix + "streak"))
                {
                    yield return error;
                }
                foreach (string error in ValidateBindings(pass.ribbon?.bindings, prefix + "ribbon"))
                {
                    yield return error;
                }

                if (pass.field != null && pass.field.sizeFromRadius && pass.field.radiusPadding < 0f)
                {
                    yield return prefix + "field.radiusPadding must not be negative";
                }
                if (pass.sprite != null && (pass.sprite.atlasColumns < 1 || pass.sprite.atlasRows < 1))
                {
                    yield return prefix + "sprite.atlasColumns/atlasRows must be at least 1";
                }
                if (pass.ribbon != null && pass.ribbon.vFrames < 1)
                {
                    yield return prefix + "ribbon.vFrames must be at least 1";
                }
            }
        }

        /// <summary>
        /// Shared syntax checks for a pass's uniform bindings. Channel existence is checked later in
        /// <see cref="VfxEffect"/> because <c>ConfigErrors</c> runs before <c>[StaticConstructorOnStartup]</c>.
        /// </summary>
        private static IEnumerable<string> ValidateBindings(List<VfxBindingDef> bindings, string label)
        {
            if (bindings == null)
            {
                yield break;
            }
            for (int b = 0; b < bindings.Count; b++)
            {
                VfxBindingDef binding = bindings[b];
                if (binding == null)
                {
                    yield return label + ".bindings[" + b + "] is null";
                    continue;
                }
                if (binding.uniform.NullOrEmpty())
                {
                    yield return label + ".bindings[" + b + "] has no uniform";
                    continue;
                }
                if (binding.component < -1 || binding.component > 3)
                {
                    yield return label + ".bindings[" + b + "].component must be -1..3";
                }
                if (!binding.frame.NullOrEmpty())
                {
                    string frame = binding.frame.Trim();
                    if (frame != "screenPerCell" && frame != "time")
                    {
                        yield return label + ".bindings[" + b + "] uses unknown frame uniform '" + binding.frame + "'";
                    }
                }
                if (!binding.texture.NullOrEmpty() && binding.texture != "White" && binding.texture.Contains("\\"))
                {
                    yield return label + ".bindings[" + b + "] texture path must use '/' separators: '" + binding.texture + "'";
                }
            }
        }
    }

    /// <summary>One stroke: which renderer draws it, with which material, on which layer.</summary>
    public class VfxPassDef
    {
        public string name = "pass";

        /// <summary>A renderer kind name; see <see cref="VfxRenderers"/>.</summary>
        public string renderer = VfxRenderers.Field;

        /// <summary>A texture path, or <c>White</c> for the engine's white base texture.</summary>
        public string texture;

        public string shaderDef;

        /// <summary>An XML MaterialDef, used instead of shader + texture when set.</summary>
        public string materialDef;

        public int layer;

        public string bloomGroup;

        public Color bloomTint = Color.white;

        public float bloomIntensity = 1f;

        /// <summary>When true, submits only to ScreenBloom and skips the main draw.</summary>
        public bool bloomOnly;

        /// <summary>Which particle group this stroke draws, or -1 for every particle.</summary>
        public int particleGroup = -1;

        /// <summary>
        /// Draws this stroke as instances of one shared unit mesh: <c>quad</c>/<c>plane</c> selects the
        /// built-in shape, and <see cref="instanceVectors"/> says how many vec4 the shader reads per
        /// instance. Empty means "build the geometry per emitter" (the non-instanced path).
        /// </summary>
        public string instanceMesh;

        /// <summary>Vec4 of per-instance data the shader reads (1..4); 0 for the non-instanced path.</summary>
        public int instanceVectors;

        /// <summary>Parameters read by the Field renderer; required for that kind.</summary>
        public VfxFieldDef field;

        /// <summary>Parameters read by the Sprite renderer; required for that kind.</summary>
        public VfxSpriteDef sprite;

        /// <summary>Parameters read by the Streak renderer; required for that kind.</summary>
        public VfxStreakDef streak;

        /// <summary>Parameters read by the Ribbon renderer; required for that kind.</summary>
        public VfxRibbonDef ribbon;
    }

    /// <summary>How a Ribbon stroke connects ordered particles into one or more strips.</summary>
    public class VfxRibbonDef
    {
        /// <summary>Base strip width in cells (multiplied by particle size when <see cref="useParticleSize"/> is on).</summary>
        public float width = 0.2f;

        public bool useParticleSize = true;

        public bool useParticleColor = true;

        public Color tint = Color.white;

        public float vMin;

        public float vMax = 1f;

        /// <summary>Horizontal strip frame count for animated ribbons; 1 uses <see cref="vMin"/>..<see cref="vMax"/>.</summary>
        public int vFrames = 1;

        /// <summary>Emitter-level float channel supplying the current frame index when <see cref="vFrames"/> &gt; 1.</summary>
        public string frameChannel;

        /// <summary>When true, automatic U runs 0..1 across each strip instead of accumulating world length.</summary>
        public bool normalizeU;

        public float uScale = 1f;

        /// <summary>Optional per-particle float channel supplying explicit U coordinates.</summary>
        public string uChannel;

        /// <summary>Optional per-particle float channel; adjacent particles with different IDs start a new strip.</summary>
        public string ribbonIdChannel;

        public bool useAltitude;

        public AltitudeLayer altitude = AltitudeLayer.MoteOverhead;

        public float altitudeOffset;

        public List<VfxBindingDef> bindings = new();
    }

    /// <summary>How a Streak stroke turns each particle into a thin quad.</summary>
    public class VfxStreakDef
    {
        /// <summary>Cross-section width in cells.</summary>
        public float width = 0.02f;

        /// <summary>Alpha at the tail, as a share of the head's alpha.</summary>
        public float tailAlpha = 0.25f;

        public bool useAltitude;

        public AltitudeLayer altitude = AltitudeLayer.MoteOverhead;

        public float altitudeOffset;

        public List<VfxBindingDef> bindings = new();
    }

    /// <summary>How a Sprite stroke turns each particle into a quad.</summary>
    public class VfxSpriteDef
    {
        /// <summary>Base size in cells; multiplied by the particle's size when that is used.</summary>
        public Vector2 quadSize = new(1f, 1f);

        public bool useParticleSize = true;

        public bool useParticleRotation = true;

        public bool useParticleColor = true;

        /// <summary>Colour multiplier applied on top of each particle's colour.</summary>
        public Color tint = Color.white;

        public int atlasColumns = 1;

        public int atlasRows = 1;

        /// <summary>
        /// Degrees per second for the instanced mode. Rotation is left to the shader: it has the
        /// clock and each instance's spawn time, so no per-particle angle needs maintaining here.
        /// </summary>
        public float rotationRate;

        /// <summary>Channel holding the atlas frame index; empty for a fixed frame.</summary>
        public string frameChannel;

        /// <summary>Use the uv rect below verbatim instead of an atlas slice (uv as cell offsets).</summary>
        public bool useUvRect;

        public Vector2 uvMin = Vector2.zero;

        public Vector2 uvMax = Vector2.one;

        public bool flipU;

        public bool flipV;

        public bool useAltitude;

        public AltitudeLayer altitude = AltitudeLayer.MoteLow;

        public float altitudeOffset;

        public List<VfxBindingDef> bindings = new();
    }


    /// <summary>What a Field stroke covers and which uniforms its shader reads.</summary>
    public class VfxFieldDef
    {
        /// <summary>Quad extent in cells, used when <see cref="sizeFromRadius"/> is off.</summary>
        public Vector2 quadSize = new(1f, 1f);

        /// <summary>Extra north-south extent (a rising curtain spills past the field).</summary>
        public float extraHeight;

        /// <summary>When true the quad follows the <c>radius</c> channel: size = 2R + padding.</summary>
        public bool sizeFromRadius;

        public float radiusPadding = 3f;

        /// <summary>When true the stroke sits at <see cref="altitude"/> instead of the particle's height.</summary>
        public bool useAltitude = true;

        public AltitudeLayer altitude = AltitudeLayer.MoteLow;

        public float altitudeOffset;

        /// <summary>Uniform for the quad's centre (vec4), or empty for none.</summary>
        public string centerUniform;

        /// <summary>Uniform for the quad's edge length, or empty for none.</summary>
        public string sizeUniform;

        /// <summary>Channel carrying the field's radius, for the instanced path.</summary>
        public string radiusChannel;

        /// <summary>Channel carrying the field's strength 0..1, for the instanced path.</summary>
        public string strengthChannel;

        /// <summary>Vec4 channel carrying the quad's half extents as (halfX, halfZ), or empty.</summary>
        public string sizeChannel;

        public List<VfxBindingDef> bindings = new();
    }

    /// <summary>One uniform write: a constant, a frame value, a texture, or a channel.</summary>
    public class VfxBindingDef
    {
        public string uniform;

        /// <summary>With <see cref="channel"/>: -1 writes a float uniform; 0..3 fills that slot of <see cref="value"/>.</summary>
        public int component = -1;

        /// <summary>A channel name, or empty to write a constant.</summary>
        public string channel;

        /// <summary>A vec4 channel name; when set it replaces the whole uniform with that vector.</summary>
        public string vecChannel;

        /// <summary>A frame-wide value (<c>screenPerCell</c> or <c>time</c>). Same for every stroke, per frame.</summary>
        public string frame;

        /// <summary>Static extra texture path (or <c>White</c>) bound to <see cref="uniform"/>.</summary>
        public string texture;

        /// <summary>Emitter-level dynamic texture channel name bound to <see cref="uniform"/>.</summary>
        public string texChannel;

        /// <summary>Float constant when set; otherwise constant bindings write <see cref="value"/> as a vec4.</summary>
        public float floatValue = float.NaN;

        public Vector4 value;
    }
}
