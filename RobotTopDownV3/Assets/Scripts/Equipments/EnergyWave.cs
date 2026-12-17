using UnityEngine;

public class EnergyWave : MonoBehaviour
{
	private static readonly int s_colorID = Shader.PropertyToID("_Color");
	private static readonly int s_angleID = Shader.PropertyToID("_Angle");

	[SerializeField] private EnergyTint m_tint;
	[SerializeField] private Renderer m_renderer;
	[SerializeField] private float m_radius = 3f;
	[SerializeField, Range(5f, 180f)] private float m_halfAngle = 180f;
	[SerializeField] private float m_duration = .5f;
	[SerializeField] private float m_delay;

	private MaterialPropertyBlock m_block;
	private float m_time;

	private void OnEnable ()
	{
		m_time = -m_delay;
		Refresh();
	}

	private void Update ()
	{
		m_time += Time.deltaTime;
		Refresh();
	}

	private void Refresh ()
	{
		float progress = Mathf.Clamp01(m_time / m_duration);
		m_renderer.enabled = m_time >= 0f && progress < 1f;
		if (!m_renderer.enabled)
			return;

		float diameter = 2f * m_radius * (1f - Mathf.Pow(1f - progress, 2.4f));
		transform.localScale = new Vector3(diameter, diameter, diameter);
		m_block ??= new MaterialPropertyBlock();
		Color color = m_tint.Color.linear;
		color.a = 1f - progress * progress;
		m_block.SetVector(s_colorID, color);
		m_block.SetFloat(s_angleID, m_halfAngle);
		m_renderer.SetPropertyBlock(m_block);
	}
}
