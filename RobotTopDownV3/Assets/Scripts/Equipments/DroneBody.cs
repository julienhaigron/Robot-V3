using UnityEngine;

public class DroneBody : MonoBehaviour
{
	public System.Action onLateUpdate;

	[SerializeField] private Renderer[] m_renderers;

	private bool m_isShown = true;

	public void SetShown ( bool _isShown )
	{
		if (m_isShown == _isShown)
			return;

		m_isShown = _isShown;
		foreach (Renderer renderer in m_renderers)
			renderer.enabled = _isShown;
	}

	private void LateUpdate ()
	{
		onLateUpdate?.Invoke();
	}
}
