#version 450
layout(location=0) in vec2 vUv;
layout(location=1) in vec4 vColor;
layout(location=2) flat in vec4 vState;
layout(location=0) out vec4 outColor;
layout(set=2,binding=0) uniform MaterialUniforms {
    vec4 _Core; // @color @default = vec4(0.97,0.9,1.0,1.0)
    vec4 _Flame; // @color @default = vec4(0.58,0.16,1.0,1.0)
    vec4 _Shadow; // @color @default = vec4(0.16,0.035,0.28,1.0)
    vec4 _BloomTint; // @color @default = vec4(1.0,1.0,1.0,1.0)
    float _BloomIntensity; // @default = 1.0
    float _Time; // @default = 0.0
} u;
float hash(vec2 p) { p=fract(p*vec2(123.34,345.45)); p+=dot(p,p+34.345); return fract(p.x*p.y); }
void main() {
    float age=vState.x, charge=vState.y, cutAngle=vState.z, part=vState.w;
    float seed=17.0+cutAngle*13.0;
    vec2 p=vUv-0.5;
    vec2 cutAxis=vec2(sin(cutAngle),cos(cutAngle));
    float along=dot(p,cutAxis);
    float diagonal=dot(p,vec2(cutAxis.y,-cutAxis.x));
    float aa=max(max(fwidth(p.x),fwidth(p.y)),0.0012);
    float gap=age>=0.0?0.003+clamp(age/8.0,0.0,1.0)*0.009:0.0;
    if(age>=0.0 && abs(diagonal)<gap) discard;
    if(abs(part)==1.0 && diagonal*part<gap) discard;

    float y=abs(p.y), x=abs(p.x);
    float bowl=.029+.270*(1.0-cos(clamp(y/.315,0.0,1.0)*1.570796));
    float clip=1.0-smoothstep(.31,.32,y);
    float glass=(1.0-smoothstep(.002,.005+aa,abs(x-bowl)))*clip;
    float inner=(1.0-smoothstep(.002,.005+aa,abs(x-bowl+.014)))*clip*.32;
    float capY=.327+.035*pow(clamp(x/.31,0.0,1.0),2.0);
    float cap=abs(y-capY);
    float capInner=abs(y-capY-.019);
    float capLimit=1.0-smoothstep(.29,.325,x);
    float frame=max(1.0-smoothstep(.004,.009+aa,cap),.40*(1.0-smoothstep(.002,.005+aa,capInner)))*capLimit;
    float inside=(1.0-smoothstep(bowl-.008,bowl+.004,x))*clip;
    float liquid=.07*inside;
    float upperLevel=mix(.25,.095,charge)+sin(p.x*21.0+u._Time*4.0)*.009;
    float topSand=inside*smoothstep(.012,.035,p.y)*(1.0-smoothstep(upperLevel-.007,upperLevel+.007,p.y));
    float bottomLevel=-.28+pow(max(0.0,1.0-x/.24),1.6)*(.09+charge*.08)
        +sin(p.x*23.0-u._Time*5.0)*.005;
    float bottomSand=inside*smoothstep(-.31,-.29,p.y)*(1.0-smoothstep(bottomLevel-.007,bottomLevel+.007,p.y));
    float streamX=p.x-sin(p.y*30.0+u._Time*7.0)*.003;
    float falling=(1.0-smoothstep(.002,.007,abs(streamX)))*smoothstep(-.23,-.20,p.y)*(1.0-smoothstep(.03,.05,p.y));
    float grains=.65+.35*sin(p.y*180.0+u._Time*22.0);
    vec2 sandUv=vUv*150.0+vec2(sin(p.y*19.0+u._Time*3.0)*1.8,u._Time*9.0);
    float sand=max(topSand,bottomSand)*(.38+.62*hash(floor(sandUv)+seed));
    sand=max(sand,falling*grains);
    float edge=max(glass,max(inner,frame));
    float cutLight=age>=0.0?exp(-abs(abs(diagonal)-gap)*135.0)*(1.0-smoothstep(3.0,11.0,age)):0.0;
    float crackDistance=abs(diagonal);
    float branch=abs(abs(along+.016*sin(diagonal*37.0))-(.045+crackDistance*.54));
    float cracks=(1.0-smoothstep(.001,.006+aa,branch))*inside
        *smoothstep(0.0,2.0,age)*(1.0-smoothstep(7.0,20.0,age))
        *(1.0-smoothstep(age*.022,age*.022+.04,crackDistance));
    float gleam=pow(max(0.0,sin(p.y*14.0-p.x*9.0+u._Time*3.5)),12.0);
    vec3 color=u._Shadow.rgb*liquid+u._Flame.rgb*(sand*.95+edge*.85)
        +u._Core.rgb*(edge*(.12+gleam*.7)+falling*.25+cutLight*1.5+cracks*.5);
    float alpha=max(edge*.88,max(sand*.70,liquid));
    alpha=max(alpha,max(cutLight*max(inside,edge),cracks*.7));
    float erosion=clamp((age-16.0)/32.0,0.0,1.0);
    float n=hash(floor(vUv*86.0)+seed);
    float keep=age<16.0?1.0:smoothstep(erosion-.07,erosion+.07,n)*(1.0-smoothstep(.85,1.0,erosion));
    float burn=age<16.0?0.0:1.0-smoothstep(.02,.12,abs(n-erosion));
    color+=mix(u._Flame.rgb,u._Core.rgb,.35)*burn*alpha*.55;
    alpha*=keep*vColor.a;
    if(alpha<.003) discard;
    color/=max(.35,max(edge,max(sand,liquid)));
    outColor=vec4(color*u._BloomTint.rgb*u._BloomIntensity*alpha,alpha);
}
