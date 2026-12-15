using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using StatType = EntityEquipmentData.SecondaryStat.StatType;

/// <summary>
/// Traduit les enums affiches en UI via la LocalizationDatabase.
/// La cle est deduite du nom de la valeur : StatType.VisualCamo -> "stat/visual_camo".
/// </summary>
public static class LocalizedEnumExtensions
{
	private static readonly Dictionary<EntityEquipmentData.SecondaryStat.StatType, string> m_statKeys = new();
	private static readonly Dictionary<EntityEquipmentData.SecondaryStat.StatType, string> m_statShortKeys = new();
	private static readonly Dictionary<NeuronalMembraneEquipmentData.VisionTypes, string> m_visionKeys = new();

	public static string GetLocalizedTitle ( this EntityEquipmentData.SecondaryStat.StatType _type )
	{
		if (!m_statKeys.TryGetValue(_type, out string key))
		{
			key = "stat/" + ToSnakeCase(_type.ToString());
			m_statKeys[_type] = key;
		}

		return LocalizationManager.Instance.Get(key);
	}

	public static string GetLocalizedShortTitle ( this EntityEquipmentData.SecondaryStat.StatType _type )
	{
		if (!m_statShortKeys.TryGetValue(_type, out string key))
		{
			key = "stat_short/" + ToSnakeCase(_type.ToString());
			m_statShortKeys[_type] = key;
		}

		return LocalizationManager.Instance.Get(key, _type.GetLocalizedTitle());
	}

	public static string GetLocalizedTitle ( this NeuronalMembraneEquipmentData.VisionTypes _type )
	{
		if (!m_visionKeys.TryGetValue(_type, out string key))
		{
			key = "vision/" + ToSnakeCase(_type.ToString());
			m_visionKeys[_type] = key;
		}

		return LocalizationManager.Instance.Get(key);
	}

	public static string GetLocalizedTitle ( this EntityActionData.ActionType _type )
	{
		return LocalizationManager.Instance.Get("action_type/" + ToSnakeCase(_type.ToString()));
	}

	public static string GetExchangeClassName ( this EntityActionData.ActionType _type )
	{
		return LocalizationManager.Instance.Get("exchange/class_" + ToSnakeCase(_type.ToString()), _type.ToString());
	}

	public static string GetMoversLabel ( this EntityActionData.ActionType _type )
	{
		return LocalizationManager.Instance.Get("exchange/movers_" + ToSnakeCase(_type.ToString()));
	}

	public static string GetMoverVerb ( this EntityActionData.ActionType _type )
	{
		return LocalizationManager.Instance.Get("exchange/verb_" + ToSnakeCase(_type.ToString()));
	}

	public static string GetLocalizedTitle ( this Tile.TileDirectionType _side )
	{
		return LocalizationManager.Instance.Get("side/" + ToSnakeCase(_side.ToString()));
	}

	public static string GetLocalizedCoverName ( this TileGroundType _type )
	{
		return LocalizationManager.Instance.Get("cover/" + ToSnakeCase(_type.ToString()), string.Empty);
	}

	public static string GetLocalizedTitle ( this EntityActionData.AOEType _type )
	{
		return LocalizationManager.Instance.Get("aoe_type/" + ToSnakeCase(_type.ToString()));
	}

	public static string GetLocalizedTitle ( this MissionData.MissionType _type )
	{
		return LocalizationManager.Instance.Get("match_type/" + ToSnakeCase(_type.ToString()));
	}

	public static string GetLocalizedGoal ( this MissionData.MissionType _type )
	{
		return string.Format(LocalizationManager.Instance.Get("match_goal/" + ToSnakeCase(_type.ToString())), GameConfig.current.game.zonePointsToWin);
	}

	public static string GetLocalizedTitle ( this Condition.ConditionType _type )
	{
		return LocalizationManager.Instance.Get("condition/" + ToSnakeCase(_type.ToString()));
	}

	public static string GetLocalizedActivation ( this Condition.ConditionType _type )
	{
		return _type == Condition.ConditionType.Noone ? "" : string.Format(LocalizationManager.Instance.Get(LocalizationKey.stat_tip_conditional), _type.GetLocalizedTitle());
	}

	public static string GetLocalizedTip ( this StatType _type )
	{
		GameConfig.GameSettings rules = GameConfig.current.game;
		GameConfig.UI ui = GameConfig.current.ui;
		LocalizationManager localization = LocalizationManager.Instance;
		return _type switch
		{
			StatType.BaseHp => localization.Get(LocalizationKey.stat_tip_hp),
			StatType.BonusHp => localization.Get(LocalizationKey.stat_tip_bonus_hp),
			StatType.EnergyCost => localization.Get(LocalizationKey.stat_tip_energy),
			StatType.DistanceAccuracy => string.Format(localization.Get(LocalizationKey.stat_tip_ranged_accuracy), rules.entityFlankRatio.Values.Max().ToPercentText(), rules.baseHitChance.ToPercentText()),
			StatType.MeleeAccuracy => string.Format(localization.Get(LocalizationKey.stat_tip_melee_accuracy), rules.entityFlankRatio.Values.Max().ToPercentText(), rules.baseHitChance.ToPercentText()),
			StatType.DistanceEvasion => string.Format(localization.Get(LocalizationKey.stat_tip_ranged_evasion), rules.coverBonusPerGroundType.Values.Max().ToPercentText()),
			StatType.MeleeEvasion => localization.Get(LocalizationKey.stat_tip_melee_evasion),
			StatType.GeneralDamageResistance => localization.Get(LocalizationKey.stat_tip_resistances) + " " + string.Format(localization.Get(LocalizationKey.stat_tip_resistance_cap), rules.maxDamageResistance.ToPercentText()),
			StatType.FrontResistance => string.Format(localization.Get(LocalizationKey.stat_tip_front_resistance), rules.maxDamageResistance.ToPercentText()),
			StatType.DamageReflection => string.Format(localization.Get(LocalizationKey.stat_tip_damage_reflection), rules.maxDamageReflection.ToPercentText()),
			StatType.AblativeArmor => localization.Get(LocalizationKey.stat_tip_ablative_armor),
			_ when Array.IndexOf(ui.damageStats, _type) >= 0 => localization.Get(LocalizationKey.stat_tip_bonus_damage),
			_ when Array.IndexOf(ui.resistanceStats, _type) >= 0 => localization.Get(LocalizationKey.stat_tip_bonus_resistance),
			_ when Array.IndexOf(ui.statusStats, _type) >= 0 => localization.Get(LocalizationKey.stat_tip_bonus_status),
			_ => ""
		};
	}

	private static string ToSnakeCase ( string _name )

	{
		StringBuilder sb = new StringBuilder(_name.Length + 8);

		for (int i = 0; i < _name.Length; i++)
		{
			if (i > 0 && char.IsUpper(_name[i]) && !char.IsUpper(_name[i - 1]))
				sb.Append('_');

			sb.Append(char.ToLowerInvariant(_name[i]));
		}

		return sb.ToString();
	}
}
