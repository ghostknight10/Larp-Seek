Shader "Hidden/LarpSeek/RetroScreen"
{
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" }
        ZWrite Off Cull Off ZTest Always

        Pass
        {
            Name "RetroDither"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _ColorLevels;      // per-channel levels, e.g. (32, 64, 32) = R5G6B5
            float _DitherStrength;
            float _ScanlineIntensity;

            static const float kBayer4[16] =
            {
                 0.0,  8.0,  2.0, 10.0,
                12.0,  4.0, 14.0,  6.0,
                 3.0, 11.0,  1.0,  9.0,
                15.0,  7.0, 13.0,  5.0
            };

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half4 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, input.texcoord);

                uint2 p = (uint2)input.positionCS.xy;
                float threshold = (kBayer4[(p.y & 3u) * 4u + (p.x & 3u)] + 0.5) / 16.0 - 0.5;

                float3 rgb = saturate(col.rgb);
                #if !UNITY_COLORSPACE_GAMMA
                rgb = LinearToSRGB(rgb);
                #endif

                float3 steps = max(_ColorLevels.rgb - 1.0, 1.0);
                rgb = floor(rgb * steps + 0.5 + threshold * _DitherStrength) / steps;

                if ((p.y & 1u) == 1u)
                    rgb *= 1.0 - _ScanlineIntensity;

                rgb = saturate(rgb);
                #if !UNITY_COLORSPACE_GAMMA
                rgb = SRGBToLinear(rgb);
                #endif

                return half4(rgb, col.a);
            }
            ENDHLSL
        }

        // Pass 1: Seeker vision. Distance-driven pixelation + fog: near objects are crisp, further
        // ones break into ever bigger pixel blocks and sink into dark fog, so the scene "resolves"
        // from thick pixels to real detail as the Seeker walks closer.
        Pass
        {
            Name "SeekerVision"

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment FragVision

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            TEXTURE2D_X_FLOAT(_SeekerDepth);
            float4 _VisionTexel;    // (1/w, 1/h, w, h) of the target
            float4 _VisionParams;   // x = sharp until (m), y = max pixelation at (m), z = fog start (m), w = fog full (m)
            float4 _VisionFogColor;
            float _VisionMaxBlock;  // biggest pixel block, in target pixels

            float EyeDepthAt(float2 uv)
            {
                float raw = SAMPLE_TEXTURE2D_X_LOD(_SeekerDepth, sampler_PointClamp, uv, 0).r;
                return LinearEyeDepth(raw, _ZBufferParams);
            }

            float BlockForDepth(float d)
            {
                float t = saturate((d - _VisionParams.x) / max(0.001, _VisionParams.y - _VisionParams.x));
                // Stepped sizes read as deliberate retro "LOD" bands instead of a smear.
                return max(1.0, floor(lerp(1.0, _VisionMaxBlock, t * t) + 0.5));
            }

            half4 FragVision(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 px = input.texcoord * _VisionTexel.zw;

                // Probe depth at the centre of the coarsest cell so a whole block agrees on its size.
                float2 coarse = (floor(px / _VisionMaxBlock) + 0.5) * _VisionMaxBlock;
                float block = BlockForDepth(EyeDepthAt(coarse * _VisionTexel.xy));

                float2 snapped = (floor(px / block) + 0.5) * block;
                float2 suv = clamp(snapped * _VisionTexel.xy, 0.0, 1.0);
                half4 col = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_PointClamp, suv, 0);

                float d = EyeDepthAt(suv);
                float fog = smoothstep(_VisionParams.z, _VisionParams.w, d);
                col.rgb = lerp(col.rgb, _VisionFogColor.rgb, fog);
                return col;
            }
            ENDHLSL
        }
    }
    Fallback Off
}
