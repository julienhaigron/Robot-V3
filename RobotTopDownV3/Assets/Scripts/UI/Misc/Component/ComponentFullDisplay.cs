using System;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DisplayMode = ComponentDisplay.DisplayMode;
using StatDescription = EntityEquipmentData.StatDescription;
using StatType = EntityEquipmentData.SecondaryStat.StatType;
using VisionType = NeuronalMembraneEquipmentData.VisionTypes;

public class ComponentFullDisplay : MonoBehaviour
{
	[Serializable]
	private struct Pill
	{
		public GameObject root;
		public Image icon;
		public TextMeshProUGUI value;
		public TextMeshProUGUI label;
		public ToolTipTrigger tooltip;
	}

	[Serializable]
	private struct Gauge
	{
		public TextMeshProUGUI value;
		public RectTransform fill;
		public ToolTipTrigger tooltip;
	}

	[Serializable]
	private struct ActionRow
	{
		public GameObject root;
		public Image icon;
		public TextMeshProUGUI name;
		public TextMeshProUGUI damage;
		public TextMeshProUGUI range;
		public Image[] ticks;
		public ToolTipTrigger tooltip;
	}

	[Serializable]
	private struct BonusLine
	{
		public GameObject root;
		public Image icon;
		public TextMeshProUGUI value;
		public TextMeshProUGUI title;
		public TextMeshProUGUI description;
	}

	private static readonly VisionType[] s_visions = { VisionType.Optic, VisionType.Thermic, VisionType.Radar };

	[SerializeField] private GameObject m_details;
	[SerializeField] private GameObject m_emptyHint;
	[SerializeField] private ContentSwap m_swap;

	[Header("Header")]
	[SerializeField] private Image m_componentTypeIcon;
	[SerializeField] private Image m_corpIcon;
	[SerializeField] private TextMeshProUGUI m_titleTMP;
	[SerializeField] private TextMeshProUGUI m_summaryTMP;
	[SerializeField] private Image m_costIcon;
	[SerializeField] private TextMeshProUGUI m_costTMP;

	[Header("Body")]
	[SerializeField] private RectTransform m_body;
	[SerializeField] private GameObject m_pillsRoot;
	[SerializeField] private Pill[] m_pills;
	[SerializeField] private GameObject m_gaugesRoot;
	[SerializeField] private Gauge m_rangedAccuracy;
	[SerializeField] private Gauge m_rangedEvasion;
	[SerializeField] private Gauge m_meleeAccuracy;
	[SerializeField] private Gauge m_meleeEvasion;
	[SerializeField] private GameObject m_actionsRoot;
	[SerializeField] private GameObject m_damageHeader;
	[SerializeField] private GameObject m_rangeHeader;
	[SerializeField] private ActionRow[] m_actionRows;
	[SerializeField] private GameObject m_abilityRoot;
	[SerializeField] private Image m_abilityIcon;
	[SerializeField] private TextMeshProUGUI m_abilityNameTMP;
	[SerializeField] private TextMeshProUGUI m_abilityChargesTMP;
	[SerializeField] private TextMeshProUGUI m_abilityDescriptionTMP;
	[SerializeField] private ToolTipTrigger m_abilityTooltip;
	[SerializeField] private BonusLine[] m_bonusLines;
	[SerializeField] private TextMeshProUGUI m_noteTMP;

	[Header("Footer")]
	[SerializeField] private TextMeshProUGUI m_gestureTMP;
	[SerializeField] private TextMeshProUGUI m_recyclingDurationTMP;

	[Header("Style")]
	[SerializeField] private Sprite m_energyIcon;
	[SerializeField] private Sprite m_hpIcon;
	[SerializeField] private Sprite m_visionIcon;
	[SerializeField] private Sprite m_bonusIcon;
	[SerializeField] private Color m_textColor = new(.93f, .95f, .97f);
	[SerializeField] private Color m_energyColor = new(.96f, .84f, .43f);
	[SerializeField] private Color m_hpColor = new(.32f, .89f, .49f);
	[SerializeField] private Color m_gainColor = new(.32f, .89f, .49f);
	[SerializeField] private Color m_mainKindColor = new(1f, .52f, .48f);
	[SerializeField] private Color m_preparationColor = new(1f, .7f, .24f);
	[SerializeField] private Color m_performColor = new(.32f, .89f, .49f);
	[SerializeField] private Color m_cooldownColor = new(.6f, .66f, .79f);

