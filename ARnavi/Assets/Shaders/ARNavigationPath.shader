Shader "Custom/ARNavigationPath_v1.1"
{
    Properties
    {
        _MainTex ("Arrow Texture", 2D) = "white" {}
        _Color ("Tint Color", Color) = (0, 1, 0, 1)
        _ScrollSpeed ("Scroll Speed", Float) = 1.0
        _EmissionPower ("Emission Power", Range(1, 10)) = 2.0
        
        _FadeStart ("Fade Start Distance", Float) = 2.0
        _FadeEnd ("Fade End Distance", Float) = 10.0
        _ViewAngleFadePower ("View Angle Fade Power", Range(0, 5)) = 2.0
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent+1" "RenderPipeline" = "UniversalPipeline" }
        LOD 100

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode"="UniversalForward" }

            Blend SrcAlpha One 
            ZWrite Off
            ZTest Always // 路面埋まり防止のため常時描画
            Offset -1, -1 // ただし手前に出す

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
                float3 normalOS : NORMAL;
            };

            struct Varyings
            {
                float2 uv : TEXCOORD0;
                float4 positionCS : SV_POSITION;
                float3 positionWS : TEXCOORD1;
                float3 normalWS : NORMAL;
            };

            sampler2D _MainTex;
            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                float4 _Color;
                float _ScrollSpeed;
                float _EmissionPower;
                float _FadeStart;
                float _FadeEnd;
                float _ViewAngleFadePower;
            CBUFFER_END

            Varyings vert (Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.positionWS = TransformObjectToWorld(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                output.uv.y -= _Time.y * _ScrollSpeed;
                return output;
            }

            half4 frag (Varyings input) : SV_Target
            {
                half4 texColor = tex2D(_MainTex, input.uv);
                
                // 距離フェード
                float dist = distance(GetCameraPositionWS(), input.positionWS);
                float distFade = 1.0 - smoothstep(_FadeStart, _FadeEnd, dist);
                
                // 視線角フェード (フレネル的な処理：真上から見ると濃く、浅い角度だと薄く)
                float3 viewDir = normalize(GetCameraPositionWS() - input.positionWS);
                float angleDot = abs(dot(viewDir, input.normalWS)); // 床面(Up)と視線の内積
                float angleFade = pow(angleDot, _ViewAngleFadePower);

                half alpha = texColor.a * _Color.a * distFade * angleFade;
                
                return half4(texColor.rgb * _Color.rgb * _EmissionPower, alpha);
            }
            ENDHLSL
        }
    }
}
