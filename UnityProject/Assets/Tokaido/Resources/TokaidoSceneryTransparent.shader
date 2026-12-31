Shader "Tokaido/SceneryTransparent"
{
    Properties
    {
        [MainTexture] _MainTex ("Atlas", 2D) = "white" {}
        [MainColor] _Color ("Diffuse Tint", Color) = (1,1,1,1)
        _SpecColor ("Specular", Color) = (0.4,0.47,0.55,1)
        _Glossiness ("Smoothness", Range(0,1)) = 0.72
        _EmissionColor ("Emission", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        LOD 250
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        CGPROGRAM
        #pragma surface surf StandardSpecular fullforwardshadows alpha:fade finalcolor:SoftClip
        #pragma target 3.0
        sampler2D _MainTex;
        fixed4 _Color;
        fixed4 _SpecColor;
        fixed4 _EmissionColor;
        half _Glossiness;
        struct Input
        {
            float2 uv_MainTex;
            float2 uv2_MainTex;
            fixed4 color : COLOR;
        };
        void surf(Input IN, inout SurfaceOutputStandardSpecular o)
        {
            float region = floor(IN.uv2_MainTex.x + 0.5);
            float2 cell = float2(fmod(region, 4.0), floor(region / 4.0));
            float2 atlasUv = (cell + frac(IN.uv_MainTex)) * 0.25;
            float2 gradX = ddx(IN.uv_MainTex) * 0.25;
            float2 gradY = ddy(IN.uv_MainTex) * 0.25;
            fixed4 tex = tex2Dgrad(_MainTex, atlasUv, gradX, gradY);
            fixed4 diffuse = tex * _Color * IN.color;
            o.Albedo = min(diffuse.rgb, 0.78);
            o.Specular = _SpecColor.rgb;
            o.Smoothness = saturate(_Glossiness);
            o.Emission = _EmissionColor.rgb * tex.rgb;
            o.Alpha = 0.88;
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
