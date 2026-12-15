using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using StatType = EntityEquipmentData.SecondaryStat.StatType;
using StatDescription = EntityEquipmentData.StatDescription;
using StatDescriptions = SerializableDictionary<EntityEquipmentData.SecondaryStat.StatType, EntityEquipmentData.StatDescription>;
using VisionType = NeuronalMembraneEquipmentData.VisionTypes;

public class UnitStatBlock : MonoBehaviour
{
	[Serializable]
	private struct StatCell
	{
		public TextMeshProUGUI value;
		public TextMeshProUGUI delta;
		public RectTransform fill;
		public Image deltaSegment;
		public ToolTipTrigger tooltip;
	}

	[Serializable]
	private struct BonusChip
	{
		public GameObject root;
		public Image fill;
		public Image frame;
		public Image icon;
		public TextMeshProUGUI label;
		public ToolTipTrigger tooltip;
	}

	[Serializable]
	private struct StatTile
	{
		public Image icon;
		public TextMeshProUGUI value;
		public ToolTipTrigger tooltip;
	}

	private static readonly VisionType[] s_visions = { VisionType.Optic, VisionType.Thermic, VisionType.Radar };
	private const int c_maxBonusLines = 2;

	[Header("Vitals")]
	[SerializeField] private bool m_showHp = true;
	[SerializeField] private bool m_showEnergyCap;
	[SerializeField] private GameObject m_hpPill;
	[SerializeField] private TextMeshProUGUI m_hpTMP;
	[SerializeField] private TextMeshProUGUI m_hpDeltaTMP;
	[SerializeField] private ToolTipTrigger m_hpTooltip;
	[SerializeField] private TextMeshProUGUI m_energyTMP;
	[SerializeField] private TextMeshProUGUI m_energyCapTMP;
	[SerializeField] private TextMeshProUGUI m_energyDeltaTMP;
	[SerializeField] private ToolTipTrigger m_energyTooltip;
	[SerializeField] private Image m_visionIcon;
	[SerializeField] private TextMeshProUGUI m_visionTMP;
	[SerializeField] private ToolTipTrigger m_visionTooltip;
	[SerializeField] private GameObject m_reactorPill;
	[SerializeField] private Image m_reactorIcon;
	[SerializeField] private TextMeshProUGUI m_reactorTMP;
	[SerializeField] private ToolTipTrigger m_reactorTooltip;

	[Header("Combat matrix")]
	[SerializeField] private StatCell m_rangedAccuracy;
	[SerializeField] private StatCell m_rangedEvasion;
	[SerializeField] private StatCell m_meleeAccuracy;
	[SerializeField] private StatCell m_meleeEvasion;

	[Header("Stealth, bonuses, hidden stats")]
	[SerializeField] private StatTile[] m_stealthTiles;
	[SerializeField] private ToolTipTrigger m_stealthTooltip;
	[SerializeField] private FlowLayoutGroup m_bonusFlow;
	[SerializeField] private TextMeshProUGUI m_noBonusTMP;
	[SerializeField] private BonusChip[] m_bonusChips;
	[SerializeField] private GameObject m_hiddenLine;

	[Header("Style")]
	[SerializeField] private Color m_neutralColor = new(.6f, .64f, .72f);
	[SerializeField] private Color m_textColor = new(.93f, .95f, .97f);
	[SerializeField] private Color m_upColor = new(.32f, .89f, .49f);
	[SerializeField] private Color m_downColor = new(1f, .42f, .42f);
	[SerializeField] private Color m_chipBaseColor = new(.05f, .04f, .11f, .96f);
	[SerializeField, Range(0f, 1f)] private float m_chipFillTint = .16f;
	[SerializeField, Range(0f, 1f)] private float m_chipFrameAlpha = .55f;
	[SerializeField, Range(0f, 1f)] private float m_conditionalFrameAlpha = .22f;
	[SerializeField, Range(0f, 1f)] private float m_zeroAlpha = .32f;

