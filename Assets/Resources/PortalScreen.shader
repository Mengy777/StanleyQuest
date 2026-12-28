Shader "StanleyQuest/PortalScreen"
{
    Properties
    {
        _MainTex ("Portal view", 2D) = "black" {}
        _RightTex ("Right eye view", 2D) = "black" {}
        _ViewportRect ("Viewport rectangle", Vector) = (0, 0, 1, 1)
        _RightViewportRect ("Right eye viewport", Vector) = (0, 0, 1, 1)
        _Stereo ("Stereo", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Back
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float4 screen : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            sampler2D _MainTex, _RightTex;
            float4 _ViewportRect, _RightViewportRect;
            float _Stereo;
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.screen = ComputeNonStereoScreenPos(o.pos);
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 screenUV = i.screen.xy / i.screen.w;
                #if defined(UNITY_SINGLE_PASS_STEREO) || defined(UNITY_STEREO_INSTANCING_ENABLED) || defined(UNITY_STEREO_MULTIVIEW_ENABLED)
                if (_Stereo > 0.5 && unity_StereoEyeIndex == 1)
                {
                    float2 rightUV = (screenUV - _RightViewportRect.xy) / max(_RightViewportRect.zw, 0.0001);
                    return tex2D(_RightTex, saturate(rightUV));
                }
                #endif
                float2 uv = (screenUV - _ViewportRect.xy) / max(_ViewportRect.zw, 0.0001);
                return tex2D(_MainTex, saturate(uv));
            }
            ENDCG
        }
    }
}
