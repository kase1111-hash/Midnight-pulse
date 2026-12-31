// ============================================================================
// Nightflow - Motion Blur Shader
// Streaks the picture along the road's own motion, without a depth texture
// ============================================================================
//
// The wireframe world is drawn as transparent, so there is no depth to read.
// The shape of the road is known instead: a flat road under the camera, barriers
// or tunnel walls at its edges, a ceiling in tunnels. That gives each pixel a
// distance, and with the car's velocity the way it moves on screen: fast close
// to the car, not at all at the horizon or above it, where the skyline is. The
// player's car moves with the camera and stays sharp. Set up and run by
// MotionBlurPass.

Shader "Nightflow/PostProcess/MotionBlur"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off

        Pass
        {
            Name "MotionBlur"

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Random.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            #define MAX_SAMPLES 16

            // Everything below is in the camera's space: x right, y up, z ahead
            float4 _BlurTravel;   // xyz: how far the camera moves while the shutter is open (m); w: which grain
            float4 _BlurUp;       // xyz: the world's up; w: 1 / height above the road
            float4 _BlurSide;     // xyz: the road's right; w: 0 outside, 1 in a tunnel
            float4 _BlurWalls;    // x, y: 1 / distance to the left and right walls; z: 1 / distance to the ceiling; w: how much closer the top of a barrier is than the road behind it
            float4 _BlurLens;     // x, y: focal lengths; z: aspect ratio
            float4 _BlurCar;      // the car on screen: xy centre, zw half size (0 to 1)
            float4 _BlurLimits;   // x: samples; y: longest streak (share of the screen's height); z: softness of the car's edge; w: one pixel (share of the height)

            // 1 on the player's car, 0 away from it
            float OnCar(float2 uv)
            {
                float2 outside = max(abs(uv - _BlurCar.xy) - _BlurCar.zw, 0.0);
                outside.x *= _BlurLens.z;
                return 1.0 - smoothstep(0.0, _BlurLimits.z, length(outside));
            }

            // How far the world moves on screen here (0 to 1)
            float2 ScreenMotion(float2 uv)
            {
                float2 ndc = uv * 2.0 - 1.0;
                float3 ray = float3(ndc / _BlurLens.xy, 1.0);

                float up = dot(ray, _BlurUp.xyz);
                float side = dot(ray, _BlurSide.xyz);
                float road = max(-up, 0.0) * _BlurUp.w;
                float ceiling = max(up, 0.0) * _BlurWalls.z;
                float walls = side < 0.0 ? -side * _BlurWalls.x : side * _BlurWalls.y;
                // Outside, nothing stands at the edge above the barriers
                walls = lerp(min(walls, road * _BlurWalls.w), walls, _BlurSide.w);
                float closeness = max(max(road, ceiling), walls);   // 1 / distance

                return 0.5 * closeness * (ndc * _BlurTravel.z - _BlurLens.xy * _BlurTravel.xy);
            }

            // A pixel that is not a number would spread along every streak that
            // crosses it, and the glow would make a white ball of that
            bool IsNoColor(float3 color)
            {
                return AnyIsNaN(color) || AnyIsInf(color);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 sharp = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
                if (IsNoColor(sharp.rgb))
                    sharp.rgb = 0.0;

                float2 motion = ScreenMotion(uv) * (1.0 - OnCar(uv));
                float streak = length(motion * float2(_BlurLens.z, 1.0));
                if (streak < _BlurLimits.w)
                    return sharp;
                motion *= min(1.0, _BlurLimits.y / streak);

                // A different start for each pixel turns the steps between the
                // samples into fine grain
                float jitter = InterleavedGradientNoise(input.positionCS.xy, (int)_BlurTravel.w);
                int count = clamp((int)_BlurLimits.x, 2, MAX_SAMPLES);
                float3 sum = sharp.rgb * 0.001;
                float total = 0.001;
                for (int i = 0; i < count; i++)
                {
                    float2 at = uv + motion * ((i + jitter) / count - 0.5);
                    float weight = 1.0 - OnCar(at);   // the car leaves no trail
                    sum += SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, at, 0).rgb * weight;
                    total += weight;
                }

                float3 blurred = sum / total;
                return half4(IsNoColor(blurred) ? sharp.rgb : blurred, sharp.a);
            }
            ENDHLSL
        }
    }

    Fallback Off
}
