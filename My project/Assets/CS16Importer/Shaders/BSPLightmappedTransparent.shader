// -----------------------------------------------------------------------------
//  CS16Importer/BSPLightmappedTransparent
//  Same lighting model as BSPLightmapped but alpha blended - used for GoldSrc
//  water ('!' prefixed textures), glass and entities with a "renderamt" key.
// -----------------------------------------------------------------------------
Shader "CS16Importer/BSPLightmappedTransparent"
{
    Properties
    {
        _MainTex       ("Albedo", 2D) = "white" {}
        _Lightmap      ("Lightmap", 2D) = "white" {}
        _LightmapScale ("Lightmap Brightness", Range(0, 8)) = 2.0
        _LightmapFloor  ("Lightmap Floor (min isik)", Range(0, 1)) = 0.0
        _Color         ("Tint", Color) = (1,1,1,1)
        _Alpha         ("Opacity", Range(0,1)) = 0.6
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline"  = "UniversalPipeline"
            "RenderType"      = "Transparent"
            "Queue"           = "Transparent"
            "IgnoreProjector" = "True"
        }
        LOD 200

        Pass
        {
            Name "BSPUnlitTransparent"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest LEqual
            Cull [_Cull]

            HLSLPROGRAM
            #pragma vertex   BspVert
            #pragma fragment BspFrag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float  _LightmapScale;
                float  _LightmapFloor;
                float  _Alpha;
                float  _Cull;
            CBUFFER_END

            TEXTURE2D(_MainTex);  SAMPLER(sampler_MainTex);
            TEXTURE2D(_Lightmap); SAMPLER(sampler_Lightmap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv         : TEXCOORD0;
                float2 uvLM       : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float2 uvLM       : TEXCOORD1;
                float  fogFactor  : TEXCOORD2;
            };

            Varyings BspVert(Attributes IN)
            {
                Varyings OUT;
                VertexPositionInputs p = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = p.positionCS;
                OUT.uv   = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.uvLM = IN.uvLM;
                OUT.fogFactor = ComputeFogFactor(p.positionCS.z);
                return OUT;
            }

            half4 BspFrag(Varyings IN) : SV_Target
            {
                half4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv) * _Color;
                half3 lm     = SAMPLE_TEXTURE2D(_Lightmap, sampler_Lightmap, IN.uvLM).rgb;
                half3 rgb    = albedo.rgb * lm * _LightmapScale + _LightmapFloor;
                rgb = MixFog(rgb, IN.fogFactor);
                return half4(rgb, albedo.a * _Alpha);
            }
            ENDHLSL
        }
    }

    // ---- Built-in render pipeline fallback ---------------------------------
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" }
        LOD 100

        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull [_Cull]

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float2 uv2 : TEXCOORD1; UNITY_FOG_COORDS(2) };

            sampler2D _MainTex;
            sampler2D _Lightmap;
            float4 _MainTex_ST;
            float4 _Color;
            float  _LightmapScale;
            float  _LightmapFloor;
            float  _Alpha;

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv  = TRANSFORM_TEX(v.uv, _MainTex);
                o.uv2 = v.uv2;
                UNITY_TRANSFER_FOG(o, o.pos);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 albedo = tex2D(_MainTex, i.uv) * _Color;
                fixed3 lm = tex2D(_Lightmap, i.uv2).rgb;
                fixed4 col = fixed4(albedo.rgb * lm * _LightmapScale + _LightmapFloor, albedo.a * _Alpha);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }

    Fallback "Unlit/Transparent"
}
