#version 450
layout(location=0) in vec4 vColor;
layout(location=1) in vec2 vUv;
layout(location=0) out vec4 outColor;
layout(set=2,binding=0) uniform MaterialUniforms {
    vec4 _Core; // @color @default = vec4(0.97,0.9,1.0,1.0)
    vec4 _Flame; // @color @default = vec4(0.58,0.16,1.0,1.0)
    vec4 _Shadow; // @color @default = vec4(0.16,0.035,0.28,1.0)
    vec4 _BloomTint; // @color @default = vec4(1.0,1.0,1.0,1.0)
    float _BloomIntensity; // @default = 1.0
    float _Time; // @default = 0.0
    vec4 _State; // @default = vec4(0.0,0.0,0.0,0.0)
} u;
float hash(vec2 p) { p=fract(p*vec2(123.34,345.45)); p+=dot(p,p+34.345); return fract(p.x*p.y); }
float noise(vec2 p) {
    vec2 i=floor(p),f=fract(p); f=f*f*(3.0-2.0*f);
    return mix(mix(hash(i),hash(i+vec2(1,0)),f.x),mix(hash(i+vec2(0,1)),hash(i+vec2(1)),f.x),f.y);
}
void main() {
    vec4 vState=u._State;
    float mode=vState.x, seed=vState.z, t=u._Time;
    if(mode==0.0) seed=mod(seed+round(vColor.r),997.0);
    if(mode==4.0 && vColor.r>0.5) mode=6.0;
    vec2 p=vUv*2.0-1.0;
    float alpha=0.0, hot=0.0, radiance=1.0;
    vec3 color=u._Flame.rgb;
    if(mode>4.5 && mode<5.5) {
        float r=length(p);
        alpha=(1.0-smoothstep(0.12,1.0,r))*vColor.a;
        outColor=vec4(vec3(0.027,0.009,0.058)*alpha,alpha);
        return;
    }
    if(mode>3.5 && mode<4.5) {
        float age=vState.y;
        float across=vUv.y;
        float stream=vUv.x*26.0-t*15.0;
        float grain=noise(vec2(stream,across*9.0+seed));
        float threads=noise(vec2(stream*.55,across*48.0+grain*1.7+seed));
        float breakUp=noise(vec2(stream*1.45,across*17.0));
        float outer=0.64+0.30*grain-0.26*age;
        float membrane=(1.0-smoothstep(outer-0.13,outer+0.04,across))*smoothstep(0.0,0.11,across);
        float tear=smoothstep(across*0.61+age*0.24-0.27,across*0.61+age*0.24+0.06,breakUp);
        float edge=across-(0.087+0.018*(grain-0.5));
        float aa=clamp(fwidth(across),0.008,0.08);
        float razor=1.0-smoothstep(0.018,0.039+aa,abs(edge));
        float violet=exp(-abs(edge)*9.0);
        float front=exp(-max(0.0,vState.w-vUv.x)*11.0);
        vec3 sheet=mix(u._Shadow.rgb,u._Flame.rgb,0.32+0.68*threads);
        vec3 rim=mix(vec3(0.71,0.54,1.0),u._Core.rgb,0.48+0.48*front);
        color=mix(sheet,u._Flame.rgb,violet*0.85);
        color=mix(color,rim,razor);
        alpha=max(razor*(0.94-age*0.48),max(violet*0.48,membrane*tear*(0.53+0.36*threads)));
        alpha*=smoothstep(0.0,0.06,across);
        radiance=0.92+violet*0.6+razor*(0.55+front*0.65);
    } else if(mode>6.5 && mode<7.5) {
        float lit=1.0-smoothstep(0.0,12.0,vState.y);
        float seam=p.y-0.055*(noise(vec2(p.x*12.0,seed))-0.5);
        float tip=1.0-smoothstep(0.32,1.0,abs(p.x));
        float pinch=exp(-abs(p.x)*7.0);
        float core=exp(-abs(seam)*mix(15.0,6.0,pinch))*tip;
        float fringe=exp(-abs(seam)*3.5)*tip;
        float spark=exp(-abs(p.x)*28.0-abs(p.y)*2.8)*(1.0-smoothstep(0.0,4.0,vState.y));
        alpha=max(core,max(fringe*0.35,spark));
        color=mix(u._Flame.rgb,u._Core.rgb,clamp(core*0.7+spark,0.0,1.0));
        radiance=0.76+lit*(core*1.2+spark*1.3);
    } else if(mode>7.5) {
        float radius=length(p);
        float angle=atan(p.y,p.x);
        float breaks=noise(vec2(p*9.0+seed));
        float front=0.87+0.028*sin(angle*9.0)+0.02*sin(angle*16.0+seed);
        float ridge=exp(-abs(radius-front)*49.0);
        float falloff=exp(-abs(radius-front)*12.0)*(1.0-smoothstep(front,0.99,radius));
        alpha=(ridge*0.56+falloff*0.25)*smoothstep(0.18,0.58,breaks);
        color=mix(u._Shadow.rgb,u._Flame.rgb,0.53+0.30*ridge);
    } else if(mode<1.5 || mode>5.5) {
        float fine=noise(vec2(vUv.x*32.0-t*17.0+seed,p.y*5.0+t*2.5));
        float flow=noise(vec2(vUv.x*13.0-t*10.0,p.y*3.0+seed));
        bool wake=mode>5.5;
        float edge=-0.50;
        float distance=abs(p.y-edge);
        float aa=max(fwidth(p.y),0.012);
        float core=1.0-smoothstep(0.065,0.12+aa,distance);
        float sheath=1.0-smoothstep(0.10,0.50,distance);
        float tongue=(1.0-smoothstep(0.25+flow*0.50,0.35+flow*0.65,p.y-edge))
            *smoothstep(edge-0.15,edge+0.06,p.y)*(0.38+fine*0.55);
        float ends=smoothstep(0.0,0.035,vUv.x)*(1.0-smoothstep(0.94,1.0,vUv.x));
        if(mode>0.5 && mode<1.5) {
            core=exp(-p.y*p.y*36.0); sheath=exp(-p.y*p.y*9.0); tongue=0.0;
        }
        if(wake) {
            alpha=tongue*(0.5+flow*0.5)*ends;
            hot=fine*0.25;
        } else {
            alpha=max(core,max(sheath*0.86,tongue*0.85))*ends;
            hot=clamp(core+sheath*0.32,0.0,1.0);
            radiance=1.1+core*1.25;
        }
        float erosion=smoothstep(vState.y*0.5-0.15,vState.y*0.5+0.10,flow+core);
        alpha*=erosion;
        color=mix(u._Shadow.rgb,u._Flame.rgb,smoothstep(0.0,0.35,hot)+0.2);
        color=mix(color,u._Core.rgb,smoothstep(0.35,0.9,hot));
    } else if(mode<2.5) {
        float radius=length(p), a=atan(p.y,p.x);
        float ring=1.0-smoothstep(0.012,0.030,abs(radius-0.82));
        float breaks=smoothstep(-0.65,-0.25,sin(a*4.0+seed));
        float ticks=pow(max(0.0,cos(a*24.0+seed)),28.0)
            *smoothstep(0.64,0.69,radius)*(1.0-smoothstep(0.80,0.83,radius));
        alpha=ring*breaks+ticks*0.6;
        hot=ring*0.45; color=mix(u._Flame.rgb,u._Core.rgb,hot);
    } else {
        float diamond=abs(p.x)*1.35+abs(p.y)*0.70;
        alpha=1.0-smoothstep(0.16,0.72,diamond);
        hot=1.0-smoothstep(0.08,0.37,diamond);
        color=mix(u._Flame.rgb,u._Core.rgb,hot); radiance=1.0+hot*1.2;
    }
    alpha=clamp(alpha*vColor.a,0.0,1.0);
    if(alpha<0.003) discard;
    outColor=vec4(color*radiance*u._BloomTint.rgb*u._BloomIntensity*alpha,alpha);
}
