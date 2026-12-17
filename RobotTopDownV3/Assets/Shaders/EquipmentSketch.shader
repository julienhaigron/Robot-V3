// Placeholder look of weapons and tools. The mesh carries everything: vertex colour = paint,
// uv0 = metallic, smoothness, lamp mask (faction light), effect mask (what the piece fires).
Shader "RTD/EquipmentSketch"
{
	Properties
	{
		[HDR] _LampColor ("Lamp", Color) = (1, .6, .05, 1)
		[HDR] _EffectColor ("Effect", Color) = (1, .4, .05, 1)
		_LampPower ("Lamp power", Range(0, 10)) = 2
		_EffectPower ("Effect power", Range(0, 10)) = 2
		_Glow ("Glow (1 = resting)", Range(0, 4)) = 1
		_Wear ("Wear", Range(0, 1)) = .35
		_WearScale ("Wear scale", Range(1, 40)) = 14
	}

	SubShader
	{
		Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }

		CGPROGRAM
		#pragma surface surf Standard fullforwardshadows addshadow vertex:vert
		#pragma target 3.0

		half4 _LampColor, _EffectColor;
		half _LampPower, _EffectPower, _Glow, _Wear, _WearScale;

		struct Input
		{
			float4 color : COLOR;
			float4 surface;
			float3 local;
			float3 viewDir;
		};

		void vert ( inout appdata_full v, out Input o )
		{
			UNITY_INITIALIZE_OUTPUT(Input, o);
			o.surface = v.texcoord;
			o.local = v.vertex.xyz;
		}

		float Hash ( float3 p )
		{
			p = frac(p * .3183099 + .1);
			p *= 17.;
			return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
		}

		float Noise ( float3 x )
		{
			float3 i = floor(x), f = frac(x);
			f = f * f * (3. - 2. * f);
			return lerp(lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y),
				lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
		}

		void surf ( Input IN, inout SurfaceOutputStandard o )
		{
			half lamp = IN.surface.z, effect = IN.surface.w, lit = saturate(lamp + effect);
			half grain = Noise(IN.local * _WearScale) * .65 + Noise(IN.local * _WearScale * 3.1) * .35;
			half wear = (grain - .5) * 2. * _Wear * (1. - lit);
			half facing = saturate(dot(normalize(IN.viewDir), o.Normal));
			half3 light = _LampColor.rgb * (lamp * _LampPower) + _EffectColor.rgb * (effect * _EffectPower);

			o.Albedo = saturate(GammaToLinearSpace(IN.color.rgb) * (1. + wear * .55)) * (1. - lit);
			o.Metallic = IN.surface.x;
			o.Smoothness = saturate(IN.surface.y + wear * .35);
			o.Emission = light * _Glow * (.55 + .9 * facing * facing);
		}
		ENDCG
	}

	FallBack "Standard"
}
