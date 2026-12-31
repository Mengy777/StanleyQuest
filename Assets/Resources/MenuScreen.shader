Shader "OfficeQuest/MenuScreen"
{
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Opaque" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = i.uv * 2 - 1;
                float edge = saturate(1 - dot(p * float2(.64, .72), p * float2(.64, .72)));
                float sweep = pow(saturate(1 - abs(frac(i.uv.y - _Time.y * .035) - .5) * 15), 2);
                float scan = cos(i.uv.y * 1250) * .5 + .5;
                float aa = 1 - saturate(fwidth(i.uv.y * 1250));
                float3 color = lerp(float3(.035,.063,.09), float3(.10,.17,.23), edge);
                color += (.012 * sweep + .004 * scan * aa) * float3(.65,.85,1);
                return fixed4(color, 1);
            }
            ENDCG
        }
    }
}
