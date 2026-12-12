Shader "Hidden/DevGame/CalibrationAlbedo" {
 Properties { _MainTex("Albedo",2D)="white"{} _Color("Tint",Color)=(1,1,1,1) _Cutoff("Cutoff",Range(0,1))=.38 }
 SubShader { Tags {"Queue"="AlphaTest" "RenderType"="TransparentCutout"} Cull Back ZWrite On
 Pass { CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "UnityCG.cginc"
 sampler2D _MainTex; float4 _MainTex_ST,_Color; float _Cutoff;
 struct V {float4 vertex:POSITION;float2 uv:TEXCOORD0;};
 struct F {float4 vertex:SV_POSITION;float2 uv:TEXCOORD0;};
 F vert(V v){F f;f.vertex=UnityObjectToClipPos(v.vertex);f.uv=TRANSFORM_TEX(v.uv,_MainTex);return f;}
 float4 frag(F f):SV_Target {float4 c=tex2D(_MainTex,f.uv)*_Color;clip(c.a-_Cutoff);return c;}
 ENDCG }
 }
}
