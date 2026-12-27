Shader "OfficeQuest/MapInvisible"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass { ColorMask 0 ZWrite Off Cull Off }
    }
}