	private ComponentDisplay m_currentDisplayedComponent;
	private GameDatas.PlayerSave.Component m_shownComponent;
	private DisplayMode m_displayMode;
	private int m_pillCount;
	private int m_bonusCount;

	private static LocalizationManager Localization => LocalizationManager.Instance;

	private void Awake ()
	{
		ComponentDisplay.onDisplayHovered += OnComponentHovered;
	}

	private void OnDestroy ()
	{
		ComponentDisplay.onDisplayHovered -= OnComponentHovered;
	}

	private void OnEnable ()
	{
		LocalizationManager.onLanguageChanged += Refresh;
	}

	private void OnDisable ()
	{
		LocalizationManager.onLanguageChanged -= Refresh;
	}

	public void Init ( GameDatas.PlayerSave.Component _componentSavedData, DisplayMode _displayMode = DisplayMode.Hangar )
	{
		if (_componentSavedData != null && m_shownComponent != null && _componentSavedData != m_shownComponent)
			m_swap.Play();
		m_shownComponent = _componentSavedData;
		m_displayMode = _displayMode;

		ShowGesture(null);
		Refresh();
	}

	private void Refresh ()
	{
		EntityEquipmentData component = m_shownComponent?.GetData<EntityEquipmentData>();
		m_details.SetActive(component != null);
		m_emptyHint.SetActive(component == null);
		if (component == null)
			return;

		RefreshHeader(component);
		RefreshBody(component);
		RefreshRecyclingDuration(component);
	}

	private void RefreshHeader ( EntityEquipmentData _component )
	{
		string faction = EntityEquipmentData.GetLocalizedFactionName(_component.faction);
		m_componentTypeIcon.sprite = GameAssets.current.ui.componentIcons[_component.GetEquipmentType()];
		m_corpIcon.gameObject.SetActive(!string.IsNullOrEmpty(faction));
		m_corpIcon.sprite = GameAssets.current.ui.corporationsIcons[_component.faction];
		m_titleTMP.text = _component.GetLocalizedName();

		string kind = _component.IsMainComponent()
			? "<color=#" + ColorUtility.ToHtmlStringRGB(m_mainKindColor) + ">" + Localization.Get(LocalizationKey.hub_repair_main) + "</color>"
			: Localization.Get(LocalizationKey.hub_repair_secondary);
		m_summaryTMP.text = EntityEquipmentData.GetLocalizedTypeName(_component.GetEquipmentType()) + " · " + kind
			+ (string.IsNullOrEmpty(faction) ? "" : " · " + faction);

		if (m_displayMode == DisplayMode.Hangar)
		{
			SetCost(m_energyIcon, _component.energyCost.ToString(), m_energyColor);
			return;
		}

		bool isRecycling = m_displayMode == DisplayMode.RecyclingStation;
		Tuple<CurrencyType, ulong> price = ComponentDisplay.GetDisplayedPrice(_component, m_displayMode);
		SetCost(GameAssets.current.currencies[price.Item1].icon, (isRecycling ? "+ " : "") + price.Item2, isRecycling ? m_gainColor : m_textColor);
	}

	private void SetCost ( Sprite _icon, string _value, Color _color )
	{
		m_costIcon.sprite = _icon;
		m_costIcon.color = _color;
		m_costTMP.text = _value;
		m_costTMP.color = _color;
	}

