Shader "OfficeQuest/MonitorDisplay"
{
    Properties
    {
        _Phase ("Screen phase", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Phase;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 uv = saturate(i.uv);
                float grid = max(1 - step(.035, frac(uv.x * 12)),
                                 1 - step(.035, frac(uv.y * 8)));
                float wave = .48 + .15 * sin(uv.x * 25 + _Time.y * 1.4 + _Phase);
                float trace = 1 - smoothstep(.006, .018, abs(uv.y - wave));
                float bars = (1 - step(.65, frac(uv.x * 19 + _Phase))) *
                             step(.12, uv.y) * (1 - step(.19, uv.y));
                float scan = .90 + .10 * sin(uv.y * 420);
                float edge = saturate(1.7 - dot(uv - .5, uv - .5) * 1.3);
                float3 color = float3(.015, .065, .075) +
                    float3(.03, .19, .20) * grid + float3(.20, .83, .64) * (trace + bars);
                return fixed4(color * scan * edge, 1);
            }
            ENDCG
        }
    }
}
