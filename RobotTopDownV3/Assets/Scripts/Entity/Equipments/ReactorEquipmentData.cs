using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Sirenix.OdinInspector;

[CreateAssetMenu(fileName = "ReactorData", menuName = "ScriptableObject/Equipment/ReactorData", order = 1)]
public class ReactorEquipmentData : EntityEquipmentData
{
	[BoxGroup(GroupID = "Stat"), Parsing("Charges"), Min(0)]
	public int abilityCharges;
	[BoxGroup(GroupID = "Stat"), Parsing("Ratio (pts/charge)"), Min(0)]
	public int abilityRatio;
	[BoxGroup(GroupID = "Stat"), Parsing("Energy Capacity"), Min(0)]
	public int energyCapacityBonus;

	public bool HasAbilityCharges => abilityCharges > 0 && abilityRatio > 0;

	public EntityActionData SpecialAbility => knownedActions?.Select(id => GameAssets.current.game.entityActionsData.TryGetValue(id, out EntityActionData data) ? data : null)
		.FirstOrDefault(data => data != null && data.IsSpecialAbility);

	public bool IsFedBy ( IEnumerable<EntityEquipmentData> _components )
	{
		EntityActionData ability = SpecialAbility;
		var actions = GameAssets.current.game.entityActionsData;
		return ability == null || _components.Any(component => component != null && component.knownedActions != null
			&& component.knownedActions.Any(id => actions.TryGetValue(id, out EntityActionData data) && data != null && data.CanCarrySpecialAbility(ability)));
	}

	public string GetChargesText ()
	{
		EntityActionData ability = SpecialAbility;
		return ability == null ? "" : string.Format(LocalizationManager.Instance.Get(LocalizationKey.tooltip_ability_charges_max), SpecialAbilityState.GetChargeMax(ability, this));
	}

	public string GetRatioText ()
	{
		EntityActionData ability = SpecialAbility;
		return ability == null ? "" : string.Format(LocalizationManager.Instance.Get(LocalizationKey.stat_value_ability_ratio_typed), SpecialAbilityState.GetRatio(ability, this), ability.GetCarrierTypeLabel());
	}

	public override StatDescription[] GetDesciption ()
	{
		List<StatDescription> description = base.GetDesciption().ToList();
		if (energyCapacityBonus > 0)
			description.Add(new() { ID = SecondaryStat.StatType.EnergyProduced, floatValue = energyCapacityBonus, stringValue = "+" + energyCapacityBonus });
		if (SpecialAbility != null)
		{
			LocalizationManager localization = LocalizationManager.Instance;
			EntityActionData ability = SpecialAbility;
			description.Add(Info(localization.Get(LocalizationKey.tooltip_ability_charges), GetChargesText()));
			description.Add(Info(string.Format(localization.Get(LocalizationKey.stat_ability_recharge_typed), ability.GetCarrierTypeLabel())
				, string.Format(localization.Get(LocalizationKey.stat_value_ticks_per_charge), SpecialAbilityState.GetRatio(ability, this))));
		}

		return description.ToArray();
	}
}
