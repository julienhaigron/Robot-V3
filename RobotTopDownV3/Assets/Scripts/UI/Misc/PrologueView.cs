using System;
using System.Linq;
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

	[Serializable]
	private struct Shot
	{
		public Vector3[] path;
		public Vector3[] look;
		public float fieldOfView;
	}

	[Title("Traveling")]
	[Tooltip("One shot per card. The camera glides from wherever the previous card left it, along the path, looking along the look points.")]
	[SerializeField] private Shot[] m_shots;
	[SerializeField, Range(0f, 1f)] private float m_easing = .55f;

	private Action m_onFinished;
	private int m_index;
	private Tween m_autoAdvance;
	private Vector3[] m_path;
	private Vector3[] m_look;
	private float m_shotStart;
	private float m_shotDuration;
	private float m_fromFieldOfView;
	private float m_toFieldOfView;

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
		CameraManager.Instance.SetCloseRange(true);
		Shot first = m_shots[0];
		CameraManager.Instance.PlaceCameraAt(first.path[0], Quaternion.LookRotation(first.look[0] - first.path[0]), first.fieldOfView);
		ShowNext();
	}

	private void Update ()
	{
		if (m_path == null)
			return;

		float time = Mathf.Clamp01((Time.unscaledTime - m_shotStart) / m_shotDuration);
		float progress = Mathf.Lerp(time, time * time * (3f - 2f * time), m_easing);
		Vector3 position = CameraManager.SampleSpline(m_path, progress);
		Vector3 look = CameraManager.SampleSpline(m_look, progress);
		CameraManager.Instance.PlaceCameraAt(position, Quaternion.LookRotation(look - position, Vector3.up), Mathf.Lerp(m_fromFieldOfView, m_toFieldOfView, progress));
	}

	private void StartShot ( Shot _shot, float _duration )
	{
		Transform camera = CameraManager.Instance.Camera.transform;
		float lookDistance = Vector3.Distance(_shot.path[0], _shot.look[0]);
		m_path = _shot.path.Prepend(camera.position).ToArray();
		m_look = _shot.look.Prepend(camera.position + camera.forward * lookDistance).ToArray();
		m_fromFieldOfView = CameraManager.Instance.Camera.fieldOfView;
		m_toFieldOfView = _shot.fieldOfView;
		m_shotStart = Time.unscaledTime;
		m_shotDuration = _duration;
	}

	public void OnPointerClick ( PointerEventData _eventData )
	{
		ShowNext();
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

		float duration = m_lineBaseDuration + text.Length / m_charactersPerSecond + (isLast ? m_lineBaseDuration : 0f);
		StartShot(m_shots[Mathf.Min(m_index, m_shots.Length - 1)], duration);
		m_autoAdvance = DOVirtual.DelayedCall(duration, ShowNext).SetLink(gameObject);
	}

	private void Finish ()
	{
		m_autoAdvance?.Kill();
		if (m_path != null)
			CameraManager.Instance.SetCloseRange(false);
		m_path = null;
		Action onFinished = m_onFinished;
		m_onFinished = null;
		onFinished?.Invoke();
	}
}
