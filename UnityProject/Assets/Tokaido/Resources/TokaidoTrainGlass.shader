Shader "Tokaido/TrainGlass"
{
    Properties
    {
        [MainTexture] _MainTex ("Atlas", 2D) = "white" {}
        _SpecColor ("Specular", Color) = (0.7,0.78,0.85,1)
        _Glossiness ("Smoothness", Range(0,1)) = 0.9
        _Alpha ("Alpha", Range(0,1)) = 0.38
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        LOD 250
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off // window glass seen from inside (v1.5)
        CGPROGRAM
        #pragma surface surf StandardSpecular fullforwardshadows alpha:fade
        #pragma target 3.0
        sampler2D _MainTex;
        fixed4 _SpecColor;
        half _Glossiness;
        half _Alpha;
        struct Input
        {
            float2 uv_MainTex;
            fixed4 color : COLOR;
        };
        void surf(Input IN, inout SurfaceOutputStandardSpecular o)
        {
            fixed4 tex = tex2D(_MainTex, IN.uv_MainTex);
            o.Albedo = tex.rgb * IN.color.rgb;
            o.Specular = _SpecColor.rgb;
            o.Smoothness = saturate(_Glossiness);
            o.Emission = 0;
            o.Alpha = _Alpha;
            o.Occlusion = 1.0;
        }
        ENDCG
    }
    FallBack "Standard"
}
