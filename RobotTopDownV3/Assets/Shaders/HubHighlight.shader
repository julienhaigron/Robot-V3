Shader "RTD/HubHighlight"
{
	Properties
	{
		_RimPower ("Rim power", Float) = 2.4
		_Fill ("Fill", Range(0, 1)) = .1
		_LineDensity ("Scan lines per unit", Float) = 160
		_LineSpeed ("Scan line speed", Float) = 1.5
		_LineStrength ("Scan line strength", Range(0, 1)) = .35
	}

	SubShader
	{
		Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

		Pass
		{
			Blend One One
			ZWrite Off
			ZTest LEqual
			Offset -1, -1
			Cull Back

			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#include "UnityCG.cginc"

			float4 _HubHighlightColor;
			float _RimPower;
			float _Fill;
			float _LineDensity;
			float _LineSpeed;
			float _LineStrength;

			struct v2f
			{
				float4 pos : SV_POSITION;
				float3 normal : TEXCOORD0;
				float3 world : TEXCOORD1;
			};

			v2f vert ( appdata_base v )
			{
				v2f o;
				o.pos = UnityObjectToClipPos(v.vertex);
				o.normal = UnityObjectToWorldNormal(v.normal);
				o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
				return o;
			}

			float4 frag ( v2f i ) : SV_Target
			{
				float3 view = normalize(_WorldSpaceCameraPos - i.world);
				float rim = pow(1 - saturate(abs(dot(normalize(i.normal), view))), _RimPower);
				float lines = 1 - _LineStrength + _LineStrength * step(.5, frac(i.world.y * _LineDensity - _Time.y * _LineSpeed));
				return float4(_HubHighlightColor.rgb * (rim + _Fill * lines), 1);
			}
			ENDCG
		}
	}
}
