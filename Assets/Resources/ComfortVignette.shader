Shader "OfficeQuest/ComfortVignette"
{
    Properties
    {
        _Strength ("Edge darkness", Range(0,1)) = 0
        _Fade ("Transition", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Overlay-10" "RenderType"="Transparent" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest Always
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            float _Strength, _Fade;
            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = float4(v.vertex.xy * 2, 0, 1);
                o.uv = v.uv;
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float2 p = (i.uv - .5) * 2;
                float edge = smoothstep(.47, 1.12, length(p));
                return fixed4(0, 0, 0, max(_Fade, edge * _Strength));
            }
            ENDCG
        }
    }
}
