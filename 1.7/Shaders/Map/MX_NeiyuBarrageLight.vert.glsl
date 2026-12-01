#version 450

layout(location = 0) in vec3 inPosition; // @vertex Position required
layout(location = 3) in vec4 inUv0; // @vertex TexCoord0 optional @default = vec4(0.0)
layout(set = 0, binding = 0) uniform VertexUniforms { mat4 ViewProj; } uVertex;
layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _QuadSize;
    vec4 _BloomTint;
    float _BloomIntensity;
} u;
layout(set = 2, binding = 3) readonly buffer _InstanceData
{
    vec4 data[];
} instances;

layout(location = 0) out vec2 vLocal;
layout(location = 1) flat out vec4 vTint;
layout(location = 2) flat out int vShape;

// SpriteRenderer supplies the center and half width, then altitude, heading and shape, then RGBA.
const int INSTANCE_STRIDE = 3;

void main()
{
    int index = gl_InstanceIndex * INSTANCE_STRIDE;
    vec4 bounds = instances.data[index];
    vec4 pose = instances.data[index + 1];
    float angle = radians(pose.y);
    float s = sin(angle);
    float c = cos(angle);
    vLocal = inUv0.xy * 2.0 - 1.0;
    vec2 offset = vLocal * vec2(1.0, u._QuadSize.z) * bounds.z;
    vec2 world = bounds.xy + mat2(c, -s, s, c) * offset;
    gl_Position = uVertex.ViewProj * vec4(world.x, pose.x, world.y, 1.0);
    vTint = instances.data[index + 2];
    vShape = int(pose.w);
}
