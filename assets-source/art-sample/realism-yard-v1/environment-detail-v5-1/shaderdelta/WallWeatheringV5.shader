Shader "DevGame/RealismSample/WallWeatheringV5" {
 Properties {
  _Color("Tint",Color)=(1,1,1,1) _MainTex("Worn plaster",2D)="white"{} _BumpMap("Worn normal",2D)="bump"{}
  _MetallicGlossMap("Worn surface",2D)="black"{} _OcclusionMap("Worn occlusion",2D)="white"{}
  _CleanTex("Intact plaster",2D)="white"{} _CleanNormal("Intact normal",2D)="bump"{} _CleanMask("Intact surface",2D)="black"{} _CleanAO("Intact occlusion",2D)="white"{}
  _WeatheringColor("Photo-derived large-scale colour / sRGB",2D)="white"{}
  _WeatheringMask("R wear G damp B dirt A runoff / Linear",2D)="black"{}
  _WeatheringMean("Photo colour mean Linear",Vector)=(.22,.21,.21,1)
  _WeatheringEnabled("UV3 atlas bound",Range(0,1))=0
  _BumpScale("Normal strength",Float)=.58 _GlossMapScale("Smoothness",Float)=1 _OcclusionStrength("Occlusion",Float)=.8
  _Metallic("Metal compatibility",Float)=0 _Glossiness("Smoothness fallback compatibility",Float)=.15
  _WearBaseY("Foundation world height fallback",Float)=0
 }
 SubShader { Tags {"RenderType"="Opaque"}
 CGPROGRAM
 #pragma surface surf Standard vertex:vert fullforwardshadows addshadow
 #pragma target 3.0
 #include "UnityStandardUtils.cginc"
 sampler2D _MainTex,_BumpMap,_MetallicGlossMap,_OcclusionMap,_CleanTex,_CleanNormal,_CleanMask,_CleanAO;
 sampler2D _WeatheringColor,_WeatheringMask;
 float4 _Color,_WeatheringMean;
 float _BumpScale,_GlossMapScale,_OcclusionStrength,_WearBaseY,_WeatheringEnabled;
 float4 _MainTex_ST;
 struct Input {float2 tileUV;float2 weatherUV;float3 worldPos;};
 void vert(inout appdata_full v,out Input o){
  UNITY_INITIALIZE_OUTPUT(Input,o);
  o.tileUV=v.texcoord.xy*_MainTex_ST.xy+_MainTex_ST.zw;
  // texcoord2 = Unity UV3 / Mesh.SetUVs(2), deliberately separate from
  // the lightmap's UV2. It is baked before moving the complete yard.
  o.weatherUV=v.texcoord2.xy;
 }
 void surf(Input i,inout SurfaceOutputStandard o){
  float2 uv=i.tileUV;
  float4 data=tex2D(_WeatheringMask,saturate(i.weatherUV));
  float valid=step(0,min(i.weatherUV.x,i.weatherUV.y))*step(max(i.weatherUV.x,i.weatherUV.y),1);
  float enabled=saturate(_WeatheringEnabled)*valid;
  float fallback=.035+.92*(1-smoothstep(.28,1.0,i.worldPos.y-_WearBaseY));
  float wear=lerp(fallback,lerp(.025,max(.12,data.r),valid),saturate(_WeatheringEnabled));
  float damp=data.g*enabled,dirt=saturate(data.b*1.6)*enabled,runoff=saturate(data.a*1.6)*enabled;
  float3 clean=tex2D(_CleanTex,uv*.9).rgb,worn=tex2D(_MainTex,uv).rgb;
  float3 photo=tex2D(_WeatheringColor,saturate(i.weatherUV)).rgb;
  float3 macro=clamp(photo/max(_WeatheringMean.rgb,float3(.01,.01,.01)),.84,1.13);
  float3 colour=lerp(clean,worn,wear)*lerp(float3(1,1,1),macro,enabled);
  colour*=lerp(float3(1,1,1),float3(.72,.70,.66),dirt);
  colour*=lerp(float3(1,1,1),float3(.77,.78,.76),max(damp,runoff*.55));
  o.Albedo=colour*_Color.rgb;
  o.Normal=normalize(lerp(UnpackScaleNormal(tex2D(_CleanNormal,uv*.9),.45),UnpackScaleNormal(tex2D(_BumpMap,uv),_BumpScale),wear));
  o.Metallic=0;
  float dry=lerp(tex2D(_CleanMask,uv*.9).a,tex2D(_MetallicGlossMap,uv).a,wear)*_GlossMapScale;
  o.Smoothness=max(dry,damp*.32);
  // Only measured PBR occlusion; the authored weathering field adds no AO.
  o.Occlusion=lerp(1,lerp(tex2D(_CleanAO,uv*.9).g,tex2D(_OcclusionMap,uv).g,wear),_OcclusionStrength);
  o.Alpha=1;
 }
 ENDCG
 } Fallback "Standard"
}