	private readonly List<StatDescription> m_bonuses = new();
	private EntitySavedData m_data;
	private EntitySavedData m_preview;
	private EntitySavedData m_shownData;
	private bool m_areStatsVisible;

	private void OnEnable ()
	{
		LocalizationManager.onLanguageChanged += Refresh;
	}

	private void OnDisable ()
	{
		LocalizationManager.onLanguageChanged -= Refresh;
	}

	private void Refresh ()
	{
		if (m_data != null)
			Init(m_data, m_areStatsVisible, m_preview);
	}

	public void Init ( EntitySavedData _data, bool _areStatsVisible, EntitySavedData _preview = null )
	{
		m_data = _data;
		m_preview = _preview;
		m_areStatsVisible = _areStatsVisible;

		EntitySavedData shownData = _preview ?? _data;
		bool animatesFills = isActiveAndEnabled && m_shownData != null && m_shownData != shownData;
		m_shownData = shownData;
		StatDescriptions current = _data.GetStatsDesciptions();
		StatDescriptions shown = _preview == null ? current : _preview.GetStatsDesciptions();
		bool isPreview = _preview != null && _areStatsVisible;
		LocalizationManager localization = LocalizationManager.Instance;

		int maxHp = shownData.GetMaxHealth();
		m_hpPill.SetActive(m_showHp);
		m_hpTMP.text = _areStatsVisible ? maxHp.ToString() : "?";
		SetDelta(m_hpDeltaTMP, isPreview, maxHp - _data.GetMaxHealth(), false);
		string hpTip = StatType.BaseHp.GetLocalizedTip();
		if (_areStatsVisible && shownData.FrameData != null)
			hpTip += "\n" + string.Format(localization.Get(LocalizationKey.stat_tip_hp_breakdown), shownData.FrameData.maxHealth
				, shownData.GetPermanentStatBonus(StatType.BaseHp).ToPercentText(), Mathf.RoundToInt(shownData.GetPermanentStatBonus(StatType.BonusHp)));
		m_hpTooltip.Init(StatType.BaseHp.GetLocalizedTitle(), hpTip);

		bool hasCap = m_showEnergyCap && _areStatsVisible && shownData.FrameData != null;
		m_energyTMP.text = _areStatsVisible ? Mathf.RoundToInt(Value(shown, StatType.EnergyCost)).ToString() : "?";
		m_energyCapTMP.gameObject.SetActive(hasCap);
		if (hasCap)
			m_energyCapTMP.text = "/ " + shownData.EnergyCapacity;
		SetDelta(m_energyDeltaTMP, isPreview, Delta(shown, current, StatType.EnergyCost, 1f), true);
		m_energyTooltip.Init(StatType.EnergyCost.GetLocalizedTitle(), StatType.EnergyCost.GetLocalizedTip());

		NeuronalMembraneEquipmentData membrane = _areStatsVisible ? shownData.NeuronalMembraneData : null;
		m_visionIcon.color = membrane == null ? m_neutralColor : GameConfig.current.ui.GetVisionColor(membrane.visionType);
		m_visionTMP.text = membrane != null ? membrane.visionType.GetLocalizedTitle() : _areStatsVisible ? "-" : "?";
		m_visionTooltip.Init(StatType.VisionType.GetLocalizedTitle(), membrane == null ? "" : VisionTip(membrane.visionType, shownData));
		SetReactor(shownData, _areStatsVisible);

		SetCell(m_rangedAccuracy, StatType.DistanceAccuracy, current, shown, _areStatsVisible, isPreview, animatesFills);
		SetCell(m_rangedEvasion, StatType.DistanceEvasion, current, shown, _areStatsVisible, isPreview, animatesFills);
		SetCell(m_meleeAccuracy, StatType.MeleeAccuracy, current, shown, _areStatsVisible, isPreview, animatesFills);
		SetCell(m_meleeEvasion, StatType.MeleeEvasion, current, shown, _areStatsVisible, isPreview, animatesFills);

		StringBuilder stealthTip = new(string.Format(localization.Get(LocalizationKey.stat_tip_stealth), GameConfig.current.game.occultedOpticRange));
		if (_areStatsVisible)
			stealthTip.Append(TextTooltip.ROWS_GAP);
		for (int i = 0; i < s_visions.Length && i < m_stealthTiles.Length; i++)
		{
			float stealth = Value(shown, NeuronalMembraneEquipmentData.GetCamoStat(s_visions[i]));
			string vision = s_visions[i].GetLocalizedTitle();
			string occultation = _areStatsVisible && shownData.HasOccultorAgainst(s_visions[i]) ? NeuronalMembraneEquipmentData.GetOccultationText(s_visions[i]) : null;
			SetTile(m_stealthTiles[i], GameConfig.current.ui.GetVisionColor(s_visions[i]), stealth, vision, occultation, _areStatsVisible);
			if (_areStatsVisible)
				stealthTip.Append(TextTooltip.Line(vision, stealth.ToPercentText() + (occultation != null ? " · " + occultation : "")));
		}
		m_stealthTooltip.Init(localization.Get(LocalizationKey.stat_block_stealth), stealthTip.ToString());

		SetBonuses(shown, shownData, _areStatsVisible);
	}

