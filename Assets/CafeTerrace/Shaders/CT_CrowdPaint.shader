Shader "InnerFrame/CafeTerrace/CrowdPaint"
{
    Properties
    {
        [MainTexture] _BaseMap ("Painted colour", 2D) = "white" {}
        [MainColor] _BaseColor ("Costume tint", Color) = (1,1,1,1)
        _Lamp ("Lamp position and falloff radius in world metres", Vector) = (0,2,0,4)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                float4 _Lamp;
            CBUFFER_END
            struct Attributes
            {
                float3 positionOS : POSITION;
                half3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 light : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            Varyings vert(Attributes input)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                float3 position = TransformObjectToWorld(input.positionOS);
                half3 normal = TransformObjectToWorldNormal(input.normalOS);
                float3 toLamp = _Lamp.xyz - position;
                float distanceSq = max(dot(toLamp,toLamp),0.001);
                half lampFacing = saturate((dot(normal,toLamp * rsqrt(distanceSq)) + 0.18) / 1.18);
                half falloff = rcp(1.0 + distanceSq / (_Lamp.w * _Lamp.w));
                half skyFacing = saturate(dot(normal,half3(.64,.68,-.36)) * .65 + .35);
                o.light = half3(.22,.25,.36) + skyFacing * half3(.46,.56,.79)
                    + falloff * (.11 + 1.65 * lampFacing) * half3(1.55,.98,.43);
                o.positionCS = TransformWorldToHClip(position);
                o.uv = TRANSFORM_TEX(input.uv,_BaseMap);
                return o;
            }
            half4 frag(Varyings input) : SV_Target
            {
                half3 paint = SAMPLE_TEXTURE2D(_BaseMap,sampler_BaseMap,input.uv).rgb;
                return half4(paint * _BaseColor.rgb * input.light,1);
            }
            ENDHLSL
        }
    }
}
