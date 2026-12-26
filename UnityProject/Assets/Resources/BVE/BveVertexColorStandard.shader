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
    }

    SubShader
    {
        Tags { "Queue"="Geometry" "RenderType"="Opaque" }
        LOD 250
        // Opaque scenery must win by depth, not by draw order. Blending is
        // hard-wired off and there is no alpha:fade: on the old shared
        // shader alpha:fade turned every material into a blended surface,
        // so large background/ground meshes could paint over near scenery
        // and wash the whole view out to white. Transparent materials use
        // BVE/VertexColorStandardTransparent instead. _ZWrite stays a
        // material float (default On, set explicitly for opaque materials)
        // only so the camera-centred background dome can opt out of depth
        // writes and never occlude scenery beyond it.
        Blend One Zero
        ZWrite [_ZWrite]
        Cull Off

        CGPROGRAM
        #pragma surface surf Lambert fullforwardshadows addshadow nofog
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
