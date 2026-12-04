#version 450

// On-pawn foot water halo / wet splash ripple ring for Qinghe's SpringFlow & LotusRain hediffs.
// Pure analytical polar/radial math (zero float sin-hash) so Slang Maximal optimization has 0 artifacts.
layout(location = 0) in vec4 vColor;
layout(location = 1) in vec2 vUv;

layout(location = 0) out vec4 outColor;

layout(set = 2, binding = 0) uniform MaterialUniforms
{
    vec4 _Color;          // @color @default = vec4(0.55, 0.98, 0.88, 1.0)
    vec4 _AccentColor;    // @color @default = vec4(1.00, 0.72, 0.88, 1.0)
    // x = ageSeconds, y = strength/visibility (0..1), z = seedPhase, w = mode (0 = SpringFlow, 1 = RainDrenched)
    vec4 _State;          // @default = vec4(0.0, 1.0, 0.0, 0.0)
    vec4 _BloomTint;      // @color @default = vec4(1.0, 1.0, 1.0, 1.0)
    float _BloomIntensity; // @default = 1.0
} u;

void main()
{
    float strength = u._State.y * vColor.a * u._Color.a;
    if (strength <= 0.002)
    {
        discard;
    }

    float t = u._State.x;
    float seed = u._State.z * 6.2831853;
    float mode = u._State.w;

    // Centered quad coords in [-1, 1] on a 4:3 taller quad, shifted southward so the ring sits cleanly beneath feet/hem.
    vec2 p = vUv * 2.0 - 1.0;
    vec2 ep = vec2(p.x, (p.y + 0.42) * 1.80);
    float r = length(ep);
    float ang = atan(ep.y, ep.x);

    if (mode < 0.5)
    {
        // Mode 0: SpringFlow blessing blossom — plump 5-petal sakura/lotus silhouette with crisp clefts,
        // subtle petal-tip dimples, soft translucent petal fill, and gentle outward blossom ripples.
        float theta = ang - t * 0.48 + seed;
        float c25 = abs(cos(2.5 * theta));
        float petalBody = pow(c25, 0.62);
        float tipNotch = pow(c25, 18.0) * 0.055;
        float petalMod = 0.78 + 0.24 * petalBody - tipNotch;
        float breath = 0.975 + 0.025 * sin(t * 1.30 + seed);
        float rMod = r / (petalMod * breath);
        float rCirc = r / breath;

        // Petal rim thickens gracefully across each rounded lobe and stays delicate in the clefts.
        float lobeWeight = 0.55 + 0.45 * petalBody;
        float mainRing = exp(-pow((rMod - 0.66) / 0.036, 2.0)) * lobeWeight;
        // Soft translucent petal-body wash emphasizing the 5 distinct petals rather than a flat disk.
        float petalFill = smoothstep(0.18, 0.52, rMod) * (1.0 - smoothstep(0.62, 0.70, rMod))
            * (0.25 + 0.75 * petalBody) * 0.22;
        float innerGlow = (1.0 - smoothstep(0.0, 0.48, rMod)) * 0.11;

        float c1 = fract(t * 0.23 + u._State.z);
        float r1 = mix(0.50, 0.95, c1);
        float rMod1 = mix(rMod, rCirc, c1 * 0.42);
        float rip1 = exp(-pow((rMod1 - r1) / 0.026, 2.0)) * (1.0 - c1) * smoothstep(0.0, 0.14, c1);

        float c2 = fract(t * 0.23 + u._State.z + 0.5);
        float r2 = mix(0.50, 0.95, c2);
        float rMod2 = mix(rMod, rCirc, c2 * 0.42);
        float rip2 = exp(-pow((rMod2 - r2) / 0.026, 2.0)) * (1.0 - c2) * smoothstep(0.0, 0.14, c2);

        float glints = mainRing * pow(c25, 4.0) * 0.42;

        float total = mainRing * 0.46 + petalFill + innerGlow + (rip1 + rip2) * 0.30;
        float outMask = smoothstep(1.0, 0.85, r);
        float alpha = clamp((total + glints * 0.34) * outMask * strength, 0.0, 1.0);
        if (alpha < 0.004)
        {
            discard;
        }

        float lightMix = clamp(pow(c25, 3.0) * 0.52 + (rip1 + rip2) * 0.30, 0.0, 1.0);
        vec3 col = mix(u._Color.rgb, u._AccentColor.rgb, lightMix);
        col = mix(col, vec3(1.0, 0.96, 0.98), clamp(glints * 0.38 + mainRing * 0.12, 0.0, 1.0));
        col *= u._BloomTint.rgb * u._BloomIntensity;
        outColor = vec4(col * alpha, alpha);
    }
    else
    {
        // Mode 1: LotusRain drenched — restrained toxic-emerald wet ring + calm staggered drop ripples.
        float puddleEdge = 1.0 + 0.045 * sin(3.0 * ang + t * 0.55 + seed) + 0.025 * cos(5.0 * ang - t * 0.42);
        float rP = r / puddleEdge;

        float basePuddle = (1.0 - smoothstep(0.24, 0.72, rP)) * 0.20;
        float puddleRim = exp(-pow((rP - 0.66) / 0.038, 2.0)) * 0.38;

        float ripples = 0.0;
        for (int i = 0; i < 3; i++)
        {
            float fi = float(i);
            float cyc = fract(t * (0.42 + fi * 0.08) + u._State.z + fi * 0.37);
            float ox = cos(seed + fi * 2.15) * 0.32;
            float oy = sin(seed + fi * 2.15) * 0.18;
            float dr = length(ep - vec2(ox, oy));
            float rr = mix(0.05, 0.48, cyc);
            float fade = (1.0 - cyc) * (1.0 - cyc);
            float ring = exp(-pow((dr - rr) / max(0.022, rr * 0.12), 2.0)) * fade;
            float pop = exp(-pow(dr / 0.052, 2.0)) * max(0.0, 1.0 - cyc * 5.0) * 0.58;
            ripples += (ring * 0.68 + pop);
        }

        float outMask = smoothstep(1.0, 0.84, r);
        float energy = (basePuddle + puddleRim + ripples) * outMask;
        float alpha = clamp(energy * strength, 0.0, 1.0);
        if (alpha < 0.004)
        {
            discard;
        }

        vec3 col = mix(u._Color.rgb, u._AccentColor.rgb, clamp(ripples * 0.82 + puddleRim * 0.35, 0.0, 1.0));
        col *= u._BloomTint.rgb * u._BloomIntensity;
        outColor = vec4(col * alpha, alpha);
    }
}