	private void RefreshBody ( EntityEquipmentData _component )
	{
		m_pillCount = 0;
		m_bonusCount = 0;
		string note = null;

		if (m_displayMode != DisplayMode.Hangar)
			AddStatPill(m_energyIcon, m_energyColor, _component.energyCost.ToString(), LocalizationKey.component_card_energy, StatType.EnergyCost);

		switch (_component)
		{
			case FrameEquipmentData frame:
				AddStatPill(m_hpIcon, m_hpColor, frame.maxHealth.ToString(), LocalizationKey.stat_short_bonus_hp, StatType.BaseHp);
				AddStatPill(m_energyIcon, m_energyColor, frame.energyCapacity.ToString(), LocalizationKey.component_card_capacity, StatType.EnergyProduced);
				AddSlotPill(EntityEquipmentData.EquipmentType.Armor, frame.armouringSlotAvailable, StatType.ArmourySlot);
				AddSlotPill(EntityEquipmentData.EquipmentType.Occultor, frame.occultorSlotAvailable, StatType.OccultorSlot);
				AddEffectPills(frame);
				foreach (EntityEquipmentData.SecondaryStat bonus in frame.statBonuses)
					AddBonusPill(bonus.GetDescription());
				break;
			case BrainEquipmentData brain:
				AddSlotPill(EntityEquipmentData.EquipmentType.Chipset, brain.chipsetSlotAvailable, StatType.ChipsetSlot);
				SetGauge(m_rangedAccuracy, brain.distanceAccuracy, StatType.DistanceAccuracy);
				SetGauge(m_rangedEvasion, brain.distanceEvasion, StatType.DistanceEvasion);
				SetGauge(m_meleeAccuracy, brain.agility, StatType.MeleeAccuracy);
				SetGauge(m_meleeEvasion, brain.meleeEvasion, StatType.MeleeEvasion);
				break;
			case NeuronalMembraneEquipmentData membrane:
				AddVisionPill(membrane.visionType);
				AddSlotPill(EntityEquipmentData.EquipmentType.Weapon, membrane.equipmentSlotAvailable, StatType.EquipmentSlot, LocalizationKey.component_card_equipment);
				note = membrane.GetSenseSummary();
				break;
			case ReactorEquipmentData reactor:
				if (reactor.energyCapacityBonus > 0)
					AddStatPill(m_energyIcon, m_energyColor, "+" + reactor.energyCapacityBonus, LocalizationKey.component_card_capacity, StatType.EnergyProduced);
				note = reactor.SpecialAbility == null ? Localization.Get(LocalizationKey.component_card_no_ability) : null;
				break;
			case OccultorEquipmentData occultor:
				foreach (VisionType vision in s_visions)
					if (occultor.GetCamo(vision) > 0f)
						AddBonus(m_visionIcon, GameConfig.current.ui.GetVisionColor(vision), occultor.GetCamo(vision).ToPercentText()
							, NeuronalMembraneEquipmentData.GetCamoStat(vision).GetLocalizedTitle(), NeuronalMembraneEquipmentData.GetOccultationText(vision).FirstCharToUpper(), false);
				foreach (EntityEquipmentData.SecondaryStat bonus in occultor.statBonuses)
					AddStatBonus(bonus.GetDescription());
				break;
			case ArmorEquipmentData armor:
				foreach (EntityEquipmentData.SecondaryStat bonus in armor.statBonuses)
					AddStatBonus(bonus.GetDescription());
				break;
			case ChipsetEquipmentData chipset:
				foreach (StatDescription bonus in chipset.GetBonusDescriptions())
					AddStatBonus(bonus);
				AddEffectBonuses(chipset);
				break;
		}

		for (int i = m_pillCount; i < m_pills.Length; i++)
			m_pills[i].root.SetActive(false);
		for (int i = m_bonusCount; i < m_bonusLines.Length; i++)
			m_bonusLines[i].root.SetActive(false);
		m_pillsRoot.SetActive(m_pillCount > 0);
		m_gaugesRoot.SetActive(_component is BrainEquipmentData);
		m_noteTMP.gameObject.SetActive(!string.IsNullOrEmpty(note));
		m_noteTMP.text = note;

		RefreshActions(_component);
		RefreshAbility(_component as ReactorEquipmentData);
		FitBody();
	}

	private void FitBody ()
	{
		m_body.localScale = Vector3.one;
		LayoutRebuilder.ForceRebuildLayoutImmediate(m_body);
		float contentHeight = LayoutUtility.GetPreferredHeight(m_body);
		if (contentHeight > m_body.rect.height)
			m_body.localScale = Vector3.one * (m_body.rect.height / contentHeight);
	}

	private void AddPill ( Sprite _icon, Color _color, string _value, string _label, string _tipTitle, string _tip )
	{
		if (m_pillCount >= m_pills.Length)
			return;

		Pill pill = m_pills[m_pillCount++];
		pill.root.SetActive(true);
		pill.icon.sprite = _icon;
		pill.icon.color = _color;
		pill.value.text = _value;
		pill.label.gameObject.SetActive(!string.IsNullOrEmpty(_label));
		pill.label.text = _label;
		pill.tooltip.Init(_tipTitle, _tip, _icon, _color);
	}

