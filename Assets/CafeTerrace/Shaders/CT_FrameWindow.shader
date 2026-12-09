// Cafe Terrace: the picture in the perspective frame's opening ("The Little Window"). Unlit, URP, single-pass
// instanced stereo safe.
// The picture is not pasted on the quad. Each pixel asks: looking from this eye through this point of the opening,
// which way am I looking, and what did the painter's eye see that way? _BaseMap is the scene rendered from the
// painter's eye (CT_Shots, the layout's "painting" view); the three _Painter vectors are that view's axes in the
// world and _TanHalfFov / _Aspect its field of view. So from the painter's own spot every pixel lies on the piece
// of the square it shows, however far the frame is held, and from anywhere else it slides against the square.
// CT_PerspectiveFrame sets the view and _Alpha, and _Found: the gold inner edge, drawn while the visitor looks from
// the found place. The edge is measured in metres of the opening (_OpeningSize, the quad at scale 1), so it is the
// same width on all four sides of the 24 x 32 cm opening.
Shader "InnerFrame/CafeTerrace/FrameWindow"
{
    Properties
    {
        _BaseMap ("The square from the painter's eye", 2D) = "black" {}
        _Alpha ("Alpha", Range(0, 1)) = 0
        _PainterRight ("Painter's view: right (world)", Vector) = (1, 0, 0, 0)
        _PainterUp ("Painter's view: up (world)", Vector) = (0, 1, 0, 0)
        _PainterForward ("Painter's view: forward (world)", Vector) = (0, 0, 1, 0)
        _TanHalfFov ("tan(vertical field of view / 2)", Float) = 0.637
        _Aspect ("Picture width / height", Float) = 0.8
        _EdgeFade ("Soft edge, as a share of the picture", Range(0.001, 0.2)) = 0.04
        _Found ("Found: the gold inner edge, 0 to 1", Range(0, 1)) = 0
        _EdgeColor ("Gold of the inner edge", Color) = (1, 0.78, 0.32, 1)
        _EdgeWidth ("Inner edge width, metres of the opening at scale 1", Float) = 0.006
        _OpeningSize ("The opening, metres at scale 1 (x, y)", Vector) = (0.24, 0.32, 0, 0)
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent" "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Name "FrameWindow"
            Tags { "LightMode" = "UniversalForward" }
            Cull Back        // only the holder's side shows the picture
            ZWrite Off
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                float4 _PainterRight, _PainterUp, _PainterForward;
                half _Alpha, _TanHalfFov, _Aspect, _EdgeFade;
                half4 _EdgeColor;
                float4 _OpeningSize;
                half _Found, _EdgeWidth;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD0;
                float2 quadUV : TEXCOORD1;   // where on the opening: for the gold edge
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(o.positionWS);
                o.quadUV = v.uv;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 look = i.positionWS - GetCameraPositionWS();   // this eye's, in stereo
                float3 inView = float3(dot(look, _PainterRight.xyz), dot(look, _PainterUp.xyz), dot(look, _PainterForward.xyz));
                float ahead = max(inView.z, 1e-4);
                float2 uv = inView.xy / ahead / float2(_TanHalfFov * _Aspect, _TanHalfFov) * 0.5 + 0.5;
                float2 fromEdge = min(uv, 1.0 - uv);
                half inside = saturate(min(fromEdge.x, fromEdge.y) / _EdgeFade) * step(1e-4, inView.z);
                half3 col = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, saturate(uv)).rgb;
                // the gold inner edge: metres from the nearest side of the opening, antialiased over one pixel
                float2 side = min(i.quadUV, 1.0 - i.quadUV) * _OpeningSize.xy;
                float d = min(side.x, side.y);
                half edge = saturate((_EdgeWidth - d) / max(fwidth(d), 1e-6) + 0.5) * _Found;
                return half4(lerp(col, _EdgeColor.rgb, edge), max(_Alpha * inside, edge));
            }
            ENDHLSL
        }
    }
}
