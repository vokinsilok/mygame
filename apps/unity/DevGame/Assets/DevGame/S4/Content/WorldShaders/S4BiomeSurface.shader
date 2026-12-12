Shader "DevGame/S4/Biome surface"
{
 Properties
 {
  _MainTex("Earth base",2D)="white"{} _BumpMap("Earth normal",2D)="bump"{} _MetallicGlossMap("Earth surface",2D)="black"{} _OcclusionMap("Earth AO",2D)="white"{}
  _ForestBase("Forest base",2D)="white"{} _ForestNormal("Forest normal",2D)="bump"{} _ForestSurface("Forest surface",2D)="black"{} _ForestAO("Forest AO",2D)="white"{}
  _RockBase("Rock base",2D)="white"{} _RockNormal("Rock normal",2D)="bump"{} _RockSurface("Rock surface",2D)="black"{} _RockAO("Rock AO",2D)="white"{}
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
  sampler2D _MainTex,_BumpMap,_MetallicGlossMap,_OcclusionMap;
  sampler2D _ForestBase,_ForestNormal,_ForestSurface,_ForestAO;
  sampler2D _RockBase,_RockNormal,_RockSurface,_RockAO;
  float _TextureMeters,_S4WeatherWetness,_S4WeatherSnow; fixed4 _ForestTint;
  struct Input { float2 uv_MainTex; float3 worldPos; float3 worldNormal; INTERNAL_DATA };
  float hash(float2 p) { return frac(sin(dot(p,float2(127.1,311.7)))*43758.5453); }
  float noise(float2 p) { float2 i=floor(p),f=frac(p);f=f*f*(3-2*f);return lerp(lerp(hash(i),hash(i+float2(1,0)),f.x),lerp(hash(i+float2(0,1)),hash(i+1),f.x),f.y); }
  void surf(Input IN,inout SurfaceOutputStandard o)
  {
   float3 normal=normalize(WorldNormalVector(IN,float3(0,0,1)));float2 uv=IN.worldPos.xz/max(.01,_TextureMeters);
   float rock=smoothstep(.13,.45,1-normal.y),forest=(1-rock)*smoothstep(.35,.65,noise(IN.worldPos.xz*.0016)*.75+noise(IN.worldPos.xz*.009)*.25);
   float3 w=float3(1-rock-forest,forest,rock);
   fixed3 color=tex2D(_MainTex,uv).rgb*w.x+tex2D(_ForestBase,uv).rgb*_ForestTint.rgb*w.y+tex2D(_RockBase,uv).rgb*w.z;
   fixed4 surface=tex2D(_MetallicGlossMap,uv)*w.x+tex2D(_ForestSurface,uv)*w.y+tex2D(_RockSurface,uv)*w.z;
   float snow=saturate(_S4WeatherSnow)*smoothstep(.55,.95,normal.y),wet=saturate(_S4WeatherWetness)*(1-snow);
   o.Albedo=lerp(color*(1-.25*wet),fixed3(.78,.82,.84),snow*.82);
   o.Normal=normalize(UnpackNormal(tex2D(_BumpMap,uv))*w.x+UnpackNormal(tex2D(_ForestNormal,uv))*w.y+UnpackNormal(tex2D(_RockNormal,uv))*w.z);
   o.Metallic=surface.r;o.Smoothness=lerp(surface.a*.6,.72,wet*.7)*(1-snow*.7);
   o.Occlusion=tex2D(_OcclusionMap,uv).g*w.x+tex2D(_ForestAO,uv).g*w.y+tex2D(_RockAO,uv).g*w.z;o.Alpha=1;
  }
  ENDCG
 }
 FallBack "Standard"
}
