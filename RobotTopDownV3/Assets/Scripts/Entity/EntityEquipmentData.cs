using UnityEngine;
using Sirenix.OdinInspector;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class EntityEquipmentData : AParsableScriptableObject
{
	[Parsing("Faction")]
	public EntityFaction faction;
	//public EquipmentType type;
	public Sprite icon;
	[Parsing("Name")]
	public string displayName = "default";

	[BoxGroup(GroupID = "Stat"), Parsing("Energy Cost")]
	public int energyCost;
	[BoxGroup(GroupID = "Actions"), Parsing("Actions")]
	public EntityActionEnumID[] knownedActions;
	[BoxGroup(GroupID = "PassiveEffects"), Parsing("Passive Ability")]
	public AEntityPassiveEffect.PassiveEffectContainer[] passiveEffects;
	[Parsing("Credit Cost")]
	public ulong creditCost;

	public int recyclingDurationAmount = 1;
	public int reparingDurationAmount = 1;
	[Parsing("Can Drop")]
	public bool canDropRandomly = true;
	[Parsing("Blueprint")]
	public bool requiresBlueprint = true;
	[Parsing("Palier"), Min(1)]
	public int blueprintTier = 1;

	[System.Serializable]
	public enum EquipmentType { Frame, Brain, Reactor, Occultor, NeuronalMembrane, Weapon, Tool, Armor, Chipset }

	public static string GetLocalizedTypeName ( EquipmentType _type )
	{
		switch (_type)
		{
			case EquipmentType.Frame:
				return LocalizationManager.Instance.Get(LocalizationKey.component_type_frame);
			case EquipmentType.Brain:
				return LocalizationManager.Instance.Get(LocalizationKey.component_type_brain);
			case EquipmentType.Reactor:
				return LocalizationManager.Instance.Get(LocalizationKey.component_type_reactor);
			case EquipmentType.Occultor:
				return LocalizationManager.Instance.Get(LocalizationKey.component_type_occultor);
			case EquipmentType.NeuronalMembrane:
				return LocalizationManager.Instance.Get(LocalizationKey.component_type_neuronal_membrane);
			case EquipmentType.Weapon:
				return LocalizationManager.Instance.Get(LocalizationKey.component_type_weapon);
			case EquipmentType.Tool:
				return LocalizationManager.Instance.Get(LocalizationKey.component_type_tool);
			case EquipmentType.Armor:
				return LocalizationManager.Instance.Get(LocalizationKey.component_type_armor);
			case EquipmentType.Chipset:
				return LocalizationManager.Instance.Get(LocalizationKey.component_type_chipset);
			default:
				return _type.ToString();
		}
	}

	protected override string GetSheetID ()
	{
		return GameConfig.current.parsing.componentGUIDPerPage[GetEquipmentType()];
	}

	public enum EntityFaction
	{
		Noone = 0,
		Psy = 2,
		Paladin = 3,
		Commando = 4,
		Dummy = 5,
		Starting = 6
	}

	public static string GetLocalizedFactionName ( EntityFaction _faction )
	{
		return _faction switch
		{
			EntityFaction.Psy => LocalizationManager.Instance.Get(LocalizationKey.faction_psy),
			EntityFaction.Paladin => LocalizationManager.Instance.Get(LocalizationKey.faction_paladin),
			EntityFaction.Commando => LocalizationManager.Instance.Get(LocalizationKey.faction_commando),
			_ => ""
		};
	}

	public static CurrencyType GetFactionCurrency ( EntityFaction _faction )
	{
		return _faction switch
		{
			EntityFaction.Psy => CurrencyType.PsyCredit,
			EntityFaction.Paladin => CurrencyType.PaladinCredit,
			EntityFaction.Commando => CurrencyType.CommandoCredit,
			_ => CurrencyType.SoftCurrency
		};
	}

	[System.Serializable]
	public class StatDescription
	{
		public SecondaryStat.StatType ID;
		public string customTitle;
		public bool isInfo;
		public string title => string.IsNullOrEmpty(customTitle) ? ID.GetLocalizedTitle() : customTitle;
		public string stringValue;
		public float floatValue;
		public Condition.ConditionType condition;

		public bool IsConditional => condition != Condition.ConditionType.Noone;
		public string FullTitle => IsConditional ? title + " <i>(" + condition.GetLocalizedTitle() + ")</i>" : title;
		public string DisplayValue => string.IsNullOrEmpty(stringValue) ? floatValue.ToString("0.##") : stringValue;
		public string SignedValue => (floatValue > 0f ? "+" : "")
			+ (Format == SecondaryStat.StatTypeFormat.Percentage ? floatValue.ToPercentText() : Mathf.RoundToInt(floatValue).ToString());

		public SecondaryStat.StatTypeFormat Format => GameConfig.current.meta.formatPerStartTypeDictionary[ID];

		public void Add(StatDescription _statDescription )
		{
			switch (Format)
			{
				case SecondaryStat.StatTypeFormat.Int:
					floatValue += _statDescription.floatValue;
					if(string.IsNullOrEmpty(stringValue))
						stringValue = null;
					else
						stringValue = floatValue.ToString();
					break;
				case SecondaryStat.StatTypeFormat.Percentage:
					floatValue += _statDescription.floatValue;
					stringValue = (floatValue*100) + " %";
					break;
				case SecondaryStat.StatTypeFormat.Cell:
					floatValue += _statDescription.floatValue;
					stringValue = floatValue + " C";
					break;
				case SecondaryStat.StatTypeFormat.String:
					if(!string.IsNullOrEmpty(_statDescription.stringValue))
						stringValue += ", " + _statDescription.stringValue;
					break;
			}
		}

		public void Remove(StatDescription _statDescription )
		{
			switch (GameConfig.current.meta.formatPerStartTypeDictionary[ID])
			{
				case SecondaryStat.StatTypeFormat.Int:
					floatValue -= _statDescription.floatValue;
					stringValue = null;
					break;
				case SecondaryStat.StatTypeFormat.Percentage:
					floatValue -= _statDescription.floatValue;
					stringValue = (floatValue * 100) + " %";
					break;
				case SecondaryStat.StatTypeFormat.Cell:
					floatValue -= _statDescription.floatValue;
					stringValue = floatValue + " C";
					break;
				case SecondaryStat.StatTypeFormat.String:
					if (!string.IsNullOrEmpty(_statDescription.stringValue))
						stringValue.Replace(_statDescription.stringValue, "");
					break;
			}
		}
	}

	public virtual StatDescription[] GetDesciption ()
	{
		List<StatDescription> description = new();
		description.Add(new() { ID = SecondaryStat.StatType.EnergyCost, floatValue = energyCost, stringValue = energyCost.ToString() });

		if (passiveEffects != null && passiveEffects.Length > 0)
		{
			string allStatesInString = "";
			for (int i = 0; i < passiveEffects.Length; i++)
			{
				if (passiveEffects[i].enumID == EntityPassiveEffectEnumID.Unknown)
					continue;
				allStatesInString += GameAssets.current.game.entityEffects[passiveEffects[i].enumID].GetLocalizedName() + (i + 1 < passiveEffects.Length ? ", " : "");
			}
			description.Add(new() { ID = SecondaryStat.StatType.PassiveEffect, floatValue = 0, stringValue = allStatesInString });
		}
		if (knownedActions != null && knownedActions.Length > 0)
		{
			string allActionsInString = "";
			for (int i = 0; i < knownedActions.Length; i++)
			{
				if(knownedActions[i] != EntityActionEnumID.Unknowned && GameAssets.current.game.entityActionsData.ContainsKey(knownedActions[i]))
					allActionsInString += ToolTipManager.ActionLink(knownedActions[i], GameAssets.current.game.entityActionsData[knownedActions[i]].GetLocalizedName(), this) + (i + 1 < knownedActions.Length ? ", " : "");
			}
			description.Add(new() { ID = SecondaryStat.StatType.Action, floatValue = 0, stringValue = allActionsInString });

			string damage = GetDamageText();
			if (!string.IsNullOrEmpty(damage))
				description.Add(new() { ID = SecondaryStat.StatType.BaseDamage, stringValue = damage, isInfo = true });
		}

		return description.ToArray();
	}

	protected static StatDescription Info ( string _title, string _value )
	{
		return new() { ID = SecondaryStat.StatType.States, customTitle = _title, stringValue = _value, isInfo = true };
	}

	public IEnumerable<string> GetAbilityNames ()
	{
		return GetPassiveEffects().Select(effect => GameAssets.current.game.entityEffects[effect.enumID].GetLocalizedName())
			.Concat(GetKnownActions().Select(data => data.GetLocalizedName()));
	}

	public IEnumerable<AEntityPassiveEffect.PassiveEffectContainer> GetPassiveEffects ()
	{
		return passiveEffects == null ? Enumerable.Empty<AEntityPassiveEffect.PassiveEffectContainer>()
			: passiveEffects.Where(effect => effect.enumID != EntityPassiveEffectEnumID.Unknown);
	}

	public IEnumerable<EntityActionData> GetKnownActions ()
	{
		return knownedActions == null ? Enumerable.Empty<EntityActionData>()
			: knownedActions.Select(id => GameAssets.current.game.entityActionsData.TryGetValue(id, out EntityActionData data) ? data : null).Where(data => data != null);
	}

	private string GetDamageText ()
	{
		List<EntityActionData> attacks = GetKnownActions().Where(data => data.baseDamage > 0).ToList();
		string DamageOf ( EntityActionData _data ) => _data.baseDamage + (_data.hitAmount > 1 ? " x" + _data.hitAmount : "");
		return attacks.Count == 1 ? DamageOf(attacks[0]) : string.Join(", ", attacks.Select(data => data.GetLocalizedName() + " " + DamageOf(data)));
	}

	public EquipmentType GetEquipmentType ()
	{
		if (this is FrameEquipmentData)
			return EquipmentType.Frame;
		else if (this is BrainEquipmentData)
			return EquipmentType.Brain;
		else if (this is ReactorEquipmentData)
			return EquipmentType.Reactor;
		else if (this is OccultorEquipmentData)
			return EquipmentType.Occultor;
		else if (this is NeuronalMembraneEquipmentData)
			return EquipmentType.NeuronalMembrane;
		else if (this is WeaponEquipmentData)
			return EquipmentType.Weapon;
		else if (this is ToolEquipmentData)
			return EquipmentType.Tool;
		else if (this is ArmorEquipmentData)
			return EquipmentType.Armor;
		else if (this is ChipsetEquipmentData)
			return EquipmentType.Chipset;

		return EquipmentType.Frame;
	}

	public bool IsMainComponent ()
	{
		switch (GetEquipmentType())
		{
			case EquipmentType.Frame:
			case EquipmentType.Brain:
			case EquipmentType.Reactor:
			case EquipmentType.NeuronalMembrane:
				return true;
			default:
				return false;
		}
	}

	public bool TryGetEquipmentType ( out EquipmentType _type )
	{
		_type = GetEquipmentType();
		return true;
	}

	public System.Tuple<CurrencyType, ulong> GetPrice ()
	{
		return new System.Tuple<CurrencyType, ulong>(CurrencyType.SoftCurrency, creditCost);
	}

	public System.Tuple<CurrencyType, ulong> GetSellingPrice ()
	{
		return new System.Tuple<CurrencyType, ulong>(CurrencyType.SoftCurrency, creditCost / 2ul);
	}

	public System.Tuple<CurrencyType, ulong> GetShopBuyingPrice ( bool _withDayEvent = true )
	{
		float factor = _withDayEvent ? GameDatas.current.currentPlayerSave.dayEvent.ShopPriceFactor(faction) : 1f;
		return new System.Tuple<CurrencyType, ulong>(GetFactionCurrency(faction), (ulong)Mathf.RoundToInt(creditCost * factor));
	}

	public System.Tuple<CurrencyType, ulong> GetShopSellingPrice ( EntityFaction _shopFaction )
	{
		ShopStructureUpgrade shop = GameAssets.current.game.GetShopStructureUpgrade(_shopFaction);
		return new System.Tuple<CurrencyType, ulong>(CurrencyType.SoftCurrency
			, ApplyTradeBonus(GetSellingPrice().Item2, shop == null ? 0f : shop.GetPriceFactor()));
	}

	public System.Tuple<CurrencyType, ulong> GetBlueprintProcessingPrice ()
	{
		return GetSellingPrice();
	}

	public System.Tuple<CurrencyType, ulong> GetRecyclingPrice ( int _yieldBonusPercent )
	{
		ulong price = ApplyTradeBonus(GetSellingPrice().Item2, GameAssets.current.game.RecyclerStructureUpgrade.GetCurrentTradeBonusAmount());
		return new System.Tuple<CurrencyType, ulong>(CurrencyType.SoftCurrency, price * (100ul + (ulong)Mathf.Max(0, _yieldBonusPercent)) / 100ul);
	}

	public System.Tuple<CurrencyType, ulong> GetRecyclingPriceToday ()
	{
		return GetRecyclingPrice(GameDatas.current.currentPlayerSave.dayEvent.RecyclingYieldBonusPercent);
	}

	public int GetRecyclingDuration ()
	{
		int duration = Mathf.Max(0, recyclingDurationAmount - GameAssets.current.game.RecyclerStructureUpgrade.GetCurrentRecyclingTimeReduction());
		return GameDatas.current.currentPlayerSave.dayEvent.ApplyRecyclingRule(duration);
	}

	private static ulong ApplyTradeBonus ( ulong _basePrice, float _bonus )
	{
		return (ulong)Mathf.Max(0f, _basePrice * (1f + _bonus));
	}

	[System.Serializable, ShowOdinSerializedPropertiesInInspector]
	public class SecondaryStat
	{
		public enum StatType
		{
			VisualCamo = 0,
			RadarCamo = 1,
			ThermicCamo = 2,
			BaseHp = 3,
			VisualPerception = 4,
			RadarPerception = 5,
			ThermicPerception = 6,

			FlankResistance = 13,
			StatusResistance = 14,

			StatusDurationReduction = 18,
			StatusChance = 19,
			StatusAppliedDurationRaise = 20,
			FlankBonus = 21,
			GeneralDamageBonus = 22,
			GeneralDamageResistance = 23,

			FlankDamageBonus = 30,
			StatusDamageBonus = 31,

			FinalDamageBonus = 39,

			DistanceEvasion,
			MeleeEvasion,
			DistanceAccuracy,
			MeleeAccuracy,

			EnergyCost,
			EnergyProduced,
			BaseDamage,
			VisionRange,
			VisionType,
			Action,
			PassiveEffect,
			States,
			ChipsetSlot,
			EquipmentSlot,
			ArmourySlot,
			OccultorSlot,

			FrontResistance = 56,
			DamageReflection = 57,
			AblativeArmor = 58,
			BonusHp = 59
		}

		public StatType type;
		public float value;

		public enum StatTypeFormat { Int, Percentage, Cell, String }

		public StatDescription GetDescription ()
		{
			string stringFormatedValue = null;
			switch (GameConfig.current.meta.formatPerStartTypeDictionary[type])
			{
				case StatTypeFormat.Int:
					stringFormatedValue = value.ToString();
					break;
				case StatTypeFormat.Percentage:
					stringFormatedValue = value * 100f + " %";
					break;
				case StatTypeFormat.Cell:
					stringFormatedValue = value + " C";
					break;
			}

			return new() {ID = type, floatValue = value, stringValue = stringFormatedValue };
		}

	}

	[System.Serializable, ShowOdinSerializedPropertiesInInspector]
	public class StatBonusBuff
	{
		public SecondaryStat statBonus;
		public int duration;
	}

#if UNITY_EDITOR
	[Button]
	private void AddToInventory ()
	{
		if (GameDatas.current.currentPlayerSave != null)
			GameDatas.current.currentPlayerSave.AddComponentToInventory(this);

		EditorUtility.SetDirty(GameDatas.current);
	}

	[Button]
	private void RefreshIcons ()
	{
		icon = GameAssets.current.ui.baseEquipmentSprite;
		EditorUtility.SetDirty(this);

		AssetDatabase.SaveAssets();
		AssetDatabase.Refresh();
	}

#endif

	public override void OnParse ( ImportedData _data )
	{
		/*List<EntityActionEnumID> actions = new();
		if(_data.TryGetValue("Actions", out EntityActionEnumID[] values))
			actions.AddRange(values);*/
	}
}
