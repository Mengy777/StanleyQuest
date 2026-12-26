Shader "OfficeQuest/MenuGrade"
{
    Properties { _MainTex ("Office render", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            fixed4 frag(v2f_img i) : SV_Target
            {
                float3 c = tex2D(_MainTex, i.uv).rgb;
                float edge = lerp(.012, 1.0, smoothstep(.42, .82, i.uv.x));
                c = c * float3(1.0, 1.14, 1.24) * edge + float3(.001, .004, .009);
                return float4(c, 1);
            }
            ENDCG
        }
    }
}
