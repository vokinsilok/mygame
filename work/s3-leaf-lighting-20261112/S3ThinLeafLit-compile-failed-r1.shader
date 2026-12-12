Shader "DevGame/S3/ThinLeafLit"
{
 Properties
 {
  _MainTex("Листва",2D)="white"{}
  _Color("Цвет",Color)=(1,1,1,1)
  _Cutoff("Порог прозрачности",Range(0,1))=.38
 }
 SubShader
 {
  Tags {"Queue"="AlphaTest" "RenderType"="TransparentCutout"}
  Cull Off
  CGPROGRAM
  #pragma target 3.0
  #pragma surface surf LeafWrap fullforwardshadows alphatest:_Cutoff addshadow exclude_path:deferred
  sampler2D _MainTex;
  fixed4 _Color;
  struct Input {float2 uv_MainTex;float facing:VFACE;};
  half4 LightingLeafWrap(SurfaceOutput surface,half3 lightDirection,half attenuation)
  {
   half alignment=dot(surface.Normal,lightDirection);
   half front=saturate((alignment+.5h)/1.5h);
   half transmitted=saturate(-alignment)*.25h;
   return half4(surface.Albedo*_LightColor0.rgb*(max(front,transmitted)*attenuation),surface.Alpha);
  }
  void surf(Input input,inout SurfaceOutput surface)
  {
   fixed4 sample=tex2D(_MainTex,input.uv_MainTex)*_Color;
   surface.Albedo=sample.rgb;surface.Alpha=sample.a;
   surface.Normal=half3(0,0,input.facing>=0?1:-1);
  }
  ENDCG
 }
 Fallback "Transparent/Cutout/Diffuse"
}
