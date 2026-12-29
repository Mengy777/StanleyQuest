Shader "StanleyQuest/FreedomSky"
{
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 direction : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.direction = v.vertex.xyz;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.direction);
                float3 horizon = float3(.68, .79, .83);
                float3 sky = lerp(horizon, float3(.20, .43, .69), pow(saturate(d.y), .55));
                sky = lerp(sky, float3(.40, .49, .53), saturate(-d.y * 2));
                float sun = pow(saturate(dot(d, normalize(float3(-.4, .55, .7)))), 160);
                return fixed4(sky + sun * float3(.35, .29, .18), 1);
            }
            ENDCG
        }
    }
}
