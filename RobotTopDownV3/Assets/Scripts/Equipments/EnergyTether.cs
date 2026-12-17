using UnityEngine;

public class EnergyTether : PoolElement
{
	[SerializeField] private LineRenderer m_line;
	[SerializeField] private float m_hold = .5f;
	[SerializeField] private float m_sag = .12f;

	private Transform m_from;
	private Transform m_to;
	private Vector3 m_start;
	private Vector3 m_end;
	private float m_width;
	private float m_lossTime;

	private void Awake ()
	{
		m_width = m_line.widthMultiplier;
	}

	public void Attach ( Transform _from, Transform _to )
	{
		m_from = _from;
		m_to = _to;
		m_start = transform.position;
		m_lossTime = 0f;
		m_line.widthMultiplier = m_width;
		Refresh();
	}

	private void LateUpdate ()
	{
		bool isLost = !IsThere(m_from) || !IsThere(m_to);
		m_lossTime += isLost ? Time.deltaTime : 0f;
		m_line.widthMultiplier = m_width * Mathf.Clamp01(1f - m_lossTime / m_hold);
		if (m_lossTime >= m_hold)
		{
			Discard();
			return;
		}

		Refresh();
	}

	private static bool IsThere ( Transform _point )
	{
		return _point != null && _point.gameObject.activeInHierarchy;
	}

	private void Refresh ()
	{
		if (IsThere(m_from))
			m_start = m_from.position;
		if (IsThere(m_to))
			m_end = m_to.position;

		for (int i = 0; i < m_line.positionCount; i++)
		{
			float progress = (float)i / (m_line.positionCount - 1);
			m_line.SetPosition(i, Vector3.Lerp(m_start, m_end, progress) + Vector3.down * (m_sag * Mathf.Sin(progress * Mathf.PI)));
		}
	}
}
