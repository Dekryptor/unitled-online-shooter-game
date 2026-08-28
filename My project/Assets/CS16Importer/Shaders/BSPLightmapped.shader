// -----------------------------------------------------------------------------
//  CS16Importer/BSPLightmapped
//  Albedo (UV0) x baked GoldSrc lightmap (UV1) x brightness.
//  SubShader 1 : Universal Render Pipeline (Unity 6 / URP 17)
//  SubShader 2 : Built-in render pipeline fallback
//  Toggle _ALPHATEST_ON for '{' masked GoldSrc textures.
// -----------------------------------------------------------------------------
Shader "CS16Importer/BSPLightmapped"
{
    Properties
    {
        _MainTex        ("Albedo", 2D) = "white" {}
        _Lightmap       ("Lightmap", 2D) = "white" {}
        _LightmapScale  ("Lightmap Brightness", Range(0, 8)) = 2.0
        _LightmapFloor  ("Lightmap Floor (min isik)", Range(0, 1)) = 0.0
        _Color          ("Tint", Color) = (1,1,1,1)
        [Toggle(_ALPHATEST_ON)] _AlphaClip ("Alpha Clip (masked texture)", Float) = 0
        _Cutoff         ("Alpha Cutoff", Range(0,1)) = 0.5
        [Enum(UnityEngine.Rendering.CullMode)] _Cull ("Cull", Float) = 2
    }

    // =========================================================================
    //  Universal Render Pipeline
    // =========================================================================
    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "RenderType"     = "Opaque"
            "Queue"          = "Geometry"
            "IgnoreProjector" = "True"
        }
        LOD 200
        Cull [_Cull]

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _MainTex_ST;
            float4 _Color;
            float  _LightmapScale;
            float  _LightmapFloor;
            float  _Cutoff;
            float  _AlphaClip;
            float  _Cull;
        CBUFFER_END
        ENDHLSL

        Pass
        {
            Name "BSPUnlit"
            Tags { "LightMode" = "UniversalForward" }

            ZWrite On
            ZTest LEqual
            Blend One Zero

            HLSLPROGRAM
            #pragma vertex   BspVert
            #pragma fragment BspFrag
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile_fog
            #pragma multi_compile_instancing

            TEXTURE2D(_MainTex);   SAMPLER(sampler_MainTex);
            TEXTURE2D(_Lightmap);  SAMPLER(sampler_Lightmap);

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                float2 uv         : TEXCOORD0;
                float2 uvLM       : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv         : TEXCOORD0;
                float2 uvLM       : TEXCOORD1;
                float  fogFactor  : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings BspVert(Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_TRANSFER_INSTANCE_ID(IN, OUT);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);

                VertexPositionInputs p = GetVertexPositionInputs(IN.positionOS.xyz);
                OUT.positionCS = p.positionCS;
                OUT.uv   = TRANSFORM_TEX(IN.uv, _MainTex);
                OUT.uvLM = IN.uvLM;
                OUT.fogFactor = ComputeFogFactor(p.positionCS.z);
                return OUT;
            }

            half4 BspFrag(Varyings IN) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(IN);

                half4 albedo = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv) * _Color;

                #ifdef _ALPHATEST_ON
                    clip(albedo.a - _Cutoff);
                #endif

                half3 lm  = SAMPLE_TEXTURE2D(_Lightmap, sampler_Lightmap, IN.uvLM).rgb;
                half3 rgb = albedo.rgb * lm * _LightmapScale + _LightmapFloor;

                rgb = MixFog(rgb, IN.fogFactor);
                return half4(rgb, 1.0h);
            }
            ENDHLSL
        }

        // ---- shadow casting so dynamic objects still receive map shadows -----
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }

            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex   ShadowVert
            #pragma fragment ShadowFrag
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            float3 _LightDirection;

            struct SAttr { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; };
            struct SVary { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            SVary ShadowVert(SAttr IN)
            {
                SVary OUT;
                float3 posWS = TransformObjectToWorld(IN.positionOS.xyz);
                float3 nrmWS = TransformObjectToWorldNormal(IN.normalOS);
                float4 cs = TransformWorldToHClip(ApplyShadowBias(posWS, nrmWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    cs.z = min(cs.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    cs.z = max(cs.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                OUT.positionCS = cs;
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                return OUT;
            }

            half4 ShadowFrag(SVary IN) : SV_Target
            {
                #ifdef _ALPHATEST_ON
                    clip(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv).a - _Cutoff);
                #endif
                return 0;
            }
            ENDHLSL
        }

        // ---- depth prepass / depth texture ------------------------------------
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma vertex   DepthVert
            #pragma fragment DepthFrag
            #pragma shader_feature_local_fragment _ALPHATEST_ON

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);

            struct DAttr { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct DVary { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; };

            DVary DepthVert(DAttr IN)
            {
                DVary OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.uv = TRANSFORM_TEX(IN.uv, _MainTex);
                return OUT;
            }

            half4 DepthFrag(DVary IN) : SV_Target
            {
                #ifdef _ALPHATEST_ON
                    clip(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, IN.uv).a - _Cutoff);
                #endif
                return 0;
            }
            ENDHLSL
        }
    }

    // =========================================================================
    //  Built-in render pipeline fallback
    // =========================================================================
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 100
        Cull [_Cull]

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile_fog
            #include "UnityCG.cginc"

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv     : TEXCOORD0;
                float2 uv2    : TEXCOORD1;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv  : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                UNITY_FOG_COORDS(2)
            };

            sampler2D _MainTex;
            sampler2D _Lightmap;
            float4 _MainTex_ST;
            float4 _Color;
            float  _LightmapScale;
            float  _LightmapFloor;
            float  _Cutoff;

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
                #ifdef _ALPHATEST_ON
                    clip(albedo.a - _Cutoff);
                #endif
                fixed3 lm = tex2D(_Lightmap, i.uv2).rgb;
                fixed4 col = fixed4(albedo.rgb * lm * _LightmapScale + _LightmapFloor, 1.0);
                UNITY_APPLY_FOG(i.fogCoord, col);
                return col;
            }
            ENDCG
        }
    }

    Fallback "Unlit/Texture"
}
