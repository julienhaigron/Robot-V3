// Every energy effect of the game: the shapes are drawn here, not painted, so a colour is all it takes to give them to a faction.
Shader "RTD/EnergyFX"
{
	Properties
	{
		[Enum(Glow, 0, Streak, 1, Ring, 2, Star, 3, Hex, 4, Solid, 5, Wave, 6)] _Shape ("Shape", Float) = 0
		[HDR] _Color ("Tint", Color) = (1, 1, 1, 1)
		_Power ("Power", Range(0, 8)) = 1.6
		_Core ("White core", Range(0, 1)) = .6
		_Width ("Line width", Range(.005, .5)) = .08
		_Angle ("Wave half angle", Range(0, 180)) = 180
	}

	SubShader
	{
		Tags { "Queue" = "Transparent+20" "RenderType" = "Transparent" "IgnoreProjector" = "True" "PreviewType" = "Plane" }
		Blend One One
		ZWrite Off
		Cull Off
		ColorMask RGB

		Pass
		{
			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma multi_compile_particles
			#include "UnityCG.cginc"

			float _Shape, _Power, _Core, _Width, _Angle;
			half4 _Color;

			struct appdata
			{
				float4 vertex : POSITION;
				float3 normal : NORMAL;
				float4 color : COLOR;
				float2 uv : TEXCOORD0;
			};

			struct v2f
			{
				float4 pos : SV_POSITION;
				float4 color : COLOR;
				float2 uv : TEXCOORD0;
				float facing : TEXCOORD1;
			};

			v2f vert ( appdata v )
			{
				v2f o;
				o.pos = UnityObjectToClipPos(v.vertex);
				o.color = v.color;
				o.uv = v.uv;
				o.facing = abs(dot(normalize(ObjSpaceViewDir(v.vertex)), v.normal));
				return o;
			}

			half4 frag ( v2f i ) : SV_Target
			{
				float2 p = i.uv * 2. - 1.;
				float r = length(p), glow = 0., core = 0.;
				int shape = (int)(_Shape + .5);

				if (shape == 0)
				{
					glow = pow(saturate(1. - r), 2.2);
					core = pow(saturate(1. - r * 1.7), 2.);
				}
				else if (shape == 1)
				{
					float2 side = saturate(1. - abs(p));
					glow = pow(side.x, 1.6) * pow(side.y, 1.6);
					core = pow(saturate(1. - min(abs(p.x), abs(p.y)) * 3.), 2.) * saturate(side.x * side.y * 2.4);
				}
				else if (shape == 2)
				{
					float d = abs(r - (1. - _Width * 1.6));
					glow = smoothstep(_Width, 0., d) + .16 * smoothstep(1., .2, r) * smoothstep(1.02, .96, r);
					core = smoothstep(_Width * .4, 0., d);
				}
				else if (shape == 3)
				{
					float spikes = saturate(1. - abs(p.x * p.y) * 42.);
					glow = pow(saturate(1. - r), 1.4) * spikes + pow(saturate(1. - r * 1.5), 2.5);
					core = pow(saturate(1. - r * 2.2), 1.5) + spikes * pow(saturate(1. - r), 4.);
				}
				else if (shape == 4)
				{
					float2 q = abs(p);
					float h = max(q.x * .8660254 + q.y * .5, q.y), d = abs(h - .82);
					glow = smoothstep(_Width, 0., d) + .22 * step(h, .82);
					core = smoothstep(_Width * .35, 0., d) * .5;
				}
				else if (shape == 5)
				{
					glow = 1.;
					core = i.facing * i.facing;
				}
				else
				{
					float away = abs(degrees(atan2(p.x, p.y)));
					float sector = _Angle >= 179.5 ? 1. : smoothstep(_Angle, _Angle - 10., away);
					float trail = pow(saturate((r - .45) / .55), 3.) * step(r, 1.);
					glow = trail * sector;
					core = smoothstep(_Width, 0., abs(r - .97)) * sector;
				}

				half3 tint = _Color.rgb * GammaToLinearSpace(i.color.rgb);
				half3 light = lerp(tint, dot(tint, .6).xxx + .4, saturate(core) * _Core);
				return half4(light * saturate(glow + core * .5) * i.color.a * _Color.a * _Power, 1.);
			}
			ENDCG
		}
	}
}
