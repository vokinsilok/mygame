Shader "DevGame/S3/ApprovedGround" {
 Properties {
  _WaterCut("Existing S2 water bounds xMin/xMax/zMin/zMax", Vector)=(-10,0,28,39)
  _MainTex("Photographic detail",2D)="white"{} _BumpMap("Detail normal",2D)="bump"{}
  _MetallicGlossMap("Metal and smoothness",2D)="black"{} _OcclusionMap("Occlusion",2D)="white"{}
  _MacroTex("Large scale colour",2D)="white"{} _MacroMask("Large scale wetness",2D)="black"{}
  _MacroMean("Macro mean linear",Vector)=(.3,.3,.3,1) _TileMeters("Physical repeat metres",Float)=2.25
  _BumpScale("Normal strength",Float)=.7 _Color("Tint",Color)=(1,1,1,1)
  _Metallic("Metallic fallback",Range(0,1))=0 _Glossiness("Smoothness fallback",Range(0,1))=.3
  _GlossMapScale("Smoothness scale",Range(0,1))=1 _OcclusionStrength("Occlusion strength",Range(0,1))=.7
 }
 SubShader { Tags {"RenderType"="Opaque"} LOD 300
 CGPROGRAM
 #pragma surface surf Standard fullforwardshadows addshadow
 #pragma target 3.0
 #include "UnityStandardUtils.cginc"
 sampler2D _MainTex,_BumpMap,_MetallicGlossMap,_OcclusionMap,_MacroTex,_MacroMask;
 float4 _WaterCut;
 float4 _MacroMean,_Color; float _TileMeters,_BumpScale,_GlossMapScale,_OcclusionStrength;
 struct Input {float3 worldPos;float2 uv_MacroTex;};
 void surf(Input i,inout SurfaceOutputStandard o){
  if(i.worldPos.x>_WaterCut.x && i.worldPos.x<_WaterCut.y && i.worldPos.z>_WaterCut.z && i.worldPos.z<_WaterCut.w)clip(-1);
  float2 uv=i.worldPos.xz/max(.1,_TileMeters);
  float3 detail=tex2D(_MainTex,uv).rgb;float3 macro=tex2D(_MacroTex,i.uv_MacroTex).rgb;
  float3 variation=clamp(macro/max(_MacroMean.rgb,float3(.01,.01,.01)),.3,1.7);
  o.Albedo=detail*variation*_Color.rgb;
  o.Normal=UnpackScaleNormal(tex2D(_BumpMap,uv),_BumpScale);
  float4 mask=tex2D(_MetallicGlossMap,uv);o.Metallic=0;
  o.Smoothness=max(mask.a*_GlossMapScale,tex2D(_MacroMask,i.uv_MacroTex).a*.85);
  o.Occlusion=lerp(1,tex2D(_OcclusionMap,uv).g,_OcclusionStrength);o.Alpha=1;
 }
 ENDCG
 } Fallback "Standard"
}
