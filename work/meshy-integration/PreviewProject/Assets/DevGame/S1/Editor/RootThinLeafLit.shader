Shader "DevGame/S3/ThinLeafLit"
{
 Properties
 {
  _MainTex("Листва",2D)="white"{}
  _Color("Цвет",Color)=(1,1,1,1)
  _Cutoff("Порог прозрачности",Range(0,1))=.38
  _LeafAmbientSky("Освещение сверху",Color)=(.4,.45,.52,1)
  _LeafAmbientEquator("Освещение по горизонту",Color)=(.27,.30,.33,1)
  _LeafAmbientGround("Освещение снизу",Color)=(.14,.135,.12,1)
 }
 SubShader
 {
  Tags {"Queue"="AlphaTest" "RenderType"="TransparentCutout"}
  Cull Off
  CGPROGRAM
  #pragma target 3.0
  #pragma surface surf LeafWrap noambient fullforwardshadows alphatest:_Cutoff addshadow exclude_path:deferred
  sampler2D _MainTex;
  fixed4 _Color,_LeafAmbientSky,_LeafAmbientEquator,_LeafAmbientGround;
  struct Input {float2 uv_MainTex;float3 worldNormal;float facing:VFACE;INTERNAL_DATA};
  half4 LightingLeafWrap(SurfaceOutput surface,half3 lightDirection,half attenuation)
  {
   half alignment=dot(surface.Normal,lightDirection);
   half front=saturate((alignment+.5h)/1.5h);
   half transmitted=saturate(-alignment)*.25h;
   return half4(surface.Albedo*_LightColor0.rgb*(max(front,transmitted)*attenuation),surface.Alpha);
  }
  void surf(Input input,inout SurfaceOutput surface)
  {
   fixed4 texel=tex2D(_MainTex,input.uv_MainTex)*_Color;
   surface.Albedo=texel.rgb;surface.Alpha=texel.a;
   surface.Normal=half3(0,0,input.facing>=0?1:-1);
   // Собственное рассеянное освещение из той же трёхцветной среды сцены.
   half vertical=WorldNormalVector(input,surface.Normal).y;
   half3 ambient=vertical>=0?lerp(_LeafAmbientEquator.rgb,_LeafAmbientSky.rgb,vertical):lerp(_LeafAmbientEquator.rgb,_LeafAmbientGround.rgb,-vertical);
   surface.Emission=texel.rgb*ambient;
  }
  ENDCG
 }
 Fallback "Transparent/Cutout/Diffuse"
}
