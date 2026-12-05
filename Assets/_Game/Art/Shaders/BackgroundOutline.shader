Shader "Hidden/DeliveryRider/BackgroundOutline"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            ZWrite Off ZTest Always Cull Off
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
            TEXTURE2D_X(_BackgroundMask);
            float _OutlineStrength;
            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                float2 uv = input.texcoord;
                half4 color = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv);
                if (SAMPLE_TEXTURE2D_X(_BackgroundMask, sampler_PointClamp, uv).r < 0.5) return color;
                float2 pixel = rcp(_ScaledScreenParams.xy) * lerp(0.65,1.5,_OutlineStrength);
                float depth = LinearEyeDepth(SampleSceneDepth(uv), _ZBufferParams);
                float3 normal = SampleSceneNormals(uv);
                float edge = 0;
                const float2 directions[4] = { float2(1,0),float2(-1,0),float2(0,1),float2(0,-1) };
                [unroll] for (int i = 0; i < 4; i++)
                {
                    float2 nearUV = saturate(uv + pixel * directions[i]);
                    float nearDepth = LinearEyeDepth(SampleSceneDepth(nearUV), _ZBufferParams);
                    float depthEdge = smoothstep(0.003,0.018,abs(depth-nearDepth)/max(depth,0.1));
                    float normalEdge = smoothstep(0.14,0.65,1.0-saturate(dot(normal,SampleSceneNormals(nearUV))));
                    half3 neighbor = SAMPLE_TEXTURE2D_X(_BlitTexture,sampler_LinearClamp,nearUV).rgb;
                    float colorEdge = smoothstep(0.09,0.32,length(color.rgb-neighbor)) * 0.28;
                    edge = max(edge,max(depthEdge,max(normalEdge*0.75,colorEdge)));
                }
                color.rgb = lerp(color.rgb,half3(0.035,0.055,0.060),edge*_OutlineStrength*0.78);
                return color;
            }
            ENDHLSL
        }
    }
}
