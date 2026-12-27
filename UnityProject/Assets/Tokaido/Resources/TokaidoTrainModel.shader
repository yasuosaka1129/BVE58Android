Shader "Tokaido/TrainModel"
{
    Properties
    {
        [MainTexture] _MainTex ("Atlas", 2D) = "white" {}
        _SpecColor ("Specular", Color) = (0.5,0.54,0.6,1)
        _Glossiness ("Smoothness", Range(0,1)) = 0.62
        _EmissionScale ("Emission Scale", Float) = 0.55
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        LOD 250
        Blend One Zero
        ZWrite On
        Cull Off // interior faces visible from cab/saloon (v1.5)
        CGPROGRAM
        #pragma surface surf StandardSpecular fullforwardshadows addshadow
        #pragma target 3.0
        sampler2D _MainTex;
        fixed4 _SpecColor;
        half _Glossiness;
        half _EmissionScale;
        struct Input
        {
            float2 uv_MainTex;
            fixed4 color : COLOR;
        };
        void surf(Input IN, inout SurfaceOutputStandardSpecular o)
        {
            fixed4 tex = tex2D(_MainTex, IN.uv_MainTex);
            fixed3 albedo = tex.rgb * IN.color.rgb;
            o.Albedo = albedo;
            o.Specular = _SpecColor.rgb;
            o.Smoothness = saturate(_Glossiness);
            // vertex alpha carries the Blender material emission factor
            // (displays, head/tail lights, cab instruments, saloon lights)
            o.Emission = albedo * IN.color.a * _EmissionScale;
            o.Alpha = 1.0;
            o.Occlusion = 1.0;
        }
        ENDCG
    }
    FallBack "Standard"
}
