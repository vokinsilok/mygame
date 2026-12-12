Shader "DevGame/HeadsHandsV1/Head Skin Neck"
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
        #pragma surface surf Standard fullforwardshadows addshadow vertex:vert
        #pragma target 3.0
        #include "UnityStandardUtils.cginc"
        sampler2D _MainTex, _BumpMap, _RoughnessMap, _RegionMask;
        half _NormalScale, _RoughnessScale;
        fixed4 _Color, _SkinTint, _HairTint;
        struct Input { float2 uv_MainTex; float2 uv_BumpMap; float2 uv_RoughnessMap; float2 uv_RegionMask; float neckBlend; };
        // Новая боковина шеи не имеет исходной tangent-space развёртки головы.
        // Лицо и волосы выше прежнего среза сохраняют исходный normal map.
        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.neckBlend = saturate((-.027 - v.vertex.y) / .015);
            if (o.neckBlend > 0)
            {
                // Радиальные нормали убирают грани у добавленной боковины;
                // исходные вершины/нормали лица выше среза не меняются.
                float2 axis = float2(-.00028745, -.019275);
                float2 offset = v.vertex.xz - axis;
                float t = saturate((-.035 - v.vertex.y) / .065);
                float fit = 1 - .88 * (t * t * (3 - 2 * t));
                float derivative = .88 * 6 * t * (1 - t) / .065;
                if (dot(offset, offset) > .00000001)
                {
                    float2 radial = normalize(offset);
                    float3 fittedNormal = normalize(float3(radial.x, -derivative * length(offset), radial.y));
                    v.normal = normalize(lerp(v.normal, fittedNormal, o.neckBlend));
                    v.tangent.xyz = normalize(cross(float3(0,1,0), v.normal));
                }
                // Только новый нижний участок плавно входит внутрь воротника.
                // Край и нижний cap используют один shader и совпадают точно.
                v.vertex.xz = axis + offset * fit;
            }
        }
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            fixed3 albedo = tex2D(_MainTex, IN.uv_MainTex).rgb * _Color.rgb;
            fixed3 neckAlbedo = tex2D(_MainTex, float2(0.926100850, 0.489215463)).rgb * _Color.rgb;
            albedo = lerp(albedo, neckAlbedo, IN.neckBlend);
            half2 regions = saturate(tex2D(_RegionMask, IN.uv_RegionMask).rg);
            half skin = regions.r * (1 - regions.g);
            fixed3 multiplier = (1 - skin - regions.g) + skin * _SkinTint.rgb + regions.g * _HairTint.rgb;
            o.Albedo = albedo * multiplier;
            o.Normal = lerp(UnpackScaleNormal(tex2D(_BumpMap, IN.uv_BumpMap), _NormalScale), half3(0,0,1), IN.neckBlend);
            o.Metallic = 0;
            o.Smoothness = lerp(1 - saturate(tex2D(_RoughnessMap, IN.uv_RoughnessMap).r * _RoughnessScale), .22, IN.neckBlend);
            o.Occlusion = 1;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