	private void SetCell ( StatCell _cell, StatType _stat, StatDescriptions _current, StatDescriptions _shown, bool _isVisible, bool _isPreview, bool _animatesFill )
	{
		float value = _isVisible ? Value(_shown, _stat) : 0f;
		float baseValue = Value(_current, _stat);
		_cell.value.text = _isVisible ? Mathf.RoundToInt(value * 100f).ToString() : "?";
		UIMotion.Fill(_cell.fill, value, _animatesFill);
		SetDelta(_cell.delta, _isPreview, Delta(_shown, _current, _stat, 100f), false);

		bool hasSegment = _isPreview && !Mathf.Approximately(value, baseValue);
		_cell.deltaSegment.gameObject.SetActive(hasSegment);
		if (hasSegment)
		{
			RectTransform segment = _cell.deltaSegment.rectTransform;
			segment.anchorMin = new Vector2(Mathf.Clamp01(Mathf.Min(value, baseValue)), 0f);
			segment.anchorMax = new Vector2(Mathf.Clamp01(Mathf.Max(value, baseValue)), 1f);
			_cell.deltaSegment.color = value > baseValue ? m_upColor : m_downColor;
		}

		_cell.tooltip.Init(_stat.GetLocalizedTitle(), _stat.GetLocalizedTip());
	}

	private void SetDelta ( TextMeshProUGUI _tmp, bool _isShown, int _delta, bool _isCost )
	{
		bool isVisible = _isShown && _delta != 0;
		_tmp.gameObject.SetActive(isVisible);
		if (!isVisible)
			return;

		_tmp.text = (_delta > 0 ? "+" : "-") + Mathf.Abs(_delta);
		_tmp.color = (_delta > 0) != _isCost ? m_upColor : m_downColor;
	}

	private void SetReactor ( EntitySavedData _data, bool _isVisible )
	{
		ReactorEquipmentData reactor = _isVisible ? _data.ReactorData : null;
		EntityActionData ability = reactor != null ? reactor.SpecialAbility : null;
		m_reactorPill.SetActive(ability != null);
		if (ability == null)
			return;

		LocalizationManager localization = LocalizationManager.Instance;
		bool isUnfed = _data.TryGetUnfedAbility(out _);
		Color color = isUnfed ? m_downColor : m_textColor;
		m_reactorIcon.sprite = ability.icon;
		m_reactorIcon.color = color;
		m_reactorTMP.text = SpecialAbilityState.GetChargeMax(ability, reactor).ToString();
		m_reactorTMP.color = color;

		StringBuilder tip = new(TextTooltip.Line(localization.Get(LocalizationKey.tooltip_ability_charges), reactor.GetChargesText()).TrimStart());
		tip.Append(TextTooltip.Line(localization.Get(LocalizationKey.tooltip_ability_recharge), reactor.GetRatioText()));
		tip.Append(TextTooltip.ROWS_GAP).Append("\n").Append(localization.Get(LocalizationKey.keyword_special_ability_note));
		if (isUnfed)
			tip.Append(TextTooltip.ROWS_GAP).Append("\n<color=#").Append(ColorUtility.ToHtmlStringRGB(m_downColor)).Append(">")
				.Append(string.Format(localization.Get(LocalizationKey.entity_config_unfed_reactor), ability.GetLocalizedName(), ability.GetCarrierTypeLabel())).Append("</color>");
		m_reactorTooltip.Init(ability.GetLocalizedName(), tip.ToString(), ability.icon, null);
	}

