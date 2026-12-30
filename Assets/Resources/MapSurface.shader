Shader "OfficeQuest/MapSurface"
{
    Properties
    {
        _Color ("Color", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        _BakedMap ("Baked lighting", 2D) = "white" {}
        _BakedST ("Baked UV transform", Vector) = (1,1,0,0)
        _BakedStrength ("Baked strength", Float) = 0
        _Emission ("Emission", Float) = 0
        _Mode ("Surface mode", Float) = 0
        _Cutoff ("Cutoff", Range(0,1)) = .5
        [HideInInspector] _SrcBlend ("Source blend", Float) = 1
        [HideInInspector] _DstBlend ("Destination blend", Float) = 0
        [HideInInspector] _ZWrite ("Depth write", Float) = 1
        [HideInInspector] _Cull ("Culling", Float) = 2
        [HideInInspector] _OffsetFactor ("Depth offset factor", Float) = 0
        [HideInInspector] _OffsetUnits ("Depth offset units", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Blend [_SrcBlend] [_DstBlend]
        ZWrite [_ZWrite]
        Cull [_Cull]
        Offset [_OffsetFactor], [_OffsetUnits]
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"
            sampler2D _MainTex, _BakedMap;
            float4 _MainTex_ST, _BakedST;
            float4 _Color;
            float _BakedStrength, _Emission, _Mode, _Cutoff;
            float4 _ControlRoomLight;
            float _ControlRoomPower;
            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                float2 uv2 : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 bakedUV : TEXCOORD1;
                float3 normal : TEXCOORD2;
                float3 worldPos : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };
            v2f vert(appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.bakedUV = v.uv2 * _BakedST.xy + _BakedST.zw;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }
            float4 frag(v2f i) : SV_Target
            {
                float4 albedo = tex2D(_MainTex, i.uv) * _Color;
                if (_Mode == 1) clip(albedo.a - _Cutoff);
                float3 n = normalize(i.normal);
                float directional = .82 + .12 * saturate(n.y) + .06 * saturate(dot(n, normalize(float3(-.3,.8,-.2))));
                float4 encoded = tex2D(_BakedMap, i.bakedUV);
                float3 irradiance = pow(max(encoded.rgb * encoded.a * 8, 0.0001), 2.2);
                float3 baked = clamp(.26 + irradiance * 1.8, .26, 1.4);
                float3 lighting = directional * lerp(float3(1,1,1), baked, _BakedStrength);
                float3 toLamp = _ControlRoomLight.xyz - i.worldPos;
                float falloff = saturate(1 - dot(toLamp, toLamp) / max(1, _ControlRoomLight.w * _ControlRoomLight.w));
                lighting += _ControlRoomPower * falloff * falloff * float3(.65, .78, .85);
                float3 rgb = albedo.rgb * (lighting + _Emission);
                if (_Mode == 3) rgb *= albedo.a;
                return float4(rgb, albedo.a);
            }
            ENDCG
        }
    }
}
