Shader "BVE/VertexColorStandard"
{
    Properties
    {
        [MainTexture] _MainTex ("Texture", 2D) = "white" {}
        [MainColor] _Color ("Diffuse Tint", Color) = (1,1,1,1)
        _SpecColor ("Specular", Color) = (0.2,0.2,0.2,1)
        _Glossiness ("Smoothness", Range(0,1)) = 0.25
        _EmissionColor ("Emission", Color) = (0,0,0,1)
        [HideInInspector] _Mode ("Rendering Mode", Float) = 0
        [HideInInspector] _SrcBlend ("Source Blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination Blend", Float) = 0
        [HideInInspector] _ZWrite ("Depth Write", Float) = 1
        // 0 opts a material out of shadow receiving (background dome).
        [HideInInspector] _ShadowReceive ("Shadow Receive", Float) = 1
    }

    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        LOD 250
        // BVE scenery textures are authored at final brightness and the
        // original simulator shades them as diffuse x texture with no
        // dynamic lighting model. This shader therefore samples the
        // texture explicitly (texture x material colour x vertex colour,
        // scaled by the global day/night tint) instead of going through
        // a surface-shader lighting model: on device every scenery
        // material rendered as a white silhouette through both the old
        // StandardSpecular and the Lambert surface variants while the
        // same textures decoded and bound correctly in the harness, so
        // the lighting machinery is removed from the path entirely.
        // Blending is hard-wired off; transparent materials use
        // BVE/VertexColorStandardTransparent. _ZWrite stays a material
        // float (default On) only so the camera-centred background dome
        // can opt out of depth writes and never occlude scenery.
        Blend One Zero
        ZWrite [_ZWrite]
        Cull Off
        Fog { Mode Off }

        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            // Shadow receiving only: the lighting model stays removed
            // (see above), the shadow attenuation merely darkens the
            // authored texture colour. multi_compile_fwdbase provides
            // the SHADOWS_SCREEN / SHADOWS_DEPTH variants; with shadows
            // disabled in QualitySettings the attenuation is 1 and the
            // result is byte-identical to the previous unlit output.
            #pragma multi_compile_fwdbase
            #include "UnityCG.cginc"
            #include "AutoLight.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            half4 _Color;
            half4 _EmissionColor;
            // Global day/night tint set by BveDayNightLightingRuntime.
            // Declared only here (not in Properties) so the global value
            // is what every scenery material sees.
            half4 _BveLightColor;
            // Global shadow gate set by BveShadowRuntime: 0 = off (or
            // underground), 1 = on. Declared only here so the global
            // value is what every scenery material sees.
            half _BveShadowStrength;
            half _ShadowReceive;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                float3 worldPos : TEXCOORD1;
                SHADOW_COORDS(2)
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color * _Color;
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                TRANSFER_SHADOW(o);
                return o;
            }

            half4 frag(v2f i) : SV_Target
            {
                half4 tex = tex2D(_MainTex, i.uv);
                // An unset global reads as zero; treat that as full
                // daylight instead of black scenery.
                half unset = 1.0 - saturate(
                    dot(_BveLightColor.rgb, half3(1.0, 1.0, 1.0)) * 1000.0);
                half3 light = _BveLightColor.rgb + unset;
                half3 rgb = tex.rgb * i.color.rgb * light +
                    _EmissionColor.rgb;
                // Darken by the shadow attenuation only; never brighten.
                // The 0.5 floor keeps authored-dark interiors (tunnel
                // walls already painted dark) from going double-dark
                // when a tunnel roof shadows them.
                half attenuation = UNITY_SHADOW_ATTENUATION(i, i.worldPos);
                half shadowFactor = lerp(1.0,
                    max(attenuation, 0.5),
                    saturate(_BveShadowStrength) *
                        saturate(_ShadowReceive));
                rgb *= shadowFactor;
                return half4(rgb, tex.a * i.color.a);
            }
            ENDCG
        }

        // Scenery casts through the standard depth-only caster pass
        // and receives in the ForwardBase pass above by darkening the
        // authored colour with the shadow attenuation only.
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_shadowcaster
            #include "UnityCG.cginc"

            struct v2f
            {
                V2F_SHADOW_CASTER;
            };

            v2f vert(appdata_base v)
            {
                v2f o;
                TRANSFER_SHADOW_CASTER_NORMALOFFSET(o);
                return o;
            }

            float4 frag(v2f i) : SV_Target
            {
                SHADOW_CASTER_FRAGMENT(i);
            }
            ENDCG
        }
    }

    FallBack "Unlit/Texture"
}
