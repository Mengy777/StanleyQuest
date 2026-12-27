Shader "OfficeQuest/HandSkin"
{
    Properties
    {
        _MainTex ("Skin color", 2D) = "white" {}
        _BumpMap ("Skin normal", 2D) = "bump" {}
        _Tint ("Tint", Color) = (1,1,1,1)
        _Smoothness ("Smoothness", Range(0,1)) = 0.28
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard noforwardadd
        #pragma target 3.0
        sampler2D _MainTex;
        sampler2D _BumpMap;
        fixed4 _Tint;
        half _Smoothness;
        struct Input { float2 uv_MainTex; float2 uv_BumpMap; };
        void surf(Input input, inout SurfaceOutputStandard output)
        {
            output.Albedo = tex2D(_MainTex, input.uv_MainTex).rgb * _Tint.rgb;
            output.Normal = UnpackNormal(tex2D(_BumpMap, input.uv_BumpMap));
            output.Smoothness = _Smoothness;
            output.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
