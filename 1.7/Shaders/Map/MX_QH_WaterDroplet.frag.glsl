#version 450

// Procedural SpringFlow-grade crystal refractive water droplet:
// - Sleek organic tear/bead profile with live capillary ripple motion
// - Pure convex-lens refraction of _GrabDistortionBackground with subtle RGB dispersion (zero cartoon paint)
// - Sunlit focused internal caustic crescent, crisp curved Blinn-Phong sparkle, and delicate meniscus rim
layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;         // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    // rgb: translucent water tint along Fresnel rim & caustic; a: extra luminous glow weight (0 for clear, ~0.85 for toxic-emerald)
    vec4 _AccentColor;   // @color @default = vec4(0.68, 0.95, 0.96, 0.0)
    // rgb: bright sunlit highlight & caustic core color
    vec4 _CrestColor;    // @color @default = vec4(1.00, 0.97, 0.99, 1.0)
    // xy: screen UV per cell (y signed for the grab image's orientation)
    vec4 _DistortScale;  // @default = vec4(0.0, 0.0, 0.25, 0.05)
    float _Time;         // @default = 0.0
} u;

layout(set = 2, binding = 1) uniform sampler2D _MainTex; // @default = white
layout(set = 2, binding = 2) uniform sampler2D _GrabDistortionBackground;

void main()
{
    // Local quad coords in [-1, 1]; +y points along the droplet's travel direction via Sprite rotation.
    vec2 p = vUv * 2.0 - 1.0;

    // Derive exact rotated screen-space basis from local UVs so lighting and refraction stay
    // world-aligned regardless of droplet flight rotation (dFdx/dFdy are constant across a flat quad).
    vec2 dpx = dFdx(p);
    vec2 dpy = dFdy(p);
    float lenX = length(dpx);
    float lenY = length(dpy);
    vec2 uScreenX = lenX > 1e-6 ? dpx / lenX : vec2(1.0, 0.0);
    vec2 uScreenY = lenY > 1e-6 ? dpy / lenY : vec2(0.0, 1.0);

    // Subtle living surface wobble so drops feel fluid rather than rigid stickers.
    float t = u._Time;
    float wob = 0.032 * sin(p.y * 5.0 - t * 6.5);
    float taper = mix(0.24, 0.92, smoothstep(-0.92, 0.34, p.y));
    vec2 q = vec2((p.x + wob * (1.0 - abs(p.y))) / max(0.08, taper * 0.44), (p.y - 0.03) / 0.84);
    float d2 = dot(q, q);
    float d = sqrt(d2);

    float shape = 1.0 - smoothstep(0.84, 1.0, d);
    if (shape < 0.002)
    {
        discard;
    }

    // 3D convex liquid dome normal + subtle live capillary wave ripple on the surface.
    float nz = sqrt(max(0.04, 1.0 - min(d2, 0.99)));
    vec2 cap = vec2(
        0.13 * cos(p.x * 4.5 + p.y * 3.0 - t * 7.5),
        0.13 * sin(p.y * 5.5 - p.x * 2.5 - t * 8.2));
    vec3 nLocal = normalize(vec3(q.x * 0.85 + cap.x, q.y * 0.72 + cap.y, nz));

    // Map local normal XY into screen-space directions matching gl_FragCoord / grabUv.
    vec2 nScreen = vec2(dot(nLocal.xy, uScreenX), dot(nLocal.xy, uScreenY));
    // Ensure consistent top-left sun in visual screen space (account for grab Y sign via _DistortScale.y).
    float ySign = u._DistortScale.y < 0.0 ? -1.0 : 1.0;
    vec3 nWorld = normalize(vec3(nScreen.x, nScreen.y * ySign, nLocal.z));

    // Real convex-lens background refraction + subtle RGB chromatic dispersion.
    vec2 grabUv = gl_FragCoord.xy / vec2(textureSize(_GrabDistortionBackground, 0));
    vec2 dispCells = -nWorld.xy * 0.036;
    vec2 uvOff = dispCells * u._DistortScale.xy;
    vec3 refrG = texture(_GrabDistortionBackground, grabUv + uvOff).rgb;
    vec3 refrR = texture(_GrabDistortionBackground, grabUv + uvOff * 1.28).rgb;
    vec3 refrB = texture(_GrabDistortionBackground, grabUv + uvOff * 0.72).rgb;
    vec3 refr = vec3(refrR.r, refrG.g, refrB.b);

    float fresnel = pow(clamp(1.0 - nWorld.z, 0.0, 1.0), 1.85);
    float glowWeight = clamp(u._AccentColor.a, 0.0, 1.0);
    vec3 accCol = u._AccentColor.rgb * vColor.rgb * u._Color.rgb;
    vec3 crestCol = u._CrestColor.rgb;

    // Crystal-clear center with subtle colored shallow-water refraction along the thicker Fresnel rim.
    float rimTint = clamp(0.10 + 0.42 * fresnel + 0.16 * glowWeight * (0.35 + 0.65 * fresnel), 0.0, 0.68);
    vec3 col = refr * (1.05 * (1.0 - rimTint * 0.48)) + accCol * (rimTint * 0.56);

    // Consistent top-left RimWorld sunlight direction.
    vec3 L = normalize(vec3(-0.52, 0.64, 0.56));
    float ndotl = dot(nWorld, L);

    // Subtle optical meniscus contrast on outer grazing edge so drops stay legible even over bright white wings.
    float edgeBand = smoothstep(0.66, 0.96, d);
    float trough = edgeBand * (0.14 + 0.18 * clamp(-ndotl, 0.0, 1.0));
    col *= (1.0 - trough);

    // Internal focused caustic crescent on the bottom-right exit rim opposite the key light.
    float opp = clamp(-dot(nWorld.xy, L.xy), 0.0, 1.0);
    float caustic = pow(opp, 1.55) * smoothstep(0.24, 0.78, d) * (1.0 - smoothstep(0.84, 0.98, d));
    col += mix(crestCol, accCol, 0.62) * (caustic * (0.68 + 0.48 * glowWeight));

    // Crisp curved sunlit sparkle + delicate glossy Fresnel meniscus rim.
    vec3 H = normalize(L + vec3(0.0, 0.0, 1.0));
    float ndh = clamp(dot(nWorld, H), 0.0, 1.0);
    float sparkle = smoothstep(0.91, 0.982, ndh) * 0.92 + pow(ndh, 32.0) * 0.30;
    float meniscus = fresnel * (0.32 + 0.48 * smoothstep(-0.15, 0.75, ndotl));

    col += accCol * (meniscus * (0.50 + 0.45 * glowWeight)) + crestCol * (sparkle * 0.95);

    float a = clamp(shape * vColor.a * u._Color.a, 0.0, 1.0);
    outColor = vec4(max(col, vec3(0.0)), a);
}
