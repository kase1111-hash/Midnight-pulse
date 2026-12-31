// ============================================================================
// Nightflow - Neon Wireframe Shader
// Dark panels with glowing outlines, bright enough to feed the bloom
//
// The lines come from the mesh: WireframeMeshBuilder writes the distance to the
// lines around each triangle (see WireLines.hlsl). There is no geometry stage,
// because WebGL 2 (and Metal) have none. A mesh without that data renders as
// plain panels.
// ============================================================================

Shader "Nightflow/NeonWireframe"
{
    Properties
    {
        [Header(Lines)]
        _WireColor ("Wire Color", Color) = (1, 1, 1, 1)
        _WireThickness ("Wire Thickness (m)", Range(0, 0.1)) = 0.02
        _WirePixels ("Least Wire Thickness (pixels)", Range(0.5, 4)) = 1.5
        _FadeSize ("Wires Dim Where a Pixel Covers (m)", Range(0.005, 1)) = 0.06
        _GlowIntensity ("Glow Intensity", Range(0.5, 8.0)) = 1.5
        _GlowFalloff ("Glow Falloff (1/m)", Range(1, 100)) = 6
        _Halo ("Halo on the Panels", Range(0, 1)) = 0.35

        [Header(Panels)]
        _PanelColor ("Panel Color", Color) = (0.08, 0.08, 0.12, 1)
        _PanelTint ("Wire Color on Panels", Range(0, 1)) = 0.02
        _FillAlpha ("Panel Opacity", Range(0, 1)) = 1

        [Header(Pulse)]
        _PulseSpeed ("Pulse Speed", Range(0, 5)) = 0.5
        _PulseAmount ("Pulse Amount", Range(0, 0.5)) = 0.1
    }

    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Pass
        {
            Name "NeonWireframe"
            Tags { "LightMode" = "UniversalForward" }

            // Premultiplied: lines add light, panels cover what is behind them
            Blend One OneMinusSrcAlpha
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CameraRelative.hlsl"
            #include "WireLines.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 lineDistance : TEXCOORD1;
                float4 lineWidth : TEXCOORD2;
                float4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 color : COLOR;
                float4 lineDistance : TEXCOORD0;
                float4 lineWidth : TEXCOORD1; // The same at all corners of a triangle
                float2 shadeAndFog : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _WireColor;
                float4 _PanelColor;
                float _WireThickness;
                float _WirePixels;
                float _FadeSize;
                float _GlowIntensity;
                float _GlowFalloff;
                float _Halo;
                float _PanelTint;
                float _FillAlpha;
                float _PulseSpeed;
                float _PulseAmount;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);

                output.positionCS = ObjectToClip(input.positionOS.xyz);
                output.color = input.color;
                output.lineDistance = input.lineDistance;
                output.lineWidth = input.lineWidth;

                // Panels facing the sky catch more light, so a body reads as a solid shape
                float up = TransformObjectToWorldNormal(input.normalOS).y;
                output.shadeAndFog = float2(0.35 + 0.65 * saturate(up), ComputeFogFactor(output.positionCS.z));

                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);

                float2 wire = WireLines(input.lineDistance, input.lineWidth,
                                        _WireThickness, _WirePixels, _FadeSize, _GlowFalloff);

                float3 baseColor = input.color.rgb * _WireColor.rgb;
                float pulse = 1.0 + sin(_Time.y * _PulseSpeed * 6.28318) * _PulseAmount;

                // HDR output for bloom
                float3 light = baseColor * (wire.x + wire.y * wire.y * _Halo) * _GlowIntensity * pulse;
                float3 panel = _PanelColor.rgb * input.shadeAndFog.x + baseColor * (_PanelTint * input.shadeAndFog.x);

                float panelCover = saturate(_FillAlpha * input.color.a) * (1.0 - wire.x);
                float alpha = saturate(panelCover + wire.x);
                float3 color = panel * panelCover + light;

                // Fade into atmospheric fog so distant wireframes dissolve into haze
                color = MixFog(color / max(alpha, 1e-3), input.shadeAndFog.y) * alpha;

                // What the haze has swallowed goes altogether. The horizon glows
                // brighter than the fog, so on a hill the far end of the road
                // would stand against it as a dark strip
            #if defined(FOG_LINEAR) || defined(FOG_EXP) || defined(FOG_EXP2)
                float seen = saturate(ComputeFogIntensity(input.shadeAndFog.y) * 50.0);
                color *= seen;
                alpha *= seen;
            #endif

                return half4(color, alpha);
            }

            ENDHLSL
        }

        // Depth-only pass for proper sorting
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }

            ZWrite On
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex DepthOnlyVertex
            #pragma fragment DepthOnlyFragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CameraRelative.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings DepthOnlyVertex(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = ObjectToClip(input.positionOS.xyz);
                return output;
            }

            half4 DepthOnlyFragment(Varyings input) : SV_Target
            {
                return 0;
            }

            ENDHLSL
        }
    }

    FallBack "Universal Render Pipeline/Unlit"
}
