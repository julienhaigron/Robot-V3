using UnityEngine;
using UnityEngine.UI;
using TMPro;
using System.Linq;
using System.Collections.Generic;
using StatType = EntityEquipmentData.SecondaryStat.StatType;
using StatDescription = EntityEquipmentData.StatDescription;

public class RepareUnitFullDisplay : MonoBehaviour
{
	[System.Serializable]
	private struct DamageRow
	{
		public GameObject root;
		public Image icon;
		public TextMeshProUGUI nameTMP;
		public TextMeshProUGUI kindTMP;
		public ToolTipTrigger tooltip;
	}

	[SerializeField] private GameObject m_contentRoot;
	[SerializeField] private GameObject m_emptyGO;

	[Header("Header")]
	[SerializeField] private Image m_icon;
	[SerializeField] private TextMeshProUGUI m_titleTMP;
	[SerializeField] private Image m_factionIcon;
	[SerializeField] private TextMeshProUGUI m_summaryTMP;
	[SerializeField] private GameObject m_outOfServiceGO;

	[Header("Damage and losses")]
	[SerializeField] private DamageRow[] m_damageRows;
	[SerializeField] private int m_maxDamageRows = 4;
	[SerializeField] private GameObject m_noDamageGO;
	[SerializeField] private TextMeshProUGUI m_moreDamagesTMP;
	[SerializeField] private StatDisplay[] m_statDisplays;
	[SerializeField] private int m_maxLossRows = 4;
	[SerializeField] private GameObject m_noLossGO;
	[SerializeField] private TextMeshProUGUI m_moreLossesTMP;

	[Header("Repairs")]
	[SerializeField] private TextMeshProUGUI m_necessaryPriceTMP;
	[SerializeField] private TextMeshProUGUI m_necessaryDescriptionTMP;
	[SerializeField] private TextMeshProUGUI m_fullPriceTMP;
	[SerializeField] private TextMeshProUGUI m_fullDescriptionTMP;
	[SerializeField] private TextMeshProUGUI m_repairOfferedTMP;

	[SerializeField] private Color m_damagedIconColor = new(.91f, .27f, .24f);
	[SerializeField] private Color m_mainKindColor = new(.91f, .27f, .24f);
	[SerializeField] private Color m_secondaryKindColor = new(.6f, .61f, .69f);
	[SerializeField] private ContentSwap m_swap;

	private UnitRepairInfo m_info;

	private void Awake ()
	{
		RepareUnitDisplay.onDisplayHovered += OnDisplayHovered;
	}

	private void OnDestroy ()
	{
		RepareUnitDisplay.onDisplayHovered -= OnDisplayHovered;
	}

	private void OnEnable ()
	{
		LocalizationManager.onLanguageChanged += Refresh;
	}

	private void OnDisable ()
	{
		LocalizationManager.onLanguageChanged -= Refresh;
	}

	public void Show ( EntitySavedData _unit )
	{
		Show(_unit != null && !string.IsNullOrEmpty(_unit.name) ? new UnitRepairInfo(_unit) : default);
	}

	public void Show ( UnitRepairInfo _info )
	{
		if (_info.unit != null && m_info.unit != null && _info.unit != m_info.unit && m_swap != null)
			m_swap.Play();
		m_info = _info;
		Refresh();
	}

	private void OnDisplayHovered ( RepareUnitDisplay _display )
	{
		if (gameObject.activeInHierarchy && _display.SavedData != null && _display.SavedData != m_info.unit)
			Show(_display.SavedData);
	}

	private void Refresh ()
	{
		EntitySavedData unit = m_info.unit;
		m_contentRoot.SetActive(unit != null);
		m_emptyGO.SetActive(unit == null);
		if (unit == null)
			return;

		LocalizationManager localization = LocalizationManager.Instance;
		int damageCount = m_info.parts.Count;

		m_icon.sprite = unit.FrameData != null ? unit.FrameData.icon : null;
		m_titleTMP.text = unit.name;
		m_factionIcon.sprite = GameAssets.current.ui.corporationsIcons[unit.GetDominentFaction(out _)];
		m_summaryTMP.text = string.Format(localization.Get(damageCount switch
			{
				0 => LocalizationKey.hub_repair_summary_none,
				1 => LocalizationKey.hub_repair_summary_one,
				_ => LocalizationKey.hub_repair_summary
			}), unit.FrameData != null ? unit.FrameData.GetLocalizedName() : string.Empty, m_info.componentCount, damageCount);
		m_outOfServiceGO.SetActive(m_info.IsOutOfService);

		RefreshDamageRows();
		RefreshLosses();

		m_repairOfferedTMP.gameObject.SetActive(m_info.isRepairOffered);
		m_repairOfferedTMP.text = string.Format(localization.Get(LocalizationKey.endlevel_repair_offered), FTUEManager.FIRST_DAMAGE_DAY);

		m_necessaryPriceTMP.text = m_info.necessaryPriceText;
		m_necessaryDescriptionTMP.text = m_info.IsOutOfService
			? string.Format(localization.Get(LocalizationKey.hub_necessary_description),
				string.Join(", ", m_info.parts.Where(part => part.isMain).Select(part => EntityEquipmentData.GetLocalizedTypeName(part.Type)).Distinct()))
			: localization.Get(LocalizationKey.hub_necessary_none);
		m_fullPriceTMP.text = m_info.fullPriceText;
		m_fullDescriptionTMP.text = string.Format(localization.Get(damageCount switch
			{
				0 => LocalizationKey.hub_full_none,
				1 => LocalizationKey.hub_full_description_one,
				_ => LocalizationKey.hub_full_description
			}), damageCount);
	}

