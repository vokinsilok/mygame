Shader "DevGame/Meshy/DoubleSidedStandard"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Base color (sRGB)", 2D) = "white" {}
        [Normal] _BumpMap ("Normal (+Y)", 2D) = "bump" {}
        _BumpScale ("Normal strength", Range(0,2)) = 1
        _MetallicGlossMap ("Metallic (R), Smoothness (A)", 2D) = "white" {}
        _Metallic ("Metallic", Range(0,1)) = 1
        _GlossMapScale ("Smoothness", Range(0,1)) = 1
        _OcclusionMap ("AO (G)", 2D) = "white" {}
        _OcclusionStrength ("AO strength", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300
        Cull Off
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Standard fullforwardshadows addshadow
        #include "UnityStandardUtils.cginc"
        sampler2D _MainTex, _BumpMap, _MetallicGlossMap, _OcclusionMap;
        fixed4 _Color;
        half _BumpScale, _Metallic, _GlossMapScale, _OcclusionStrength;
        struct Input { float2 uv_MainTex; float facing : VFACE; };
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 baseColor = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            fixed4 metallicSmoothness = tex2D(_MetallicGlossMap, IN.uv_MainTex);
            o.Albedo = baseColor.rgb;
            o.Metallic = metallicSmoothness.r * _Metallic;
            o.Smoothness = metallicSmoothness.a * _GlossMapScale;
            o.Occlusion = lerp(1, tex2D(_OcclusionMap, IN.uv_MainTex).g, _OcclusionStrength);
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            o.Normal.z *= IN.facing >= 0 ? 1 : -1;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
