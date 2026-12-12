Shader "DevGame/S3/PanoramaSeam" {
 Properties {_Tint("Tint",Color)=(.5,.5,.5,.5) _Exposure("Exposure",Range(0,8))=1 _Rotation("Rotation",Range(0,360))=0 [NoScaleOffset]_MainTex("Panorama HDR",2D)="grey"{} _SeamTexels("Seam blend texels",Range(0,16))=4}
 SubShader {Tags {"Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox"} Cull Off ZWrite Off
 Pass {CGPROGRAM
 #pragma vertex vert
 #pragma fragment frag
 #include "UnityCG.cginc"
 sampler2D _MainTex;float4 _MainTex_HDR,_MainTex_TexelSize,_Tint;float _Exposure,_Rotation,_SeamTexels;
 struct V{float4 vertex:POSITION;};struct F{float4 vertex:SV_POSITION;float3 direction:TEXCOORD0;};
 F vert(V v){F o;float a=_Rotation*UNITY_PI/180;float s,c;sincos(a,s,c);float3 p=v.vertex.xyz;p.xz=mul(float2x2(c,-s,s,c),p.xz);o.vertex=UnityObjectToClipPos(float4(p,1));o.direction=v.vertex.xyz;return o;}
 half4 frag(F f):SV_Target{float3 d=normalize(f.direction);float2 uv=float2(.5,1)-float2(atan2(d.z,d.x)*(.5/UNITY_PI),acos(clamp(d.y,-1,1))/UNITY_PI);half3 color=DecodeHDR(tex2D(_MainTex,uv),_MainTex_HDR);float w=_MainTex_TexelSize.x*_SeamTexels;float edge=min(uv.x,1-uv.x);if(w>0&&edge<w){half3 left=DecodeHDR(tex2D(_MainTex,float2(1-w,uv.y)),_MainTex_HDR);half3 right=DecodeHDR(tex2D(_MainTex,float2(w,uv.y)),_MainTex_HDR);float u=uv.x>.5?uv.x-1:uv.x;half3 seam=lerp(left,right,saturate((u+w)/(2*w)));color=lerp(seam,color,smoothstep(0,w,edge));}return half4(color*_Tint.rgb*unity_ColorSpaceDouble.rgb*_Exposure,1);}
 ENDCG}
 }
}