	private void RefreshDamageRows ()
	{
		string mainLabel = LocalizationManager.Instance.Get(LocalizationKey.hub_repair_main);
		string secondaryLabel = LocalizationManager.Instance.Get(LocalizationKey.hub_repair_secondary);
		int shownCount = Mathf.Min(m_info.parts.Count, m_maxDamageRows);

		for (int i = 0; i < m_damageRows.Length; i++)
		{
			bool isShown = i < shownCount;
			m_damageRows[i].root.SetActive(isShown);
			if (!isShown)
				continue;

			UnitRepairInfo.DamagedPart part = m_info.parts[i];
			m_damageRows[i].icon.sprite = GameAssets.current.ui.componentIcons[part.Type];
			m_damageRows[i].icon.color = m_damagedIconColor;
			m_damageRows[i].nameTMP.text = part.data.GetLocalizedName();
			m_damageRows[i].tooltip.InitComponent(part.data);
			m_damageRows[i].kindTMP.text = part.isMain ? mainLabel : secondaryLabel;
			m_damageRows[i].kindTMP.color = part.isMain ? m_mainKindColor : m_secondaryKindColor;
		}

		m_noDamageGO.SetActive(m_info.parts.Count == 0);
		RefreshMore(m_moreDamagesTMP, m_info.parts.Count - shownCount);
	}

	private void RefreshLosses ()
	{
		List<StatDescription> losses = GetLosses();
		int shownCount = Mathf.Min(losses.Count, m_maxLossRows);

		for (int i = 0; i < m_statDisplays.Length; i++)
		{
			bool isShown = i < shownCount;
			m_statDisplays[i].gameObject.SetActive(isShown);
			if (isShown)
				m_statDisplays[i].Init(losses[i]);
		}

		m_noLossGO.SetActive(losses.Count == 0);
		RefreshMore(m_moreLossesTMP, losses.Count - shownCount);
	}

	private static void RefreshMore ( TextMeshProUGUI _moreTMP, int _hiddenCount )
	{
		_moreTMP.gameObject.SetActive(_hiddenCount > 0);
		_moreTMP.text = string.Format(LocalizationManager.Instance.Get(_hiddenCount == 1 ? LocalizationKey.hub_repair_more_one : LocalizationKey.hub_repair_more), _hiddenCount);
	}

	private List<StatDescription> GetLosses ()
	{
		List<StatDescription> losses = new();
		foreach (UnitRepairInfo.DamagedPart part in m_info.parts)
		{
			foreach (StatDescription stat in part.data.GetDesciption().Where(IsStatLoss))
				AddStatLoss(losses, stat);

			foreach (string ability in part.data.GetAbilityNames())
				if (!losses.Exists(loss => loss.customTitle == ability))
					losses.Add(new() { ID = StatType.Action, customTitle = ability });
		}

		foreach (StatDescription loss in losses.Where(loss => loss.IsConditional))
		{
			loss.customTitle = "<i>" + loss.customTitle + "</i>";
			loss.condition = Condition.ConditionType.Noone;
		}

		return losses;
	}

	private static bool IsStatLoss ( StatDescription _stat )
	{
		return !_stat.isInfo && _stat.ID != StatType.EnergyCost && !string.IsNullOrEmpty(_stat.stringValue)
			&& (_stat.ID == StatType.VisionType || _stat.floatValue > 0f);
	}

	private static void AddStatLoss ( List<StatDescription> _losses, StatDescription _stat )
	{
		StatDescription merged = _stat.ID == StatType.BaseHp ? null : _losses.Find(loss => loss.ID == _stat.ID && loss.condition == _stat.condition);
		if (merged != null)
		{
			merged.Add(_stat);
			return;
		}

		_stat.customTitle = _stat.ID.GetLocalizedShortTitle().FirstCharToUpper();
		_losses.Add(_stat);
	}
}