	private void SetTile ( StatTile _tile, Color _color, float _value, string _name, string _tip, bool _isVisible )
	{
		float alpha = _isVisible && Mathf.Abs(_value) >= .005f ? 1f : m_zeroAlpha;
		Color textColor = _isVisible && _value < 0f ? m_downColor : m_textColor;
		_tile.icon.color = new Color(_color.r, _color.g, _color.b, alpha);
		_tile.value.color = new Color(textColor.r, textColor.g, textColor.b, alpha);
		_tile.value.text = _isVisible ? Mathf.RoundToInt(_value * 100f).ToString() : "?";
		string value = _isVisible ? _value.ToPercentText() : "?";
		_tile.tooltip.Init(_name, string.IsNullOrEmpty(_tip) ? value : value + "\n" + _tip, _tile.icon.sprite, _color);
	}


	private void SetBonuses ( StatDescriptions _stats, EntitySavedData _data, bool _isVisible )
	{
		m_bonuses.Clear();
		if (_isVisible)
		{
			GameConfig.UI ui = GameConfig.current.ui;
			AddBonuses(ui.damageStats, _stats);
			AddBonuses(ui.resistanceStats, _stats);
			AddBonuses(ui.statusStats, _stats);
			AddConditionalBonuses(_data);
		}

		int regularCount = CountFittingChips();
		bool hasOverflow = regularCount < m_bonuses.Count;
		for (int i = 0; i < m_bonusChips.Length; i++)
		{
			bool isOverflowChip = hasOverflow && i == regularCount;
			m_bonusChips[i].root.SetActive(i < regularCount || isOverflowChip);
			if (i < regularCount)
				SetChip(m_bonusChips[i], m_bonuses[i]);
			else if (isOverflowChip)
				SetOverflowChip(m_bonusChips[i], regularCount);
		}

		m_bonusFlow.gameObject.SetActive(_isVisible);
		m_noBonusTMP.gameObject.SetActive(m_bonuses.Count == 0);
		m_hiddenLine.SetActive(!_isVisible);
	}

	private int CountFittingChips ()
	{
		int total = m_bonuses.Count;
		if (total <= m_bonusChips.Length && CountLines(total, false) <= c_maxBonusLines)
			return total;

		int count = Mathf.Min(total, m_bonusChips.Length) - 1;
		while (count > 0 && CountLines(count, true) > c_maxBonusLines)
			count--;
		return count;
	}

	private int CountLines ( int _chipCount, bool _hasOverflow )
	{
		float available = ((RectTransform)transform).rect.width;
		int lines = 1;
		float x = 0f;
		for (int i = 0; i < (_hasOverflow ? _chipCount + 1 : _chipCount); i++)
		{
			float width = ChipWidth(m_bonusChips[i], i < _chipCount ? ChipLabel(m_bonuses[i]) : OverflowLabel(_chipCount));
			if (x > 0f && x + width > available)
			{
				lines++;
				x = 0f;
			}
			x += width + m_bonusFlow.HorizontalSpacing;
		}
		return lines;
	}

	private static float ChipWidth ( BonusChip _chip, string _label )
	{
		HorizontalLayoutGroup layout = _chip.root.GetComponent<HorizontalLayoutGroup>();
		return layout.padding.horizontal + layout.spacing + LayoutUtility.GetPreferredWidth(_chip.icon.rectTransform) + _chip.label.GetPreferredValues(_label).x;
	}

