Shader "Tokaido/TrainGlass"
{
    Properties
    {
        [MainTexture] _MainTex ("Atlas", 2D) = "white" {}
        _SpecColor ("Specular", Color) = (0.42,0.48,0.55,1)
        _Glossiness ("Smoothness", Range(0,1)) = 0.78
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
        #pragma surface surf StandardSpecular fullforwardshadows alpha:fade finalcolor:SoftClip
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
            o.Albedo = min(tex.rgb * IN.color.rgb, 0.72);
            o.Specular = _SpecColor.rgb;
            o.Smoothness = saturate(_Glossiness);
            o.Emission = 0;
            o.Alpha = _Alpha;
            o.Occlusion = 1.0;
        }

        // v1.11 anti-blowout: global exposure plus a soft knee above
        // 0.72 so white/stainless carbodies and displays keep their
        // colour instead of clipping to flat white in daylight.
        half _TokaidoExposure;
        void SoftClip(Input IN, SurfaceOutputStandardSpecular o,
            inout fixed4 color)
        {
            half exposure = _TokaidoExposure > 0.01
                ? _TokaidoExposure : 0.92;
            half3 c = color.rgb * exposure;
            half3 over = max(c - 0.72, 0.0);
            c = min(c, 0.72) + over / (1.0 + over * 2.6) * 0.24;
            color.rgb = c;
        }
        ENDCG
    }
    FallBack "Standard"
}
