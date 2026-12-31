Shader "Tokaido/Scenery"
{
    Properties
    {
        [MainTexture] _MainTex ("Atlas", 2D) = "white" {}
        [MainColor] _Color ("Diffuse Tint", Color) = (1,1,1,1)
        _SpecColor ("Specular", Color) = (0.2,0.2,0.2,1)
        _Glossiness ("Smoothness", Range(0,1)) = 0.25
        _EmissionColor ("Emission", Color) = (0,0,0,1)
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        LOD 250
        Blend One Zero
        ZWrite On
        CGPROGRAM
        #pragma surface surf StandardSpecular fullforwardshadows addshadow finalcolor:SoftClip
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
        // UV channel 0 is in design metres / tile size; channel 1.x is
        // the 4x4 atlas region. frac() repeats inside the cell and
        // tex2Dgrad keeps mip selection correct across repeat seams.
        fixed4 AtlasSample(Input IN)
        {
            float region = floor(IN.uv2_MainTex.x + 0.5);
            float2 cell = float2(fmod(region, 4.0), floor(region / 4.0));
            float2 uv = IN.uv_MainTex;
            if (region > 13.5 && region < 14.5)
                uv += float2(_Time.y * 0.012, _Time.y * 0.004); // water flow
            float2 atlasUv = (cell + frac(uv)) * 0.25;
            float2 gradX = ddx(IN.uv_MainTex) * 0.25;
            float2 gradY = ddy(IN.uv_MainTex) * 0.25;
            return tex2Dgrad(_MainTex, atlasUv, gradX, gradY);
        }
        void surf(Input IN, inout SurfaceOutputStandardSpecular o)
        {
            fixed4 tex = AtlasSample(IN);
            fixed4 diffuse = tex * _Color * IN.color;
            o.Albedo = min(diffuse.rgb, 0.88); // v1.11 albedo cap
            o.Specular = _SpecColor.rgb;
            o.Smoothness = saturate(_Glossiness);
            o.Emission = _EmissionColor.rgb * tex.rgb;
            o.Alpha = 1.0;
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
