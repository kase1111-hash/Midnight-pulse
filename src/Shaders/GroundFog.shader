// ============================================================================
// Nightflow - Ground Fog Shader
// Layered fog planes with animated smoke noise and per-vertex opacity
// Used by GroundFogRenderer; vertex color carries tint + distance-faded alpha,
// and the renderer supplies the smoke as a tiling texture. The layers cover
// half the screen several times over, so the fragment work is kept to two
// texture samples.
// ============================================================================

Shader "Nightflow/GroundFog"
{
    Properties
    {
        [NoScaleOffset] _NoiseTex ("Smoke Noise (tiling)", 2D) = "gray" {}
        _NoiseScale ("Noise Scale (world units)", Range(0.001, 0.2)) = 0.03
        _NoiseSpeed ("Noise Drift Speed", Range(0, 2)) = 0.25
        _DensityBoost ("Density Boost", Range(0.5, 3)) = 1.4
        _NoiseContrast ("Noise Contrast", Range(0.5, 3)) = 1.2
        _NeonTint ("Neon Tint Color", Color) = (0.15, 0.35, 0.5, 0.25)
    }

    SubShader
    {
        // After the road and the cars, which write depth; before every glow
        Tags
        {
            "RenderType" = "Transparent"
            "Queue" = "Transparent+10"
            "RenderPipeline" = "UniversalPipeline"
            "IgnoreProjector" = "True"
        }

        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off

        Pass
        {
            Name "GroundFog"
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
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float4 noiseUV : TEXCOORD0;
                float fogFactor : TEXCOORD1;
                float4 color : COLOR;
            };

            // Cells of the coarsest octave across the noise texture
            // (NoiseCells in GroundFogRenderer)
            #define NOISE_CELLS 4.0

            TEXTURE2D(_NoiseTex);
            SAMPLER(sampler_NoiseTex);

            CBUFFER_START(UnityPerMaterial)
                float _NoiseScale;
                float _NoiseSpeed;
                float _DensityBoost;
                float _NoiseContrast;
                float4 _NeonTint;
            CBUFFER_END

            Varyings vert(Attributes input)
            {
                Varyings output;

                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.positionCS = TransformWorldToHClip(positionWS);
                output.fogFactor = ComputeFogFactor(output.positionCS.z);
                output.color = input.color;

                // World-space smoke, so it stays put while the layers travel with
                // the camera. The height offset gives every layer its own pattern.
                float time = _Time.y * _NoiseSpeed;
                float2 cell = positionWS.xz * _NoiseScale + input.positionOS.y * 1.7;
                output.noiseUV.xy = (cell + float2(time * 0.35, time * 0.2)) / NOISE_CELLS;

                // Counter-scrolling finer pattern breaks up visible repetition
                output.noiseUV.zw = (cell.yx * 2.7 - float2(time * 0.5, time * 0.3)) / NOISE_CELLS;

                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float smoke = SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, input.noiseUV.xy).r;
                smoke += SAMPLE_TEXTURE2D(_NoiseTex, sampler_NoiseTex, input.noiseUV.zw).r * 0.5;
                smoke = saturate(pow(smoke / 1.5 * 1.6, _NoiseContrast));

                // Vertex alpha carries layer density and distance fades
                float alpha = saturate(input.color.a * smoke * _DensityBoost);

                // Neon tint rises where the smoke is thickest, catching nearby light
                float3 fogRgb = input.color.rgb + _NeonTint.rgb * _NeonTint.a * smoke;

                // Distant fog planes converge on the global fog color
                fogRgb = MixFog(fogRgb, input.fogFactor);

                return half4(fogRgb, alpha);
            }

            ENDHLSL
        }
    }

    FallBack Off
}
