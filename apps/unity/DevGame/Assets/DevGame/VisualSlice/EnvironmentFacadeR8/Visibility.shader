Shader "Hidden/DevGame/FacadeR8Visibility" {
 Properties { _Color ("ID", Color) = (0,0,0,1) }
 SubShader { Tags { "RenderType"="Opaque" } Pass {
 Cull Back ZWrite On ZTest LEqual
 CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "UnityCG.cginc"
 float4 _Color;
 float4 vert(float4 vertex:POSITION):SV_POSITION { return UnityObjectToClipPos(vertex); }
 float4 frag():SV_Target { return _Color; }
 ENDCG
 } }
}