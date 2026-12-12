Shader "DevGame/S5/Unified legacy ground"
{
 Properties
 {
  _MainTex("Earth base",2D)="white"{} _BumpMap("Earth normal",2D)="bump"{} _MetallicGlossMap("Earth surface",2D)="black"{} _OcclusionMap("Earth AO",2D)="white"{}
  _ForestBase("Forest base",2D)="white"{} _ForestNormal("Forest normal",2D)="bump"{} _ForestSurface("Forest surface",2D)="black"{} _ForestAO("Forest AO",2D)="white"{}
  _RockBase("Rock base",2D)="white"{} _RockNormal("Rock normal",2D)="bump"{} _RockSurface("Rock surface",2D)="black"{} _RockAO("Rock AO",2D)="white"{}
  _RoadBase("Road base",2D)="white"{} _RoadNormal("Road normal",2D)="bump"{} _RoadSurface("Road surface",2D)="black"{} _RoadAO("Road AO",2D)="white"{} _RoadTint("Road tint",Color)=(1,1,1,1)
  _TextureMeters("Texture meters",Float)=2 _ForestTint("Forest tint",Color)=(.67,.72,.57,1)
 }
 SubShader
 {
  Tags { "RenderType"="Opaque" } LOD 300
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows addshadow
  #pragma target 3.0
  #pragma multi_compile_instancing
  #include "UnityCG.cginc"




  // All PBR layers use the same repeating world-space sampler.
  UNITY_DECLARE_TEX2D(_MainTex);
  UNITY_DECLARE_TEX2D_NOSAMPLER(_BumpMap);
  UNITY_DECLARE_TEX2D_NOSAMPLER(_MetallicGlossMap);
  UNITY_DECLARE_TEX2D_NOSAMPLER(_OcclusionMap);
  UNITY_DECLARE_TEX2D_NOSAMPLER(_ForestBase);
  UNITY_DECLARE_TEX2D_NOSAMPLER(_ForestNormal);
  UNITY_DECLARE_TEX2D_NOSAMPLER(_ForestSurface);
  UNITY_DECLARE_TEX2D_NOSAMPLER(_ForestAO);
  UNITY_DECLARE_TEX2D_NOSAMPLER(_RockBase);
  UNITY_DECLARE_TEX2D_NOSAMPLER(_RockNormal);
  UNITY_DECLARE_TEX2D_NOSAMPLER(_RockSurface);
  UNITY_DECLARE_TEX2D_NOSAMPLER(_RockAO);
  UNITY_DECLARE_TEX2D_NOSAMPLER(_RoadBase);
  UNITY_DECLARE_TEX2D_NOSAMPLER(_RoadNormal);
  UNITY_DECLARE_TEX2D_NOSAMPLER(_RoadSurface);
  UNITY_DECLARE_TEX2D_NOSAMPLER(_RoadAO);
  float _TextureMeters,_S4WeatherWetness,_S4WeatherSnow; fixed4 _ForestTint,_RoadTint;
  struct Input { float4 color:COLOR; float2 uv_MainTex; float3 worldPos; float3 worldNormal; INTERNAL_DATA };
  float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
  float noise(float2 p) { float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y); }
  void surf(Input IN,inout SurfaceOutputStandard o)
  {
   float3 normal=normalize(WorldNormalVector(IN,float3(0,0,1)));float2 uv=IN.worldPos.xz/max(.01,_TextureMeters);
   float rock=smoothstep(.13,.45,1-normal.y),forest=(1-rock)*smoothstep(.35,.65,noise(IN.worldPos.xz*.0016)*.75+noise(IN.worldPos.xz*.009)*.25);
   // Original physical surface; vertex masks only blend existing licensed PBR layers.
   float local=saturate(IN.color.a),road=(1-rock)*saturate(IN.color.g)*local;
   forest=(1-rock-road)*lerp(forest/max(.00001,1-rock),saturate(IN.color.r),local);
   float3 w=float3(1-rock-road-forest,forest,rock);
   fixed3 color=UNITY_SAMPLE_TEX2D(_MainTex,uv).rgb*w.x+UNITY_SAMPLE_TEX2D_SAMPLER(_ForestBase,_MainTex,uv).rgb*_ForestTint.rgb*w.y+UNITY_SAMPLE_TEX2D_SAMPLER(_RockBase,_MainTex,uv).rgb*w.z+UNITY_SAMPLE_TEX2D_SAMPLER(_RoadBase,_MainTex,uv).rgb*_RoadTint.rgb*road;
   fixed4 surface=UNITY_SAMPLE_TEX2D_SAMPLER(_MetallicGlossMap,_MainTex,uv)*w.x+UNITY_SAMPLE_TEX2D_SAMPLER(_ForestSurface,_MainTex,uv)*w.y+UNITY_SAMPLE_TEX2D_SAMPLER(_RockSurface,_MainTex,uv)*w.z+UNITY_SAMPLE_TEX2D_SAMPLER(_RoadSurface,_MainTex,uv)*road;
   float snow=saturate(_S4WeatherSnow)*smoothstep(.55,.95,normal.y),wet=saturate(_S4WeatherWetness)*(1-snow);
   o.Albedo=lerp(color*(1-.25*wet),fixed3(.78,.82,.84),snow*.82);
   o.Normal=normalize(UnpackNormal(UNITY_SAMPLE_TEX2D_SAMPLER(_BumpMap,_MainTex,uv))*w.x+UnpackNormal(UNITY_SAMPLE_TEX2D_SAMPLER(_ForestNormal,_MainTex,uv))*w.y+UnpackNormal(UNITY_SAMPLE_TEX2D_SAMPLER(_RockNormal,_MainTex,uv))*w.z+UnpackNormal(UNITY_SAMPLE_TEX2D_SAMPLER(_RoadNormal,_MainTex,uv))*road);
   o.Metallic=surface.r;o.Smoothness=lerp(surface.a*.6,.72,wet*.7)*(1-snow*.7);
   o.Occlusion=UNITY_SAMPLE_TEX2D_SAMPLER(_OcclusionMap,_MainTex,uv).g*w.x+UNITY_SAMPLE_TEX2D_SAMPLER(_ForestAO,_MainTex,uv).g*w.y+UNITY_SAMPLE_TEX2D_SAMPLER(_RockAO,_MainTex,uv).g*w.z+UNITY_SAMPLE_TEX2D_SAMPLER(_RoadAO,_MainTex,uv).g*road;o.Alpha=1;
  }
  ENDCG
 }
 FallBack "Standard"
}
