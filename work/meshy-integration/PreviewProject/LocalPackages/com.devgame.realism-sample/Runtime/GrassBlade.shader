Shader "DevGame/RealismSample/GrassBlade" {
 Properties { _Color("Tint",Color)=(1,1,1,1) }
 SubShader {
  Tags { "RenderType"="Opaque" } Cull Off
  CGPROGRAM
  #pragma surface surf Standard fullforwardshadows addshadow
  #pragma target 3.0
  float4 _Color;
  struct Input {float4 color:COLOR;};
  void surf(Input i,inout SurfaceOutputStandard o){o.Albedo=i.color.rgb*_Color.rgb;o.Metallic=0;o.Smoothness=.05;o.Alpha=1;}
  ENDCG
 } Fallback "Diffuse"
}
