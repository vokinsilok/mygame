Shader "DevGame/HeadsHandsV1/PBR Regions"
{
    Properties
    {
        _MainTex ("Albedo", 2D) = "white" {}
        _Color ("Base multiplier", Color) = (1,1,1,1)
        [Normal] _BumpMap ("Normal", 2D) = "bump" {}
        _NormalScale ("Normal strength", Range(0,2)) = 1
        _RoughnessMap ("Roughness (R)", 2D) = "white" {}
        _RoughnessScale ("Roughness scale", Range(0,1)) = 1
        _RegionMask ("Regions: R skin, G hair, black eyes/teeth", 2D) = "black" {}
        _SkinTint ("Skin multiplier", Color) = (1,1,1,1)
        _HairTint ("Hair multiplier", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0
        #include "UnityStandardUtils.cginc"
        sampler2D _MainTex, _BumpMap, _RoughnessMap, _RegionMask;
        half _NormalScale, _RoughnessScale;
        fixed4 _Color, _SkinTint, _HairTint;
        struct Input { float2 uv_MainTex; float2 uv_BumpMap; float2 uv_RoughnessMap; float2 uv_RegionMask; };
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed3 albedo = tex2D(_MainTex, IN.uv_MainTex).rgb * _Color.rgb;
            half2 regions = saturate(tex2D(_RegionMask, IN.uv_RegionMask).rg);
            half skin = regions.r * (1 - regions.g);
            fixed3 multiplier = (1 - skin - regions.g) + skin * _SkinTint.rgb + regions.g * _HairTint.rgb;
            o.Albedo = albedo * multiplier;
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_BumpMap), _NormalScale);
            o.Metallic = 0;
            o.Smoothness = 1 - saturate(tex2D(_RoughnessMap, IN.uv_RoughnessMap).r * _RoughnessScale);
            o.Occlusion = 1;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