	private string OverflowLabel ( int _from )
	{
		return "+" + (m_bonuses.Count - _from);
	}

	private static string ChipLabel ( StatDescription _description )
	{
		return _description.SignedValue + " " + _description.ID.GetLocalizedShortTitle();
	}

	private void AddBonuses ( StatType[] _family, StatDescriptions _stats )
	{
		foreach (StatType stat in _family)
			if (stat != StatType.BonusHp && _stats.TryGetValue(stat, out StatDescription description) && description.floatValue != 0f)
				m_bonuses.Add(description);
	}

	private void AddConditionalBonuses ( EntitySavedData _data )
	{
		foreach (ChipsetEquipmentData.ConditionalStatBonus chipsetBonus in _data.GetChipsetBonuses())
		{
			if (chipsetBonus.conditionType == Condition.ConditionType.Noone || chipsetBonus.bonus.value == 0f)
				continue;

			StatDescription description = chipsetBonus.bonus.GetDescription();
			description.condition = chipsetBonus.conditionType;
			m_bonuses.Add(description);
		}
	}

	private void SetChip ( BonusChip _chip, StatDescription _bonus )
	{
		Color color = GameConfig.current.ui.GetBonusColor(_bonus.ID);
		Paint(_chip, color, _bonus.IsConditional);
		_chip.label.text = ChipLabel(_bonus);
		_chip.label.fontStyle = _bonus.IsConditional ? FontStyles.Italic : FontStyles.Normal;

		string tip = _bonus.ID.GetLocalizedTip();
		if (_bonus.IsConditional)
			tip = (string.IsNullOrEmpty(tip) ? "" : tip + "\n") + _bonus.condition.GetLocalizedActivation();
		_chip.tooltip.Init(_bonus.title, tip, _chip.icon.sprite, color);
	}

	private void SetOverflowChip ( BonusChip _chip, int _from )
	{
		Paint(_chip, m_neutralColor, false);
		_chip.label.text = OverflowLabel(_from);
		_chip.label.fontStyle = FontStyles.Normal;

		StringBuilder lines = new();
		for (int i = _from; i < m_bonuses.Count; i++)
		{
			if (lines.Length > 0)
				lines.Append('\n');
			lines.Append(m_bonuses[i].FullTitle).Append(' ').Append(m_bonuses[i].SignedValue);
		}
		_chip.tooltip.Init(LocalizationManager.Instance.Get(LocalizationKey.stat_block_more), lines.ToString());
	}

	private void Paint ( BonusChip _chip, Color _color, bool _isConditional )
	{
		_chip.fill.color = Color.Lerp(m_chipBaseColor, new Color(_color.r, _color.g, _color.b, m_chipBaseColor.a), m_chipFillTint);
		_chip.frame.color = new Color(_color.r, _color.g, _color.b, _isConditional ? m_conditionalFrameAlpha : m_chipFrameAlpha);
		_chip.icon.color = _color;
	}

	private static string VisionTip ( VisionType _vision, EntitySavedData _data )
	{
		GameConfig.GameSettings rules = GameConfig.current.game;
		return NeuronalMembraneEquipmentData.GetVisionTip(_vision, _data.GetOpticRange(), _data.GetVisionRange()
			, _data.GetVisionRange(Mathf.Max(rules.heatedThermicRange, rules.rangePerVisionType[_vision])));
	}

	private static float Value ( StatDescriptions _stats, StatType _stat )
	{
		return _stats.TryGetValue(_stat, out StatDescription description) ? description.floatValue : 0f;
	}

	private static int Delta ( StatDescriptions _shown, StatDescriptions _current, StatType _stat, float _scale )
	{
		return Mathf.RoundToInt(Value(_shown, _stat) * _scale) - Mathf.RoundToInt(Value(_current, _stat) * _scale);
	}
}