	private void AddStatPill ( Sprite _icon, Color _color, string _value, LocalizationKey _label, StatType _stat )
	{
		AddPill(_icon, _color, _value, Localization.Get(_label), _stat.GetLocalizedTitle(), _stat.GetLocalizedTip());
	}

	private void AddSlotPill ( EntityEquipmentData.EquipmentType _type, int _count, StatType _stat, LocalizationKey? _label = null )
	{
		if (_count > 0)
			AddPill(GameAssets.current.ui.componentIcons[_type], m_textColor, "×" + _count
				, _label.HasValue ? Localization.Get(_label.Value) : EntityEquipmentData.GetLocalizedTypeName(_type).ToLowerInvariant(), _stat.GetLocalizedTitle(), _count.ToString());
	}

	private void AddVisionPill ( VisionType _vision )
	{
		GameConfig.GameSettings rules = GameConfig.current.game;
		int range = rules.rangePerVisionType[_vision];
		AddPill(m_visionIcon, GameConfig.current.ui.GetVisionColor(_vision), _vision.GetLocalizedTitle(), null, StatType.VisionType.GetLocalizedTitle()
			, NeuronalMembraneEquipmentData.GetVisionTip(_vision, rules.rangePerVisionType[VisionType.Optic], range, Mathf.Max(range, rules.heatedThermicRange)));
	}

	private void AddBonusPill ( StatDescription _bonus )
	{
		AddPill(m_bonusIcon, GameConfig.current.ui.GetBonusColor(_bonus.ID), _bonus.SignedValue, _bonus.ID.GetLocalizedShortTitle(), _bonus.title, _bonus.ID.GetLocalizedTip());
	}

	private void AddEffectPills ( EntityEquipmentData _component )
	{
		foreach (AEntityPassiveEffect.PassiveEffectContainer effect in _component.GetPassiveEffects())
			AddPill(m_bonusIcon, GameConfig.current.ui.damageBonusColor, GameAssets.current.game.entityEffects[effect.enumID].GetLocalizedName(), null
				, StatType.PassiveEffect.GetLocalizedTitle(), effect.conditionType.GetLocalizedActivation());
	}

	private void AddEffectBonuses ( EntityEquipmentData _component )
	{
		foreach (AEntityPassiveEffect.PassiveEffectContainer effect in _component.GetPassiveEffects())
			AddBonus(m_bonusIcon, GameConfig.current.ui.damageBonusColor, null, GameAssets.current.game.entityEffects[effect.enumID].GetLocalizedName()
				, effect.conditionType.GetLocalizedActivation(), effect.conditionType != Condition.ConditionType.Noone);
	}

	private void AddStatBonus ( StatDescription _bonus )
	{
		AddBonus(null, GameConfig.current.ui.GetBonusColor(_bonus.ID), _bonus.SignedValue, _bonus.title
			, _bonus.IsConditional ? _bonus.condition.GetLocalizedActivation() : _bonus.ID.GetLocalizedTip(), _bonus.IsConditional);
	}

	private void AddBonus ( Sprite _icon, Color _color, string _value, string _title, string _description, bool _isConditional )
	{
		if (m_bonusCount >= m_bonusLines.Length)
			return;

		BonusLine line = m_bonusLines[m_bonusCount++];
		line.root.SetActive(true);
		line.icon.gameObject.SetActive(_icon != null);
		line.icon.sprite = _icon;
		line.icon.color = _color;
		line.value.gameObject.SetActive(!string.IsNullOrEmpty(_value));
		line.value.text = _value;
		line.value.color = _color;
		line.title.text = _title;
		line.title.fontStyle = _isConditional ? FontStyles.Italic : FontStyles.Normal;
		line.description.gameObject.SetActive(!string.IsNullOrEmpty(_description));
		line.description.text = _description;
	}

	private static void SetGauge ( Gauge _gauge, float _value, StatType _stat )
	{
		_gauge.value.text = _value.ToPercent().ToString();
		UIMotion.Fill(_gauge.fill, _value, _gauge.fill.gameObject.activeInHierarchy);
		_gauge.tooltip.Init(_stat.GetLocalizedTitle(), _stat.GetLocalizedTip());
	}

