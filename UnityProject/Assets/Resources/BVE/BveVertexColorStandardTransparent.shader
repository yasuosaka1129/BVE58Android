Shader "BVE/VertexColorStandardTransparent"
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
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        LOD 250
        // Only materials that actually carry alpha (diffuse, texture or
        // vertex-colour) are switched to this shader. Keeping blending and
        // depth-write-off here, instead of on the shared opaque shader,
        // stops opaque scenery from being sorted/blended by draw order.
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        CGPROGRAM
        #pragma surface surf Lambert fullforwardshadows addshadow nofog alpha:fade
        #pragma target 3.0

        sampler2D _MainTex;
        fixed4 _Color;
        fixed4 _SpecColor;
        fixed4 _EmissionColor;
        half _Glossiness;

        struct Input
        {
            float2 uv_MainTex;
            fixed4 color : COLOR;
        };

        void surf(Input IN, inout SurfaceOutput o)
        {
            fixed4 sampleColor = tex2D(_MainTex, IN.uv_MainTex);
            fixed4 diffuse = sampleColor * _Color * IN.color;
            o.Albedo = diffuse.rgb;
            // BVE textures are authored near-final brightness. The old
            // StandardSpecular model added a broad specular sheen plus
            // full ambient+sun on top and washed scenery out to white
            // silhouettes on device; plain Lambert diffuse cannot blow
            // out beyond the authored texture colour.
            o.Emission = _EmissionColor.rgb;
            o.Alpha = diffuse.a;
        }
        ENDCG
    }

    FallBack "Standard"
}
