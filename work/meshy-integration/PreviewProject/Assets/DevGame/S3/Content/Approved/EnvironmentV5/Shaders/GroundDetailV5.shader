Shader "DevGame/RealismSample/GroundDetailV5" {
 Properties {
  _MainTex("Photographic detail",2D)="white"{} _BumpMap("Detail normal",2D)="bump"{}
  _MetallicGlossMap("Metal and smoothness",2D)="black"{} _OcclusionMap("Occlusion",2D)="white"{}
  _MacroTex("Yard colour atlas sRGB",2D)="white"{} _MacroMask("R compact G damp B soil A wet / Linear",2D)="black"{}
  _DetailMean("Photographic mean Linear",Vector)=(.15,.14,.12,1)
  _MacroMean("Macro mean linear",Vector)=(.17,.17,.17,1) _TileMeters("Physical repeat metres",Float)=2.25
  _AtlasSizeMeters("Raw UV0 atlas size",Float)=32 _AtlasMinMeters("Raw UV0 atlas minimum",Vector)=(-16,-16,0,0)
  _BumpScale("Normal strength",Float)=.7 _Color("Tint",Color)=(1,1,1,1)
  _Metallic("Metallic compatibility",Float)=0 _Glossiness("Smoothness fallback compatibility",Float)=.14
  _GlossMapScale("Smoothness scale",Range(0,1))=1 _OcclusionStrength("Occlusion strength",Range(0,1))=.8
 }
 SubShader { Tags {"RenderType"="Opaque"} LOD 300
 CGPROGRAM
 #pragma surface surf Standard vertex:vert fullforwardshadows addshadow
 #pragma target 3.0
 #include "UnityStandardUtils.cginc"
 sampler2D _MainTex,_BumpMap,_MetallicGlossMap,_OcclusionMap,_MacroTex,_MacroMask;
 float4 _MacroMean,_DetailMean,_Color,_AtlasMinMeters,_MacroTex_TexelSize;
 float _TileMeters,_BumpScale,_GlossMapScale,_OcclusionStrength,_AtlasSizeMeters;
 struct Input { float2 rawAtlas;float2 physicalDetail; };
 void vert(inout appdata_full v,out Input o){
  UNITY_INITIALIZE_OUTPUT(Input,o);
  // UV0 is authored for the whole yard, not a texture's transformed UV.
  // Moving/rotating Yard therefore moves every physical detail with it.
  o.rawAtlas=v.texcoord.xy;
  o.physicalDetail=(v.texcoord.xy*_AtlasSizeMeters+_AtlasMinMeters.xy)/max(.1,_TileMeters);
 }
 void surf(Input i,inout SurfaceOutputStandard o){
  // Clamp to texel centres too: raw0/1 would still bilinearly wrap a
  // default Repeat sampler. Both delivered macro maps have the same size.
  float2 edge=_MacroTex_TexelSize.xy*.5;
  float2 atlas=clamp(i.rawAtlas,edge,1-edge);
  float4 large=tex2D(_MacroMask,atlas);
  float wet=saturate(large.a),comp=saturate(large.r),soil=saturate(large.b);
  float pool=smoothstep(.46,.98,wet);
  float3 macro=tex2D(_MacroTex,atlas).rgb;
  float3 variation=clamp(macro/max(_MacroMean.rgb,float3(.01,.01,.01)),.42,1.75);
  // Native finish: wet soil must keep readable colour rather than turn
  // into a black cut-out. The broader transition also softens the waterline.
  variation=max(variation,lerp(float3(0,0,0),float3(.58,.58,.58),pool));
  float3 detail=tex2D(_MainTex,i.physicalDetail).rgb;
  // Soil partly buries the measured grains; water hides their pore contrast.
  // The atlas supplies colour only, with no painted lighting or added AO.
  detail=lerp(detail,_DetailMean.rgb,saturate(soil*.72+pool*.24));
  o.Albedo=detail*variation*_Color.rgb;
  // Water fills the small pores. Keep geometric relief but avoid a glossy
  // stone-normal carpet in the compacted shallow wet areas.
  float strength=_BumpScale*lerp(1,.58,comp)*lerp(1,.42,soil)*lerp(1,.035,pool);
  o.Normal=UnpackScaleNormal(tex2D(_BumpMap,i.physicalDetail),strength);
  o.Metallic=0;
  float drySmooth=tex2D(_MetallicGlossMap,i.physicalDetail).a*_GlossMapScale;
  o.Smoothness=lerp(max(drySmooth,wet*.30),.82,pool);
  o.Occlusion=lerp(1,tex2D(_OcclusionMap,i.physicalDetail).g,_OcclusionStrength*lerp(1,.35,pool));
  o.Alpha=1;
 }
 ENDCG
 } Fallback "Standard"
}
