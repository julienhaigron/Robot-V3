using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public class EndLevelEntityDisplay : MonoBehaviour, IPointerEnterHandler
{
	public System.Action<EndLevelEntityDisplay> onHovered;

	[SerializeField] private UnitRepairRow m_row;
	[SerializeField] private GameObject m_damagedGO;
	[SerializeField] private GameObject m_intactGO;
	[SerializeField] private GameObject m_highlightGO;

	[Header("Health")]
	[SerializeField] private TextMeshProUGUI m_healthTMP;
	[SerializeField] private Color m_healthTextColor = Color.white;
	[SerializeField] private Color m_deadTextColor = new(.91f, .27f, .24f);
	[SerializeField] private Image m_healthFill;
	[SerializeField] private Color[] m_healthColorPerMatchDamage;

	private UnitRepairInfo m_info;
	public UnitRepairInfo Info => m_info;

	private float m_healthRatio;
	private bool m_isDead;

	private void OnEnable ()
	{
		LocalizationManager.onLanguageChanged += RefreshHealthText;
	}

	private void OnDisable ()
	{
		LocalizationManager.onLanguageChanged -= RefreshHealthText;
	}

	public void Init ( UnitRepairInfo _info, float _healthRatio, bool _isDead, int _matchDamageCount )
	{
		m_info = _info;
		m_healthRatio = _healthRatio;
		m_isDead = _isDead;

		m_row.Init(_info);
		m_damagedGO.SetActive(!_info.IsOutOfService && _info.parts.Count > 0);
		m_intactGO.SetActive(_info.parts.Count == 0);
		SetHighlighted(false);

		m_healthFill.color = m_healthColorPerMatchDamage[Mathf.Min(_matchDamageCount, m_healthColorPerMatchDamage.Length - 1)];
		UIMotion.Fill(m_healthFill.rectTransform, _healthRatio, false);
		RefreshHealthText();
	}

	private void RefreshHealthText ()
	{
		LocalizationManager localization = LocalizationManager.Instance;
		m_healthTMP.text = m_isDead ? localization.Get(LocalizationKey.endlevel_unit_ko)
			: localization.Get(LocalizationKey.ingame_hp) + " " + m_healthRatio.ToPercentText();
		m_healthTMP.color = m_isDead ? m_deadTextColor : m_healthTextColor;
	}

	public void SetHighlighted ( bool _isHighlighted )
	{
		m_highlightGO.SetActive(_isHighlighted);
	}

	public void OnPointerEnter ( PointerEventData _eventData )
	{
		onHovered?.Invoke(this);
	}

	public void Show ()
	{
		gameObject.SetActive(true);
	}

	public void Hide ()
	{
		gameObject.SetActive(false);
	}
}
