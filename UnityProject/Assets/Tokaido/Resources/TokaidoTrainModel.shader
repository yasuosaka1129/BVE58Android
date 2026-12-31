Shader "Tokaido/TrainModel"
{
    Properties
    {
        [MainTexture] _MainTex ("Atlas", 2D) = "white" {}
        _SpecColor ("Specular", Color) = (0.34,0.37,0.42,1)
        _Glossiness ("Smoothness", Range(0,1)) = 0.55
        _EmissionScale ("Emission Scale", Float) = 0.55
        _NightWindowScale ("Night Window Scale", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        LOD 250
        Blend One Zero
        ZWrite On
        Cull Off // interior faces visible from cab/saloon (v1.5)
        CGPROGRAM
        #pragma surface surf StandardSpecular fullforwardshadows addshadow finalcolor:SoftClip
        #pragma target 3.0
        sampler2D _MainTex;
        fixed4 _SpecColor;
        half _Glossiness;
        half _EmissionScale;
        half _NightWindowScale;
        struct Input
        {
            float2 uv_MainTex;
            fixed4 color : COLOR;
            float3 worldNormal;
        };
        void surf(Input IN, inout SurfaceOutputStandardSpecular o)
        {
            fixed4 tex = tex2D(_MainTex, IN.uv_MainTex);
            fixed3 albedo = tex.rgb * IN.color.rgb;
            o.Albedo = min(albedo, 0.86); // v1.11 albedo cap
            o.Specular = _SpecColor.rgb;
            o.Smoothness = saturate(_Glossiness);
            // vertex alpha carries the Blender material emission factor
            // (displays, head/tail lights, cab instruments, saloon lights)
            o.Emission = albedo * IN.color.a * _EmissionScale;
            // v1.7 night windows for structure-pack buildings: their
            // vertex alpha is 0, so dark blue-grey facade pixels on
            // near-vertical faces glow warm after dark. The scale is
            // 0 by day, so daytime rendering is unchanged.
            if (_NightWindowScale > 0.001)
            {
                half lum = dot(tex.rgb, half3(0.299, 0.587, 0.114));
                half blueish = saturate((tex.b - tex.r) * 4.0 + 0.35);
                half dark = smoothstep(0.55, 0.12, lum);
                half wall = 1.0 - smoothstep(0.45, 0.75,
                    abs(IN.worldNormal.y));
                half mask = dark * blueish * wall;
                o.Emission += half3(1.0, 0.78, 0.45) * mask
                    * _NightWindowScale;
            }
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
