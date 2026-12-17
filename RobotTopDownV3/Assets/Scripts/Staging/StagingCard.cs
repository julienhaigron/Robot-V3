using DG.Tweening;
using TMPro;
using UnityEngine;

public class StagingCard : MonoBehaviour
{
	[SerializeField] private RectTransform m_plate;
	[SerializeField] private CanvasGroup m_textGroup;
	[SerializeField] private TextMeshProUGUI m_labelTMP;
	[SerializeField] private TextMeshProUGUI m_titleTMP;
	[SerializeField] private TextMeshProUGUI m_subtitleTMP;
	[SerializeField] private float m_width = 760f;
	[SerializeField] private float m_duration = .4f;

	private bool m_isShown;
	private float m_openness;
	private Tween m_tween;

	private void OnDestroy ()
	{
		m_tween?.Kill();
	}

	public void Show ( string _label, string _title, string _subtitle )
	{
		m_labelTMP.text = _label;
		m_titleTMP.text = _title;
		m_subtitleTMP.text = _subtitle;
		SetShown(true);
	}

	public void Hide ( bool _isInstant = false )
	{
		SetShown(false);
		if (_isInstant)
			m_tween?.Complete();
	}

	private void SetShown ( bool _isShown )
	{
		if (m_isShown == _isShown)
			return;

		m_isShown = _isShown;
		gameObject.SetActive(true);
		m_tween?.Kill();
		m_tween = DOVirtual.Float(m_openness, _isShown ? 1f : 0f, m_duration, SetOpenness).SetEase(Ease.OutCubic).SetUpdate(true);
	}

	private void SetOpenness ( float _openness )
	{
		m_openness = _openness;
		m_plate.sizeDelta = new Vector2(m_width * _openness, m_plate.sizeDelta.y);
		m_textGroup.alpha = Mathf.InverseLerp(.65f, 1f, _openness);
		gameObject.SetActive(_openness > 0f);
	}
}