	private void RefreshActions ( EntityEquipmentData _component )
	{
		List<ActionTooltipContent> actions = _component.GetKnownActions().Where(_data => !_data.IsSpecialAbility)
			.Select(_data => new ActionTooltipContent(_data, null)).ToList();
		m_actionsRoot.SetActive(actions.Count > 0);
		m_damageHeader.SetActive(actions.Any(_action => _action.HasDamage));
		m_rangeHeader.SetActive(actions.Any(_action => _action.HasRange));

		for (int i = 0; i < m_actionRows.Length; i++)
		{
			bool isUsed = i < actions.Count;
			m_actionRows[i].root.SetActive(isUsed);
			if (isUsed)
				SetAction(m_actionRows[i], actions[i]);
		}
	}

	private void SetAction ( ActionRow _row, ActionTooltipContent _action )
	{
		_row.icon.sprite = _action.data.icon;
		_row.name.text = _action.Name;
		_row.damage.text = !_action.HasDamage ? "" : _action.data.baseDamage + (_action.hits > 1 ? " ×" + _action.hits : "");
		_row.range.text = _action.HasRange ? _action.RangeValue : "";
		_row.tooltip.InitAction(_action.data);

		int total = _action.HasTempo ? _action.preparation + _action.Duration + _action.cooldown : 0;
		for (int i = 0; i < _row.ticks.Length; i++)
		{
			_row.ticks[i].gameObject.SetActive(i < total);
			_row.ticks[i].color = i < _action.preparation ? m_preparationColor : i < _action.preparation + _action.Duration ? m_performColor : m_cooldownColor;
		}
	}

	private void RefreshAbility ( ReactorEquipmentData _reactor )
	{
		EntityActionData ability = _reactor != null ? _reactor.SpecialAbility : null;
		m_abilityRoot.SetActive(ability != null);
		if (ability == null)
			return;

		m_abilityIcon.sprite = ability.icon;
		m_abilityNameTMP.text = ability.GetLocalizedName();
		m_abilityChargesTMP.text = string.Format(Localization.Get(LocalizationKey.component_card_ability_charges)
			, SpecialAbilityState.GetChargeMax(ability, _reactor), SpecialAbilityState.GetRatio(ability, _reactor), ability.GetCarrierTypeLabel());
		m_abilityDescriptionTMP.text = ability.GetLocalizedDescription();
		m_abilityTooltip.InitAction(ability, _reactor);
	}

	private void RefreshRecyclingDuration ( EntityEquipmentData _component )
	{
		bool isRecycling = m_displayMode == DisplayMode.RecyclingStation;
		m_recyclingDurationTMP.gameObject.SetActive(isRecycling);
		if (!isRecycling)
			return;

		int duration = _component.GetRecyclingDuration();
		LocalizationKey key = duration <= 0 ? LocalizationKey.hub_recycling_time_instant
			: duration == 1 ? LocalizationKey.hub_recycling_time_one : LocalizationKey.hub_recycling_time_many;
		m_recyclingDurationTMP.text = string.Format(Localization.Get(key), duration);
	}

	private void ShowGesture ( ComponentDisplay _display )
	{
		GestureContainer origin = _display != null ? _display.CurrentContainer : null;
		Gesture gesture = origin != null ? origin.ResolveGesture(_display) : Gesture.Refused(Gesture.Refusal.Silent);
		m_gestureTMP.gameObject.SetActive(!gesture.IsSilent);
		if (gesture.IsSilent)
			return;

		string label = gesture.GetLabel(_display);
		m_gestureTMP.text = gesture.IsValid ? string.Format(Localization.Get(LocalizationKey.component_gesture_double_click), label) : label;
		m_gestureTMP.color = gesture.IsValid ? GestureFeedback.ColorOf(gesture.kind) : GestureFeedback.RefusalColor;
	}

	private void OnComponentHovered ( ComponentDisplay _display )
	{
		if (!gameObject.activeInHierarchy)
			return;

		if (_display != m_currentDisplayedComponent)
		{
			m_currentDisplayedComponent = _display;
			Init(_display.SavedData, _display.CurrentDisplayMode);
		}

		ShowGesture(_display);
	}
}
