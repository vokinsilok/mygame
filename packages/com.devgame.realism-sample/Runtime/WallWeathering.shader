Shader "DevGame/RealismSample/WallWeathering" {
 Properties {
  _Color("Tint",Color)=(1,1,1,1) _MainTex("Worn plaster",2D)="white"{} _BumpMap("Worn normal",2D)="bump"{}
  _MetallicGlossMap("Worn surface",2D)="black"{} _OcclusionMap("Worn occlusion",2D)="white"{}
  _CleanTex("Intact plaster",2D)="white"{} _CleanNormal("Intact normal",2D)="bump"{} _CleanMask("Intact surface",2D)="black"{} _CleanAO("Intact occlusion",2D)="white"{}
  _BumpScale("Normal strength",Float)=.58 _GlossMapScale("Smoothness",Float)=1 _OcclusionStrength("Occlusion",Float)=.8
  _Metallic("Metal",Float)=0 _Glossiness("Smoothness fallback",Float)=.15 _WearBaseY("Foundation world height",Float)=0
 }
 SubShader {
  Tags {"RenderType"="Opaque"}
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows addshadow
  #pragma target 3.0
  #include "UnityStandardUtils.cginc"
  sampler2D _MainTex,_BumpMap,_MetallicGlossMap,_OcclusionMap,_CleanTex,_CleanNormal,_CleanMask,_CleanAO;
  float4 _Color;float _BumpScale,_GlossMapScale,_OcclusionStrength,_WearBaseY;
  struct Input {float2 uv_MainTex;float3 worldPos;};
  void surf(Input i,inout SurfaceOutputStandard o){
   float2 uv=i.uv_MainTex;float height=i.worldPos.y-_WearBaseY;
   // The damaged photo is exposed at the wet foundation. Upper wall retains
   // intact photographic plaster rather than repeating the same large holes.
   float wear=.035+.92*(1-smoothstep(.28,1.0,height));
   float4 a=tex2D(_CleanTex,uv*.9),b=tex2D(_MainTex,uv);
   o.Albedo=lerp(a.rgb,b.rgb,wear)*_Color.rgb;
   o.Normal=normalize(lerp(UnpackScaleNormal(tex2D(_CleanNormal,uv*.9),.4),UnpackScaleNormal(tex2D(_BumpMap,uv),_BumpScale),wear));
   o.Metallic=0;o.Smoothness=lerp(tex2D(_CleanMask,uv*.9).a,tex2D(_MetallicGlossMap,uv).a,wear)*_GlossMapScale;
   o.Occlusion=lerp(1,lerp(tex2D(_CleanAO,uv*.9).g,tex2D(_OcclusionMap,uv).g,wear),_OcclusionStrength);o.Alpha=1;
  }
  ENDCG
 } Fallback "Standard"
}
