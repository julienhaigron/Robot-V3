using UnityEngine;

public class EnergyTint : MonoBehaviour
{
	private static readonly int s_colorID = Shader.PropertyToID("_Color");

	[SerializeField, ColorUsage(false)] private Color m_color = Color.white;
	public Color Color => m_color;

	private void Awake ()
	{
		foreach (ParticleSystem particles in GetComponentsInChildren<ParticleSystem>(true))
		{
			ParticleSystem.MainModule main = particles.main;
			main.startColor = WithAlphaOf(main.startColor.color);
		}

		foreach (TrailRenderer trail in GetComponentsInChildren<TrailRenderer>(true))
		{
			trail.startColor = WithAlphaOf(trail.startColor);
			trail.endColor = WithAlphaOf(trail.endColor);
		}

		foreach (LineRenderer line in GetComponentsInChildren<LineRenderer>(true))
		{
			line.startColor = WithAlphaOf(line.startColor);
			line.endColor = WithAlphaOf(line.endColor);
		}

		MaterialPropertyBlock block = new();
		block.SetVector(s_colorID, m_color.linear);
		foreach (MeshRenderer mesh in GetComponentsInChildren<MeshRenderer>(true))
		{
			if (!mesh.TryGetComponent(out EnergyWave _))
				mesh.SetPropertyBlock(block);
		}
	}

	private Color WithAlphaOf ( Color _color )
	{
		return new Color(m_color.r, m_color.g, m_color.b, _color.a);
	}
}
