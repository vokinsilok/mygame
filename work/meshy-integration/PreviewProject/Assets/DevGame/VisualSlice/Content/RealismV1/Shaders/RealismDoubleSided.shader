Shader "DevGame/Realism/DoubleSidedCutout" {
 Properties { _MainTex ("Альбедо", 2D) = "white" {} _Color ("Цвет", Color) = (1,1,1,1) _Cutoff ("Порог", Range(0,1)) = 0.3 _Glossiness ("Гладкость", Range(0,1)) = 0.2 }
 SubShader {
 Tags { "Queue"="AlphaTest" "RenderType"="TransparentCutout" } Cull Off
 CGPROGRAM
 #pragma surface surf Standard fullforwardshadows addshadow alphatest:_Cutoff
 #pragma target 3.0
 sampler2D _MainTex; fixed4 _Color; half _Glossiness;
 struct Input { float2 uv_MainTex; float facing : VFACE; };
 void surf(Input IN, inout SurfaceOutputStandard o) { fixed4 c=tex2D(_MainTex,IN.uv_MainTex)*_Color; o.Albedo=c.rgb; o.Alpha=c.a; o.Metallic=0; o.Smoothness=_Glossiness; o.Normal=float3(0,0,IN.facing>=0?1:-1); }
 ENDCG
 }
 FallBack "Transparent/Cutout/VertexLit"
}
