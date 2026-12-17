using Sirenix.OdinInspector;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CloseUpWindow : MonoBehaviour
{
	[Title("Window")]
	[SerializeField] private RectTransform m_window;
	[SerializeField] private CanvasGroup m_group;
	[SerializeField] private RawImage m_view;
	[SerializeField] private Graphic[] m_frame;
	[SerializeField] private RectTransform m_tag;
	[SerializeField] private TextMeshProUGUI m_tagTMP;
	[SerializeField] private Letterbox m_letterbox;
	[SerializeField] private Vector2 m_size = new(640f, 360f);
	[SerializeField] private Vector2 m_margin = new(36f, 36f);
	[SerializeField] private float m_unitInfoWidth = 344f;
	[SerializeField] private float m_actionQueueHeight = 280f;
	[SerializeField] private Vector2 m_expandedTagOffset = new(90f, -150f);
	[SerializeField] private float m_fadeDuration = .15f;
	[SerializeField] private float m_expandDuration = .28f;
	[SerializeField] private float m_slideSpeed = 2400f;
	[SerializeField] private Color m_duelColor = new(.5f, .82f, 1f, .95f);
	[SerializeField] private Color m_killColor = new(1f, .38f, .3f, 1f);

	[Title("Camera")]
	[SerializeField] private Camera m_camera;
	[SerializeField] private float m_pushInSpeed = .22f;
	[SerializeField] private float m_maxPushIn = .8f;
	[SerializeField] private float m_shakeRelease = .55f;
	[SerializeField] private float m_shakeFrequency = 24f;

	private CloseUpFraming m_framing;
	private RenderTexture m_texture;
	private bool m_isShown;
	private bool m_isExpanded;
	private float m_expansion;
	private Vector2 m_corner;
	private float m_pushIn;
	private float m_shake;

	public bool IsExpanded => m_expansion > 0f;

	public void Show ( ForecastStrike _strike )
	{
		CloseUpFraming framing = new(_strike, m_isShown ? m_framing : null);
		if (!m_isShown || !framing.IsSamePairAs(m_framing) || framing.Direction != m_framing.Direction)
			m_pushIn = 0f;

		m_framing = framing;
		foreach (Graphic side in m_frame)
			side.color = _strike.isKill ? m_killColor : m_duelColor;
		m_tagTMP.text = _strike.isKill
			? string.Format(LocalizationManager.Instance.Get(LocalizationKey.closeup_kill), _strike.victim.Data.name)
			: string.Format(LocalizationManager.Instance.Get(LocalizationKey.closeup_duel), _strike.actor.Data.name, _strike.victim.Data.name);
		m_isShown = true;
		m_window.gameObject.SetActive(true);
	}

	public void Hide ()
	{
		m_isShown = false;
		m_isExpanded = false;
	}

	public void SetExpanded ( bool _isExpanded )
	{
		m_isExpanded = _isExpanded;
	}

	public void Shake ( float _amplitude )
	{
		m_shake = Mathf.Max(m_shake, _amplitude);
	}

	private void Awake ()
	{
		Close();
	}

	private void OnDestroy ()
	{
		ReleaseTexture();
	}

	private void LateUpdate ()
	{
		if (m_framing == null)
			return;

		if (!m_framing.IsAlive)
		{
			Close();
			return;
		}

		m_expansion = Mathf.MoveTowards(m_expansion, m_isExpanded ? 1f : 0f, Time.unscaledDeltaTime / m_expandDuration);
		m_group.alpha = Mathf.MoveTowards(m_group.alpha, m_isShown || m_expansion > 0f ? 1f : 0f, Time.unscaledDeltaTime / m_fadeDuration);
		if (m_group.alpha <= 0f && !m_isShown)
		{
			Close();
			return;
		}

		RefreshLayout();
		RefreshCamera();
	}

	private void Close ()
	{
		m_framing = null;
		m_expansion = 0f;
		m_shake = 0f;
		m_group.alpha = 0f;
		m_corner = GetCorner();
		m_camera.enabled = false;
		m_letterbox.SetAmount(0f);
		m_window.gameObject.SetActive(false);
		ReleaseTexture();
	}

	private void RefreshLayout ()
	{
		Vector2 screen = ((RectTransform)m_window.parent).rect.size;
		float expansion = Mathf.SmoothStep(0f, 1f, m_expansion);
		m_corner = Vector2.MoveTowards(m_corner, GetCorner(), m_slideSpeed * Time.unscaledDeltaTime);
		m_window.sizeDelta = Vector2.Lerp(m_size, screen, expansion);
		m_window.anchoredPosition = Vector2.Lerp(m_corner, Vector2.zero, expansion);
		m_tag.anchoredPosition = Vector2.Lerp(Vector2.zero, m_expandedTagOffset, expansion);
		m_letterbox.SetAmount(expansion);
		m_group.blocksRaycasts = m_isExpanded;
		RefreshTexture(m_expansion > 0f ? screen : m_size);
	}

	private Vector2 GetCorner ()
	{
		PlayerController player = PlayerController.Instance;
		bool isSelecting = player != null && player.SelectedEntity != null;
		bool isUnitInfoShown = isSelecting || (player != null && player.HoveredEntity != null);
		return m_margin + new Vector2(isUnitInfoShown ? m_unitInfoWidth : 0f, isSelecting ? m_actionQueueHeight : 0f);
	}

	private void RefreshCamera ()
	{
		m_pushIn = Mathf.Min(m_maxPushIn, m_pushIn + m_pushInSpeed * Time.deltaTime);
		m_shake = Mathf.MoveTowards(m_shake, 0f, m_shakeRelease * Time.unscaledDeltaTime);
		m_framing.GetPose(m_pushIn, out Vector3 position, out Vector3 target);
		m_camera.transform.SetPositionAndRotation(position + GetShakeOffset(), Quaternion.LookRotation(target - position, Vector3.up));
		m_camera.enabled = true;
	}

	private Vector3 GetShakeOffset ()
	{
		float time = Time.unscaledTime * m_shakeFrequency;
		return 2f * m_shake * new Vector3(Mathf.PerlinNoise(time, 1f) - .5f, Mathf.PerlinNoise(time, 7f) - .5f, Mathf.PerlinNoise(time, 13f) - .5f);
	}

	private void RefreshTexture ( Vector2 _size )
	{
		float scale = m_window.lossyScale.x;
		int width = Mathf.Max(16, Mathf.RoundToInt(_size.x * scale));
		int height = Mathf.Max(16, Mathf.RoundToInt(_size.y * scale));
		if (m_texture != null && m_texture.width == width && m_texture.height == height)
			return;

		ReleaseTexture();
		m_texture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32) { antiAliasing = Mathf.Max(1, QualitySettings.antiAliasing) };
		m_camera.targetTexture = m_texture;
		m_view.texture = m_texture;
	}

	private void ReleaseTexture ()
	{
		if (m_texture == null)
			return;

		m_camera.targetTexture = null;
		m_view.texture = null;
		Destroy(m_texture);
		m_texture = null;
	}
}
