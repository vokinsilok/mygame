Shader "DevGame/VisualSlice/SampleGround"
{
    Properties { _MainTex ("Собственная земля", 2D) = "white" {} }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        ZWrite Off
        CGPROGRAM
        #pragma surface surf Standard alpha:fade fullforwardshadows
        #pragma target 3.0
        sampler2D _MainTex;
        struct Input { float3 worldPos; };
        void surf(Input i, inout SurfaceOutputStandard o)
        {
            float2 local=i.worldPos.xz-float2(780,-1380);
            float edge=1-smoothstep(30,50,max(abs(local.x),abs(local.y)));
            float3 earth=tex2D(_MainTex,i.worldPos.xz*.45).rgb;
            float patch=sin(i.worldPos.x*.18+sin(i.worldPos.z*.12))*sin(i.worldPos.z*.22)*.5+.5;
            float courtyard=smoothstep(6,9,abs(local.x))*(1-smoothstep(14,18,abs(local.x)));
            o.Albedo=earth*lerp(float3(.53,.65,.34),float3(.84,.76,.55),courtyard*(.55+patch*.45));
            o.Metallic=0; o.Smoothness=.02; o.Alpha=edge;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
