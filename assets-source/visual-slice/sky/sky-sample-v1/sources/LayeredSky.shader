Shader "DevGame/SkySampleV1/LayeredSky"
{
 Properties { _Field("Собственная плотность",2D)="gray"{} }
 SubShader {
 Tags {"Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox"}
 Cull Off ZWrite Off
 Pass {
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #pragma target 3.0
 #include "UnityCG.cginc"
 sampler2D _Field;
 float3 _SunDirection,_MoonDirection,_Observer,_CelestialPole;
 float4 _LowerOffset,_UpperOffset;
 float _Weather,_Evolution,_CloudsEnabled,_StarRotation;
 struct app {float4 vertex:POSITION;};
 struct vary {float4 vertex:SV_POSITION;float3 direction:TEXCOORD0;};
 vary vert(app v){vary o;o.vertex=UnityObjectToClipPos(v.vertex);o.direction=v.vertex.xyz;return o;}
 float hash(float3 p){return frac(sin(dot(p,float3(127.1,311.7,74.7)))*43758.5453);}
 float density(float2 p,float threshold,float upper)
 {
  float2 warp=tex2D(_Field,p*.53+float2(.19,.37)).gb-.5;
  float n=tex2D(_Field,p+warp*.13).r;
  n=n*.79+tex2D(_Field,p*3.07+warp*.31+_Evolution*.0003).g*.21;
  n+=sin(p.x*3.1+_Evolution*.011)*.009;
  return smoothstep(threshold,threshold+.17,n);
 }
 float4 cloud(float3 d,float height,float scale,float2 offset,float upper,float day)
 {
  float distance=max(0,height-_Observer.y)/max(.025,d.y);
  float2 p=(_Observer.xz+d.xz*distance-offset)/scale;
  if(upper>.5)p=p*float2(.61,1.43)+float2(17.3,9.7);
  float threshold=lerp(.48,.395,_Weather)+upper*.048;
  float body=density(p,threshold,upper);
  float towardSun=density(p+normalize(_SunDirection.xz+float2(.001,.002))*.055,threshold,upper);
  float edge=saturate((towardSun-body)*3.5+.49-body*.2);
  float light=saturate(edge*.8+max(0,_SunDirection.y)*.35);
  float3 shadow=lerp(float3(.009,.013,.023),float3(.24,.29,.34),day);
  float3 lit=lerp(float3(.025,.032,.048),float3(.83,.82,.77),day);
  lit=lerp(lit,float3(.45,.49,.52)*day+float3(.008,.012,.018),_Weather*.5);
  float3 color=lerp(shadow,lit,light);
  float silver=pow(saturate(dot(d,_SunDirection)),24)*(1-body)*body;
  color+=silver*float3(1,.76,.45)*day*.38;
  float alpha=(1-exp(-body*lerp(3.8,6.2,_Weather)))*smoothstep(.012,.09,d.y)*(upper>.5?.38:1);
  alpha*=step(_Observer.y,height)*_CloudsEnabled;
  return float4(color,alpha);
 }
 float4 frag(vary i):SV_Target
 {
  float3 d=normalize(i.direction);float up=saturate(d.y);
  float day=smoothstep(-.10,.15,_SunDirection.y);
  float dusk=(1-smoothstep(.02,.35,abs(_SunDirection.y)))*smoothstep(-.2,0,_SunDirection.y);
  float facing=pow(saturate(dot(normalize(float3(d.x,.1,d.z)),normalize(float3(_SunDirection.x,.1,_SunDirection.z)))),5);
  float3 zenith=lerp(float3(.0015,.003,.009),float3(.075,.18,.32),day);
  float3 horizon=lerp(float3(.009,.013,.024),float3(.43,.53,.62),day);
  horizon+=float3(.31,.095,.025)*dusk*facing;
  zenith=lerp(zenith,lerp(float3(.004,.007,.013),float3(.20,.25,.30),day),_Weather*.62);
  horizon=lerp(horizon,lerp(float3(.01,.015,.023),float3(.38,.43,.47),day),_Weather*.58);
  float3 sky=lerp(horizon,zenith,pow(up,.38));
  float sunDot=dot(d,_SunDirection);
  sky+=float3(1,.76,.44)*pow(saturate(sunDot),80)*day*.12;
  sky+=smoothstep(cos(.0056),cos(.0042),sunDot)*float3(3.2,2.6,1.9)*smoothstep(-.04,.02,_SunDirection.y);
  float cs=cos(_StarRotation),sn=sin(_StarRotation);
  float3 axis=normalize(_CelestialPole);
  float3 starD=d*cs+cross(axis,d)*sn+axis*dot(axis,d)*(1-cs);
  // Синтетическое звёздное поле, не карта созвездий; оно не связано с UV облаков.
  float3 cell=floor(starD*260);float3 local=frac(starD*260)-.5;
  float stars=step(.997,hash(cell))*exp(-dot(local,local)*130)*(1-day)*smoothstep(.03,.3,up);
  sky+=stars*float3(.6,.7,.9);
  float moonDot=dot(d,_MoonDirection);float moonMask=smoothstep(cos(.0053),cos(.0045),moonDot);
  float3 bx=normalize(cross(float3(0,1,0),_MoonDirection));float3 by=cross(_MoonDirection,bx);
  float2 disk=float2(dot(d,bx),dot(d,by))/.0048;
  float3 normal=bx*disk.x+by*disk.y-_MoonDirection*sqrt(saturate(1-dot(disk,disk)));
  sky=lerp(sky,float3(.50,.53,.57)*max(0,dot(normal,_SunDirection))*(1-day*.7),moonMask);
  if(_CloudsEnabled>.5)
  {
  float4 upper=cloud(d,3800,17000,_UpperOffset.xy,1,day);
  sky=lerp(sky,upper.rgb,upper.a);
  float4 lower=cloud(d,1200,12000,_LowerOffset.xy,0,day);
  sky=lerp(sky,lower.rgb,lower.a);
  }
  sky=lerp(horizon*.7,sky,smoothstep(-.06,.015,d.y));
  return float4(max(0,sky),1);
 }
 ENDCG
 }
 }
}
