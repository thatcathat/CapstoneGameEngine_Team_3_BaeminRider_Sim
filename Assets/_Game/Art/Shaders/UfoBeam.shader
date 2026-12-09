Shader "DeliveryRider/UfoBeam"
{
    Properties
    {
        [HDR] _Tint("Tint", Color) = (0.25,1,0.75,0.24)
        _Strength("Strength", Float) = 1
        _Capture("Capture progress", Range(0,1)) = 0
        _Mode("Ground footprint", Float) = 0
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="UniversalForward" }
            Blend SrcAlpha One
            ZWrite Off ZTest LEqual Cull Off
            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "CurvedWorld.hlsl"
            CBUFFER_START(UnityPerMaterial)
            half4 _Tint;
            float _Strength, _Mode, _Capture;
            CBUFFER_END
            struct Attributes { float4 positionOS:POSITION; float2 uv:TEXCOORD0; };
            struct Varyings { float4 positionCS:SV_POSITION; float2 uv:TEXCOORD0; };
            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(CurvedWorldBendObject(input.positionOS.xyz));
                output.uv = input.uv;
                return output;
            }
            half4 Frag(Varyings input):SV_Target
            {
                float alpha;
                if (_Mode > 0.5)
                {
                    float r = length(input.uv * 2 - 1);
                    float disc = saturate(1 - r) * 0.45;
                    float ring = exp(-abs(r - 0.87) * 55);
                    alpha = (disc + ring) * (1 - smoothstep(0.97, 1, r));
                }
                else
                {
                    float wave = 0.82 + 0.18 * sin(input.uv.y * 30 - _Time.y * 7);
                    float stripes = 0.86 + 0.14 * sin(input.uv.x * 37.7 + _Time.y * 0.8);
                    alpha = wave * stripes * smoothstep(0, 0.04, input.uv.y) * (1 - smoothstep(0.85, 1, input.uv.y));
                }
                float pulse = 1 + _Capture * 0.12 * sin(_Time.y * lerp(5, 14, _Capture));
                half3 tint = lerp(_Tint.rgb, _Tint.rgb + half3(0.65, 0.65, 0.5), _Capture);
                return half4(tint * pulse, _Tint.a * saturate(alpha * _Strength));
            }
            ENDHLSL
        }
    }
}
