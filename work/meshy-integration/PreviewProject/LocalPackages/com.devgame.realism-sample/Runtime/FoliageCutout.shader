Shader "DevGame/RealismSample/FoliageCutout" {
 Properties {
  _Color("Tint",Color)=(1,1,1,1) _MainTex("Colour and coverage",2D)="white"{}
  _BumpMap("Normal",2D)="bump"{} _BumpScale("Normal strength",Float)=1
  _MetallicGlossMap("Metal and smoothness",2D)="black"{} _Metallic("Metallic",Range(0,1))=0
  _Glossiness("Smoothness",Range(0,1))=.2 _GlossMapScale("Smoothness scale",Range(0,1))=1
  _OcclusionMap("Occlusion",2D)="white"{} _OcclusionStrength("Occlusion strength",Range(0,1))=.8
  _Cutoff("Coverage threshold",Range(0,1))=.38 _Mode("Mode",Float)=1
 }
 SubShader {
  Tags {"Queue"="AlphaTest" "RenderType"="TransparentCutout" "IgnoreProjector"="True"}
  Cull Back AlphaToMask On
  CGPROGRAM
  #pragma target 3.0
  #pragma surface surf Standard fullforwardshadows alphatest:_Cutoff addshadow
  #include "UnityStandardUtils.cginc"
  sampler2D _MainTex,_BumpMap,_MetallicGlossMap,_OcclusionMap;
  float4 _Color;float _BumpScale,_GlossMapScale,_OcclusionStrength;
  struct Input {float2 uv_MainTex;};
  void surf(Input i,inout SurfaceOutputStandard o){float4 c=tex2D(_MainTex,i.uv_MainTex)*_Color;o.Albedo=c.rgb;o.Alpha=c.a;o.Normal=UnpackScaleNormal(tex2D(_BumpMap,i.uv_MainTex),_BumpScale);float4 mask=tex2D(_MetallicGlossMap,i.uv_MainTex);o.Metallic=mask.r;o.Smoothness=mask.a*_GlossMapScale;o.Occlusion=lerp(1,tex2D(_OcclusionMap,i.uv_MainTex).g,_OcclusionStrength);}
  ENDCG
 } Fallback "Transparent/Cutout/Diffuse"
}
