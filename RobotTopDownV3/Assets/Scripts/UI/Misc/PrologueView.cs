using System;
using DG.Tweening;
using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

public class PrologueView : MonoBehaviour, IPointerClickHandler
{
	[SerializeField] private CanvasGroup m_group;
	[SerializeField] private CanvasGroup m_cardGroup;
	[SerializeField] private TextMeshProUGUI m_cardTMP;
	[SerializeField] private TextMeshProUGUI m_mottoTMP;
	[SerializeField] private BaseButton m_skipBtn;
	[SerializeField, LocalizedKey] private string[] m_cardKeys;
	[SerializeField] private float m_fadeDuration = .6f;
	[SerializeField] private float m_lineBaseDuration = 2.5f;
	[SerializeField] private float m_charactersPerSecond = 14f;

	[Title("Descent")]
	[Tooltip("Centre of the moon, and the direction of the Puits from there to its mouth.")]
	[SerializeField] private Vector3 m_wellCenter;
	[SerializeField] private Vector3 m_wellAxis = Vector3.forward;
	[Tooltip("Where the camera stands on the axis when each card starts, then where it ends.")]
	[SerializeField] private float[] m_stops;
	[SerializeField] private float m_travelDuration = 6f;

	private Action m_onFinished;
	private int m_index;
	private Tween m_autoAdvance;

	private void Awake ()
	{
		m_skipBtn.onClick += Finish;
	}

	private void OnDestroy ()
	{
		m_skipBtn.onClick -= Finish;
		m_autoAdvance?.Kill();
	}

	public void Play ( Action _onFinished )
	{
		m_onFinished = _onFinished;
		m_index = -1;
		gameObject.SetActive(true);
		m_group.alpha = 0f;
		m_group.DOFade(1f, m_fadeDuration).SetLink(gameObject);
		CameraManager.Instance.PlaceCameraAt(PositionAt(0), Quaternion.LookRotation(-m_wellAxis));
		ShowNext();
	}

	public void OnPointerClick ( PointerEventData _eventData )
	{
		ShowNext();
	}

	private Vector3 PositionAt ( int _index )
	{
		return m_wellCenter + m_wellAxis.normalized * m_stops[Mathf.Clamp(_index, 0, m_stops.Length - 1)];
	}

	private void ShowNext ()
	{
		m_autoAdvance?.Kill();
		m_index++;
		if (m_index >= m_cardKeys.Length)
		{
			Finish();
			return;
		}

		string text = string.Format(LocalizationManager.Instance.Get(m_cardKeys[m_index]), GameDatas.current.currentPlayerSave.saveName);
		bool isLast = m_index == m_cardKeys.Length - 1;
		m_cardTMP.text = text;
		m_mottoTMP.gameObject.SetActive(isLast);
		m_cardGroup.DOKill();
		m_cardGroup.alpha = 0f;
		m_cardGroup.DOFade(1f, m_fadeDuration).SetLink(gameObject);

		CameraManager.Instance.MoveCameraAlong(new[] { CameraManager.Instance.Camera.transform.position, PositionAt(m_index + 1) }
			, Quaternion.LookRotation(-m_wellAxis), CameraManager.Instance.DefaultFieldOfView, m_travelDuration);
		m_autoAdvance = DOVirtual.DelayedCall(m_lineBaseDuration + text.Length / m_charactersPerSecond + (isLast ? m_lineBaseDuration : 0f), ShowNext).SetLink(gameObject);
	}

	private void Finish ()
	{
		m_autoAdvance?.Kill();
		Action onFinished = m_onFinished;
		m_onFinished = null;
		onFinished?.Invoke();
	}
}
