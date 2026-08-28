// -----------------------------------------------------------------------------
//  CS16Importer/GradientSky
//  Fallback skybox for maps whose worldspawn carries no 'skyname', or whose
//  gfx/env/<skyname>{ft,bk,lf,rt,up,dn} files are missing. Three-stop vertical
//  gradient (ground -> horizon -> zenith) so a map never falls back to Unity's
//  stock procedural sky.
//
//  SubShader 1 : Universal Render Pipeline (Unity 6 / URP 17)
//  SubShader 2 : Built-in render pipeline fallback
// -----------------------------------------------------------------------------
Shader "CS16Importer/GradientSky"
{
    Properties
    {
        _ZenithColor  ("Zenith", Color)                    = (0.10, 0.13, 0.22, 1)
        _HorizonColor ("Horizon", Color)                   = (0.38, 0.42, 0.50, 1)
        _GroundColor  ("Ground", Color)                    = (0.06, 0.06, 0.07, 1)
        _HorizonSharp ("Horizon Sharpness", Range(0.5, 12)) = 2.5
        _Exposure     ("Exposure", Range(0, 4))            = 1.0
    }

    // =========================================================================
    //  Universal Render Pipeline
    // =========================================================================
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Background" "Queue" = "Background" "PreviewType" = "Skybox" }
        Cull Off  ZWrite Off  ZTest LEqual

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes { float4 positionOS : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings   { float4 positionCS : SV_POSITION; float3 dirWS : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            CBUFFER_START(UnityPerMaterial)
                half4 _ZenithColor;
                half4 _HorizonColor;
                half4 _GroundColor;
                half  _HorizonSharp;
                half  _Exposure;
            CBUFFER_END

            Varyings vert (Attributes IN)
            {
                Varyings OUT = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(IN);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(OUT);
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                OUT.dirWS      = IN.positionOS.xyz;
                return OUT;
            }

            half4 frag (Varyings IN) : SV_Target
            {
                float  y = normalize(IN.dirWS).y;
                // pow() on the absolute value keeps the falloff symmetric about the
                // horizon; sign() then picks which side to blend toward.
                half   t = (half)(pow(abs(y), 1.0 / _HorizonSharp));
                half3  c = y >= 0 ? lerp(_HorizonColor.rgb, _ZenithColor.rgb, t)
                                  : lerp(_HorizonColor.rgb, _GroundColor.rgb, t);
                return half4(c * _Exposure, 1);
            }
            ENDHLSL
        }
    }

    // =========================================================================
    //  Built-in render pipeline fallback
    // =========================================================================
    SubShader
    {
        Tags { "RenderType" = "Background" "Queue" = "Background" "PreviewType" = "Skybox" }
        Cull Off  ZWrite Off  ZTest LEqual

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; };
            struct v2f     { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            fixed4 _ZenithColor, _HorizonColor, _GroundColor;
            half   _HorizonSharp, _Exposure;

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float y = normalize(i.dir).y;
                half  t = (half)(pow(abs(y), 1.0 / _HorizonSharp));
                half3 c = y >= 0 ? lerp(_HorizonColor.rgb, _ZenithColor.rgb, t)
                                 : lerp(_HorizonColor.rgb, _GroundColor.rgb, t);
                return fixed4(c * _Exposure, 1);
            }
            ENDCG
        }
    }

    Fallback Off
}
