Shader "OfficeQuest/HandSkin"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _Smoothness ("Smoothness", Range(0,1)) = 0.3
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard noforwardadd
        #pragma target 3.0
        fixed4 _Color;
        half _Smoothness;
        struct Input { float3 worldPos; };
        void surf(Input input, inout SurfaceOutputStandard output)
        {
            output.Albedo = _Color.rgb;
            output.Smoothness = _Smoothness;
            output.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
