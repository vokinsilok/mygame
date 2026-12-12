Shader "DevGame/S4/VehiclePartsRemains"
{
 Properties {
  _Color ("Tint", Color) = (1,1,1,1) _MainTex ("Albedo", 2D) = "white" {}
  _BumpMap ("Normal", 2D) = "bump" {} _BumpScale ("Normal scale", Float) = 1
  _MetallicGlossMap ("Metallic Smoothness", 2D) = "white" {} _Metallic ("Metallic", Range(0,1)) = 0
  _Glossiness ("Smoothness", Range(0,1)) = .5 _GlossMapScale ("Map smoothness", Range(0,1)) = 1
  _OcclusionMap ("Occlusion", 2D) = "white" {} _OcclusionStrength ("Occlusion strength", Range(0,1)) = 1
  _EmissionMap ("Emission", 2D) = "white" {} _EmissionColor ("Emission color", Color) = (0,0,0,0)
  _Cutoff ("Alpha cutoff", Range(0,1)) = .5
  _S4PartDamage ("Committed damage", Range(0,1)) = 0 _S4PartDestroyed ("Destroyed", Float) = 0
  _S4PartBody ("Body remains", Float) = 0 _S4PartSeed ("Slot seed", Float) = 0
 }
 SubShader {
  Tags { "RenderType"="Opaque" } LOD 250
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
  #pragma target 3.0
  #pragma multi_compile_local __ _NORMALMAP
  #pragma multi_compile_local __ _METALLICGLOSSMAP
  #pragma multi_compile_local __ _ALPHATEST_ON
  #pragma multi_compile_local __ _EMISSION
  #include "UnityStandardUtils.cginc"
  sampler2D _MainTex,_BumpMap,_MetallicGlossMap,_OcclusionMap,_EmissionMap;
  fixed4 _Color,_EmissionColor;half _BumpScale,_Metallic,_Glossiness,_GlossMapScale,_OcclusionStrength,_Cutoff;
  half _S4PartDamage,_S4PartDestroyed,_S4PartBody,_S4PartSeed;
  struct Input { float2 uv_MainTex;float2 uv_BumpMap;float3 localPosition; };
  void vert(inout appdata_full v,out Input o){UNITY_INITIALIZE_OUTPUT(Input,o);o.localPosition=v.vertex.xyz;}
  void surf(Input i,inout SurfaceOutputStandard o)
  {
   fixed4 albedo=tex2D(_MainTex,i.uv_MainTex)*_Color;
   #if defined(_ALPHATEST_ON)
   clip(albedo.a-_Cutoff);
   #endif
   float hash=frac(sin(dot(floor(i.localPosition*9+_S4PartSeed),float3(12.9898,78.233,37.719)))*43758.5453);
   if(_S4PartDestroyed>.5)clip(hash-lerp(.42,.18,saturate(_S4PartBody)));
   half damage=saturate(_S4PartDamage);o.Albedo=albedo.rgb*lerp(1,.12,damage)+float3(.08,.025,.008)*damage*(.5+hash*.5);
   #if defined(_NORMALMAP)
   o.Normal=UnpackScaleNormal(tex2D(_BumpMap,i.uv_BumpMap),_BumpScale);
   #endif
   #if defined(_METALLICGLOSSMAP)
   half4 metal=tex2D(_MetallicGlossMap,i.uv_MainTex);o.Metallic=metal.r*(1-.6*damage);o.Smoothness=metal.a*_GlossMapScale*(1-.9*damage);
   #else
   o.Metallic=_Metallic*(1-.6*damage);o.Smoothness=_Glossiness*(1-.9*damage);
   #endif
   o.Occlusion=lerp(1,tex2D(_OcclusionMap,i.uv_MainTex).g,_OcclusionStrength);
   #if defined(_EMISSION)
   o.Emission=tex2D(_EmissionMap,i.uv_MainTex).rgb*_EmissionColor.rgb*(1-damage);
   #endif
   o.Alpha=1;
  }
  ENDCG
 }
 FallBack "Standard"
}
