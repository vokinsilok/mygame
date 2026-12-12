Shader "DevGame/RealismSample/NeutralGrade" {
 Properties { _MainTex("Source",2D)="white"{} _Exposure("Exposure",Float)=0.85 }
 SubShader { Cull Off ZWrite Off ZTest Always Pass {
 CGPROGRAM
 #pragma vertex vert_img
 #pragma fragment frag
 #include "UnityCG.cginc"
 sampler2D _MainTex; float _Exposure;
 float4 frag(v2f_img i):SV_Target {
   float4 src=tex2D(_MainTex,i.uv); float3 x=max(0,src.rgb*_Exposure);
   float3 tone=saturate((x*(2.51*x+0.03))/(x*(2.43*x+0.59)+0.14));
   float luma=dot(tone,float3(.2126,.7152,.0722));tone=lerp(luma.xxx,tone,.88);
   return float4(tone,src.a);
 }
 ENDCG
 } } Fallback Off
}
