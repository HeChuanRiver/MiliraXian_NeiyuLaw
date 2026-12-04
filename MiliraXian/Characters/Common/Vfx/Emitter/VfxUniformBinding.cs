using System.Collections.Generic;
using UnityEngine;

namespace MiliraXian.Characters.Common.Vfx.Emitter
{
    /// <summary>
    /// One uniform written per frame: a constant, a float channel, or a whole vec4 channel.
    /// <see cref="Component"/> selects a slot of a vec4; -1 writes a float uniform.
    ///
    /// It belongs to a pass, not to a renderer: Field and Sprite both read these.
    /// </summary>
    internal struct VfxUniformBinding
    {
        /// <summary>Frame-uniform id for the camera-derived screen-per-cell value.</summary>
        internal const int ScreenPerCell = 1;

        /// <summary>Frame-uniform id for the shader's animation clock, in seconds.</summary>
        internal const int Time = 2;

        internal int Uniform;

        /// <summary>-1 writes a float uniform; 0..3 fills that slot of a vec4.</summary>
        internal int Component;

        /// <summary>A float channel id, or -1.</summary>
        internal int Channel;

        /// <summary>A vec4 channel id, or -1. When set it replaces the whole vector.</summary>
        internal int VecChannel;

        /// <summary>A frame uniform (see <see cref="VfxFrameUniforms"/>), or 0 for none.</summary>
        internal int Frame;

        /// <summary>A dynamic texture channel id, or -1.</summary>
        internal int TextureChannel;

        /// <summary>A static extra texture (normal map, noise map), or null.</summary>
        internal Texture Texture;

        internal Vector4 Constant;

        internal static VfxUniformBinding Float(int uniform, int channel)
        {
            return new VfxUniformBinding { Uniform = uniform, Component = -1, Channel = channel, VecChannel = -1, TextureChannel = -1, Frame = 0 };
        }

        internal static VfxUniformBinding FloatConstant(int uniform, float value)
        {
            return new VfxUniformBinding
            {
                Uniform = uniform,
                Component = -1,
                Channel = -1,
                VecChannel = -1,
                TextureChannel = -1,
                Constant = new Vector4(value, 0f, 0f, 0f),
            };
        }

        internal static VfxUniformBinding Vector(int uniform, Vector4 constant)
        {
            return new VfxUniformBinding
            {
                Uniform = uniform,
                Component = 0,
                Channel = -1,
                VecChannel = -1,
                TextureChannel = -1,
                Constant = constant,
            };
        }

        internal static VfxUniformBinding VectorChannel(int uniform, int component, int channel, Vector4 constant)
        {
            return new VfxUniformBinding
            {
                Uniform = uniform,
                Component = component,
                Channel = channel,
                VecChannel = -1,
                TextureChannel = -1,
                Constant = constant,
            };
        }

        /// <summary>Writes the whole vec4 uniform from a vec4 channel.</summary>
        internal static VfxUniformBinding FromVectorChannel(int uniform, int vecChannel)
        {
            return new VfxUniformBinding
            {
                Uniform = uniform,
                Component = 0,
                Channel = -1,
                VecChannel = vecChannel,
                TextureChannel = -1,
            };
        }

        /// <summary>Writes the whole vec4 uniform from a camera-derived frame value.</summary>
        internal static VfxUniformBinding FromFrame(int uniform, int frame)
        {
            return new VfxUniformBinding
            {
                Uniform = uniform,
                Component = 0,
                Channel = -1,
                VecChannel = -1,
                TextureChannel = -1,
                Frame = frame,
            };
        }

        internal static VfxUniformBinding FromTexture(int uniform, Texture texture)
        {
            return new VfxUniformBinding
            {
                Uniform = uniform,
                Component = -1,
                Channel = -1,
                VecChannel = -1,
                TextureChannel = -1,
                Texture = texture,
            };
        }

        internal static VfxUniformBinding FromTextureChannel(int uniform, int texChannel)
        {
            return new VfxUniformBinding
            {
                Uniform = uniform,
                Component = -1,
                Channel = -1,
                VecChannel = -1,
                TextureChannel = texChannel,
            };
        }

        /// <summary>
        /// Writes all bindings into the block. Returns false when any dynamic texture channel is
        /// currently null, signaling the renderer to skip submitting this pass rather than drawing a
        /// white fallback quad.
        /// </summary>
        internal static bool ApplyAll(MaterialPropertyBlock block, VfxEmitter emitter,
            List<VfxUniformBinding> bindings, VfxFrameUniforms frame)
        {
            for (int i = 0; i < bindings.Count; i++)
            {
                if (!Apply(block, emitter, bindings[i], frame))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Writes this binding into the block, reading emitter-level channels.
        /// Returns false when a bound dynamic texture channel is null.
        /// </summary>
        internal static bool Apply(MaterialPropertyBlock block, VfxEmitter emitter, in VfxUniformBinding binding,
            VfxFrameUniforms frame)
        {
            if (binding.TextureChannel >= 0)
            {
                Texture dynamicTex = emitter.TextureChannel(binding.TextureChannel);
                if (dynamicTex == null)
                {
                    return false;
                }
                block.SetTexture(binding.Uniform, dynamicTex);
                return true;
            }

            if (binding.Texture != null)
            {
                block.SetTexture(binding.Uniform, binding.Texture);
                return true;
            }

            if (binding.Frame > 0)
            {
                switch (binding.Frame)
                {
                    case Time:
                        block.SetFloat(binding.Uniform, frame.Time);
                        return true;
                    default:
                        block.SetVector(binding.Uniform, frame.ScreenPerCell);
                        return true;
                }
            }

            if (binding.VecChannel >= 0)
            {
                block.SetVector(binding.Uniform, emitter.VectorChannel(binding.VecChannel));
                return true;
            }

            if (binding.Channel < 0)
            {
                if (binding.Component < 0)
                {
                    block.SetFloat(binding.Uniform, binding.Constant.x);
                }
                else
                {
                    block.SetVector(binding.Uniform, binding.Constant);
                }
                return true;
            }

            float value = emitter.EmitterChannel(binding.Channel);
            if (binding.Component < 0)
            {
                block.SetFloat(binding.Uniform, value);
                return true;
            }

            Vector4 vector = binding.Constant;
            switch (binding.Component)
            {
                case 0: vector.x = value; break;
                case 1: vector.y = value; break;
                case 2: vector.z = value; break;
                default: vector.w = value; break;
            }
            block.SetVector(binding.Uniform, vector);
            return true;
        }
    }
}
