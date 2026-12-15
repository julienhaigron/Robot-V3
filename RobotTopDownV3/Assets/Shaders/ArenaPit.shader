Shader "Arena/Pit"
{
    Properties
    {
        _TopColor ("Top color", Color) = (0.298, 0.337, 0.369, 1)
        _MidColor ("Mid color", Color) = (0.114, 0.137, 0.153, 1)
        _MidAt ("Mid at (share of fade)", Range(0.05, 0.95)) = 0.4
        _FadeDepth ("Depth to black", Range(0.1, 6)) = 1.6
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" }
        LOD 100

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "UnityCG.cginc"

            fixed4 _TopColor;
            fixed4 _MidColor;
            half _MidAt;
            half _FadeDepth;
            float _ArenaFloorY;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float worldY : TEXCOORD0;
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.worldY = mul(unity_ObjectToWorld, v.vertex).y;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float t = saturate((_ArenaFloorY - i.worldY) / _FadeDepth);
                fixed3 color = t < _MidAt ? lerp(_TopColor.rgb, _MidColor.rgb, t / _MidAt) : lerp(_MidColor.rgb, fixed3(0, 0, 0), (t - _MidAt) / (1.0 - _MidAt));
                return fixed4(color, 1.0);
            }
            ENDCG
        }
    }
}
