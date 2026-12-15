#version 450
layout(location=0) in vec4 vColor;
layout(location=1) in vec2 vUv;
layout(location=0) out vec4 outColor;
layout(set=2,binding=0) uniform MaterialUniforms {
    vec4 _Core; // @color @default = vec4(0.949,0.875,1.0,1.0)
    vec4 _Flame; // @color @default = vec4(0.518,0.235,0.855,1.0)
    vec4 _Shadow; // @color @default = vec4(0.286,0.125,0.502,1.0)
    vec4 _BloomTint; // @color @default = vec4(1.0,1.0,1.0,1.0)
    float _BloomIntensity; // @default = 1.0
    float _Time; // @default = 0.0
    float _Seed; // @default = 0.0
} u;
layout(set=2,binding=1) uniform sampler2D _MainTex;
float hash(vec2 p) { p=fract(p*vec2(123.34,345.45)); p+=dot(p,p+34.345); return fract(p.x*p.y); }
void main() {
    float remaining=vColor.r;
    float seed=mod(u._Seed+round(vColor.g*6.0),997.0);
    if(remaining<=0.001) discard;
    vec2 cell=floor(vUv*52.0);
    float noise=hash(cell+seed);
    float keep=remaining>=0.999?1.0:1.0-smoothstep(remaining-0.04,remaining+0.04,noise);
    float edge=remaining>=0.999?0.0:1.0-smoothstep(0.02,0.1,abs(noise-remaining));
    vec2 offset=vec2(sin(cell.y*1.7+u._Time*5.0),0.0)*(1.0-remaining)*0.009;
    vec4 tex=texture(_MainTex,vUv+offset);
    float outline=max(max(texture(_MainTex,vUv+vec2(.005,0)).a,texture(_MainTex,vUv-vec2(.005,0)).a),
        max(texture(_MainTex,vUv+vec2(0,.005)).a,texture(_MainTex,vUv-vec2(0,.005)).a));
    outline=max(0.0,outline-tex.a);
    vec3 color=mix(tex.rgb,u._Flame.rgb,.60)*1.25;
    color=mix(color,u._Core.rgb*1.8,clamp(edge*.65+outline,0.0,1.0));
    float alpha=max(tex.a,outline*.8)*keep*vColor.a;
    if(alpha<0.003) discard;
    outColor=vec4(color*alpha,alpha);
}
