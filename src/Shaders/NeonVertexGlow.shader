// ============================================================================
// Nightflow - Neon Vertex Glow Shader
// Unlit vertex color for the night backdrop: city windows, stars and moon
// (additive), and the building silhouettes (opaque). Meshes bake color and
// alpha per vertex.
//
// Stars twinkle and windows switch on and off in the vertex shader, so the
// backdrop meshes never have to be rebuilt or uploaded again. TEXCOORD0 holds
// a random phase (0-1) in x and a twinkle rate (radians/second) in y, equal on
// all four corners of a quad. Leave it out when both effects are off.
// ============================================================================

Shader "Nightflow/NeonVertexGlow"
{
    Properties
    {
        _Intensity ("Glow Intensity", Range(0.1, 8)) = 1.5
        _FogInfluence ("Fog Influence", Range(0, 1)) = 0.35

        [Header(Animation)]
        _TwinkleAmount ("Twinkle Amount", Range(0, 1)) = 0
        _BlinkInterval ("Blink Interval (seconds, 0 = steady)", Float) = 0
        _LitRatio ("Lit Ratio", Range(0, 1)) = 1

        // Additive by default; the silhouettes switch these to opaque
        [HideInInspector] _SrcBlend ("Source Blend", Float) = 5
        [HideInInspector] _DstBlend ("Destination Blend", Float) = 1
        [HideInInspector] _ZWrite ("Depth Write", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Blend [_SrcBlend] [_DstBlend]
        ZWrite [_ZWrite]
        Cull Off

        Pass
        {
            Name "NeonVertexGlow"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float4 color : COLOR;
                float2 animation : TEXCOORD0; // x = phase, y = twinkle rate
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float fogFactor : TEXCOORD0;
            };

            CBUFFER_START(UnityPerMaterial)
                float _Intensity;
                float _FogInfluence;
                float _TwinkleAmount;
                float _BlinkInterval;
                float _LitRatio;
            CBUFFER_END

            float Hash(float2 p)
            {
                float3 p3 = frac(float3(p.xyx) * 0.1031);
                p3 += dot(p3, p3.yzx + 33.33);
                return frac((p3.x + p3.y) * p3.z);
            }

            Varyings vert(Attributes input)
            {
                Varyings output;

                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.color = input.color;
                output.fogFactor = ComputeFogFactor(output.positionCS.z);

                output.color.a *= 1.0 + _TwinkleAmount *
                    sin(_Time.y * input.animation.y + input.animation.x * 6.28318);

                // Every quad draws a new on/off state once per interval, each at
                // its own moment. Dark ones collapse outside the clip volume, so
                // they cost no fill.
                if (_BlinkInterval > 0.0)
                {
                    float slot = floor(_Time.y / _BlinkInterval + input.animation.x);
                    if (Hash(float2(input.animation.x * 4096.0, slot)) > _LitRatio)
                    {
                        output.positionCS = float4(2.0, 2.0, 2.0, 1.0);
                    }
                }

                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float3 color = input.color.rgb * _Intensity;

                // Partial fog: backdrop glows dim into the haze but stay
                // visible as soft halos - city lights seen through fog.
                // _FogInfluence 0 = ignore fog (moon), 1 = full fog (near FX)
                float3 fogged = MixFogColor(color, half3(0, 0, 0), input.fogFactor);
                color = lerp(color, fogged, _FogInfluence);

                return half4(color, input.color.a);
            }

            ENDHLSL
        }
    }

    FallBack Off
}
