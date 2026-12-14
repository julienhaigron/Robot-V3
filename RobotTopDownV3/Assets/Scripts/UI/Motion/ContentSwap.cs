using DG.Tweening;
using UnityEngine;

[RequireComponent(typeof(CanvasGroup))]
public class ContentSwap : MonoBehaviour
{
	[SerializeField] private CanvasGroup m_group;

	private Tween m_tween;

	private void OnDisable ()
	{
		m_tween?.Kill();
	}

	public void Play ()
	{
		if (!isActiveAndEnabled || (m_tween != null && m_tween.IsActive()))
			return;

		m_tween = UIMotion.Swap(m_group);
	}
}
