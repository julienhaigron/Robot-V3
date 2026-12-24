using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Sirenix.OdinInspector;
using Unity.Netcode;
using System.Linq;


[CreateAssetMenu(fileName = "FrameData", menuName = "ScriptableObject/Equipment/FrameData", order = 1)]
public class FrameEquipmentData : EntityEquipmentData
{
	public Entity prefab;

	[BoxGroup(GroupID = "Stat"), Parsing("HP")]
	public int maxHealth;
	[BoxGroup(GroupID = "Stat"), Parsing("Energy Capacity")]
	public int energyCapacity;
	[BoxGroup(GroupID = "Stat"), Parsing("Armouring Slot")]
	public int armouringSlotAvailable = 2;
	[BoxGroup(GroupID = "Stat"), Parsing("Occultor Slot")]
	public int occultorSlotAvailable = 2;
	[BoxGroup(GroupID = "Stat"), Parsing("SecondaryStat")]
	public SecondaryStat[] statBonuses;
	[Parsing("Is immortal")]
	public bool isImmortal;

	public static int GetEnergyCapacity ( FrameEquipmentData _frame, ReactorEquipmentData _reactor )
	{
		return _frame == null ? 0 : _frame.energyCapacity + (_reactor != null ? _reactor.energyCapacityBonus : 0);
	}

	public override StatDescription[] GetDesciption ()
	{
		List<StatDescription> description = base.GetDesciption().ToList();
		description.Add(new() { ID = SecondaryStat.StatType.BaseHp, floatValue = maxHealth, stringValue = maxHealth.ToString() });
		description.Add(new() { ID = SecondaryStat.StatType.EnergyProduced, floatValue = energyCapacity, stringValue = energyCapacity.ToString() });
		description.Add(new() { ID = SecondaryStat.StatType.ArmourySlot, floatValue = armouringSlotAvailable, stringValue = null });
		description.Add(new() { ID = SecondaryStat.StatType.OccultorSlot, floatValue = occultorSlotAvailable, stringValue = null });
		foreach (SecondaryStat bonus in statBonuses)
		{
			description.Add(bonus.GetDescription());
		}

		return description.ToArray();
	}
}

[System.Serializable]
public class EntitySavedData : INetworkSerializable
{
	public string name;
	public int index;
	public bool isRepairing = false;
	public EnnemiAIRole aiRole = EnnemiAIRole.PatrolPath;
	public GameDatas.PlayerSave.Component frame;
	public GameDatas.PlayerSave.Component reactor;
	public GameDatas.PlayerSave.Component neuronalMembrane;
	public GameDatas.PlayerSave.Component brain;
	public GameDatas.PlayerSave.Component[] arms;
	public GameDatas.PlayerSave.Component[] auxiliar;
	public GameDatas.PlayerSave.Component[] chipsets;

	public int currentHp;

	public List<ActionPriorityOrder> actionPriorityOrders = new();

	[System.Serializable]
	public class ActionPriorityOrder
	{
		public EntityActionData.MainActionType mainType;
		public List<EntityActionEnumID> actions = new();
	}

	public FrameEquipmentData FrameData => frame == null ? null : frame.GetData<FrameEquipmentData>();
	public ReactorEquipmentData ReactorData => reactor == null ? null : reactor.GetData<ReactorEquipmentData>();
	public NeuronalMembraneEquipmentData NeuronalMembraneData => neuronalMembrane == null ? null : neuronalMembrane.GetData<NeuronalMembraneEquipmentData>();
	public BrainEquipmentData BrainData => brain == null ? null : brain.GetData<BrainEquipmentData>();
	public int EnergyCapacity => FrameEquipmentData.GetEnergyCapacity(FrameData, ReactorData);

	public EntitySavedData ShallowCopy () => (EntitySavedData)MemberwiseClone();

	public void NetworkSerialize<T> ( BufferSerializer<T> serializer ) where T : IReaderWriter
	{
		serializer.SerializeNullable(ref name);
		serializer.SerializeValue(ref index);
		serializer.SerializeValue(ref isRepairing);
		serializer.SerializeValue(ref aiRole);
		serializer.SerializeNullableObject(ref frame);
		serializer.SerializeNullableObject(ref reactor);
		serializer.SerializeNullableObject(ref neuronalMembrane);
		serializer.SerializeNullableObject(ref brain);
		serializer.SerializeNullableObjects(ref arms);
		serializer.SerializeNullableObjects(ref auxiliar);
		serializer.SerializeNullableObjects(ref chipsets);
		serializer.SerializeValue(ref currentHp);
	}

	public List<EntityActionEnumID> GetActionPriorityOrder ( EntityActionData.MainActionType _mainType )
	{
		ActionPriorityOrder order = actionPriorityOrders?.Find(savedOrder => savedOrder != null && savedOrder.mainType == _mainType);
		return order?.actions;
	}

	public void SetActionPriorityOrder ( EntityActionData.MainActionType _mainType, List<EntityActionEnumID> _actionsInOrder )
	{
		actionPriorityOrders ??= new();
		ActionPriorityOrder order = actionPriorityOrders.Find(savedOrder => savedOrder != null && savedOrder.mainType == _mainType);
		if (order == null)
		{
			order = new() { mainType = _mainType };
			actionPriorityOrders.Add(order);
		}

		order.actions = new(_actionsInOrder);
	}

	public bool CanAddToSquad ()
	{
		GameDatas.PlayerSave save = GameDatas.current.currentPlayerSave;
		HangarStructureUpgrade hangar = GameAssets.current.game.HangarStructureUpgrade;
		return save.squadUnitsIndex.Count < hangar.GetCurrentMaxUnitAmount()
			&& save.GetSquadEnergyUsed() + GetTotalEnergyUsed() <= hangar.GetCurrentMaxSquadEnergyAmount()
			&& IsUnitValid();
	}

	public List<GameDatas.PlayerSave.Component> GetAllComponents ()
	{
		List<GameDatas.PlayerSave.Component> components = new();

		AddComponentTo(components, frame);
		AddComponentTo(components, reactor);
		AddComponentTo(components, neuronalMembrane);
		AddComponentTo(components, brain);

		if (arms != null)
			foreach (GameDatas.PlayerSave.Component component in arms)
				AddComponentTo(components, component);

		if (auxiliar != null)
			foreach (GameDatas.PlayerSave.Component component in auxiliar)
				AddComponentTo(components, component);

		if (chipsets != null)
			foreach (GameDatas.PlayerSave.Component component in chipsets)
				AddComponentTo(components, component);

		return components;
	}

	private static void AddComponentTo ( List<GameDatas.PlayerSave.Component> _components, GameDatas.PlayerSave.Component _component )
	{
		if (_component != null && !string.IsNullOrEmpty(_component.dataID))
			_components.Add(_component);
	}

	public void ClearAllComponents ()
	{
		frame = null;
		reactor = null;
		neuronalMembrane = null;
		brain = null;
		arms = null;
		auxiliar = null;
		chipsets = null;
	}

	public bool IsUnitValid ()
	{
		if (FrameData == null || frame.isDamaged
			|| ReactorData == null || reactor.isDamaged
			|| NeuronalMembraneData == null || neuronalMembrane.isDamaged
			|| BrainData == null || brain.isDamaged
			|| isRepairing)
			return false;

		return GetTotalEnergyUsed() <= EnergyCapacity;
	}

	public bool TryGetUnfedAbility ( out EntityActionData _ability )
	{
		ReactorEquipmentData reactor = ReactorData;
		_ability = reactor != null ? reactor.SpecialAbility : null;
		return _ability != null && !reactor.IsFedBy(GetAllEquipments().Where(component => !component.isDamaged)
			.Select(component => component.TryGetData(out EntityEquipmentData data) ? data : null));
	}

	public bool IsDamaged ()
	{
		foreach (GameDatas.PlayerSave.Component ep in GetAllEquipments())
			if (ep.isDamaged)
				return true;

		return false;
	}

	public List<GameDatas.PlayerSave.Component> GetComponentsToRepair ( bool _isFullRepair )
	{
		return (_isFullRepair ? GetAllEquipments() : GetAllMainEquipments()).Where(ep => ep.isDamaged).ToList();
	}

	private static ulong GetBaseRepairPrice ( GameDatas.PlayerSave.Component _component )
	{
		return _component.TryGetData(out EntityEquipmentData data) ? (ulong)Mathf.RoundToInt(data.creditCost * GameConfig.current.game.repairPriceRatio) : 0ul;
	}

	public System.Tuple<CurrencyType, ulong> GetRepairPrice ( bool _isFullRepair, bool _withDayEvent = true )
	{
		return GetRepairPrice(GetComponentsToRepair(_isFullRepair), _withDayEvent);
	}

	public static System.Tuple<CurrencyType, ulong> GetRepairPrice ( List<GameDatas.PlayerSave.Component> _components, bool _withDayEvent )
	{
		ulong price = 0ul;
		foreach (GameDatas.PlayerSave.Component ep in _components)
			price += GetBaseRepairPrice(ep);

		float discount = GameAssets.current.game.RepairStationStructureUpgrade.GetCurrentRepairPriceBonusPerLevel();
		float eventFactor = _withDayEvent ? GameDatas.current.currentPlayerSave.dayEvent.RepairPriceFactor : 1f;

		return new System.Tuple<CurrencyType, ulong>(CurrencyType.SoftCurrency, (ulong)Mathf.Max(0f, price * (1f - discount) * eventFactor));
	}

	public int GetTotalEnergyUsed ()
	{
		int totalEnergyUsed = 0;

		if (FrameData == null || ReactorData == null || BrainData == null || NeuronalMembraneData == null)
			return totalEnergyUsed;

		totalEnergyUsed += FrameData.energyCost;
		totalEnergyUsed += ReactorData.energyCost;
		totalEnergyUsed += BrainData.energyCost;
		totalEnergyUsed += NeuronalMembraneData.energyCost;

		foreach (GameDatas.PlayerSave.Component equipment in GetAllSubEquipments())
			if (equipment.TryGetData(out EntityEquipmentData data))
				totalEnergyUsed += data.energyCost;

		return totalEnergyUsed;
	}

	public float GetStatBonusFromAll ( EntityEquipmentData.SecondaryStat.StatType _stat )
	{
		return GetStatBonusFrom(_stat, true, true, true, true);
	}

	public float GetStatBonusFrom ( EntityEquipmentData.SecondaryStat.StatType _stat, bool _frame = false/*, bool _brain = false*/, bool _arms = false, bool _auxiliar = false, bool _chipsets = false )
	{
		float totalBonus = 0;
		if (_frame && FrameData != null)
		{
			foreach (EntityEquipmentData.SecondaryStat statBonus in FrameData.statBonuses)
			{
				if (statBonus.type == _stat)
					totalBonus += statBonus.value;
			}
		}
		/*if (_brain && BrainData != null)
		{
			foreach (EntityEquipmentData.StatBonus statBonus in BrainData.statBonuses)
			{
				if (statBonus.type == _stat)
					totalBonus += statBonus.value;
			}
		}*/
		if (_auxiliar && auxiliar != null)
		{
			foreach (GameDatas.PlayerSave.Component container in auxiliar)
			{
				if (container != null && !container.isDamaged && container.TryGetData(out OccultorEquipmentData occultor))
				{
					foreach (EntityEquipmentData.SecondaryStat statBonus in occultor.statBonuses)
					{
						if (statBonus.type == _stat)
							totalBonus += statBonus.value;
					}
				}
				else if (container != null && !container.isDamaged && container.TryGetData(out ArmorEquipmentData armor))
				{
					foreach (EntityEquipmentData.SecondaryStat statBonus in armor.statBonuses)
					{
						if (statBonus.type == _stat)
							totalBonus += statBonus.value;
					}
				}
			}
		}
		/*if (_chipsets && chipsets != null)
		{
			foreach (GameDatas.PlayerSave.Equipment container in chipsets)
			{
				if (GameAssets.current.equipments[container.dataID] is ChipsetEquipmentData chipset)
				{
					foreach (EntityEquipmentData.StatBonus statBonus in chipset.statBonuses)
					{
						if (statBonus.type == _stat)
							totalBonus += statBonus.value;
					}
				}
			}
		}*/

		return totalBonus;
	}

	public float GetPermanentStatBonus ( EntityEquipmentData.SecondaryStat.StatType _stat )
	{
		float bonus = GetStatBonusFromAll(_stat);
		foreach (ChipsetEquipmentData.ConditionalStatBonus chipsetBonus in GetChipsetBonuses())
			if (chipsetBonus.conditionType == Condition.ConditionType.Noone && chipsetBonus.bonus.type == _stat)
				bonus += chipsetBonus.bonus.value;

		return bonus;
	}

	public IEnumerable<ChipsetEquipmentData.ConditionalStatBonus> GetChipsetBonuses ()
	{
		if (chipsets == null)
			yield break;

		foreach (GameDatas.PlayerSave.Component container in chipsets)
			if (container != null && !container.isDamaged && container.TryGetData(out ChipsetEquipmentData chipset))
				foreach (ChipsetEquipmentData.ConditionalStatBonus bonus in chipset.statBonuses)
					yield return bonus;
	}

	public List<AEntityPassiveEffect.PassiveEffectContainer> GetPassiveEffects ( EntityActionEnumID _actionID )
	{
		List<AEntityPassiveEffect.PassiveEffectContainer> passiveEffects = new();
		if (FrameData != null)
			passiveEffects.AddRange(FrameData.passiveEffects);
		if (ReactorData != null)
			passiveEffects.AddRange(ReactorData.passiveEffects);
		if (NeuronalMembraneData != null)
			passiveEffects.AddRange(NeuronalMembraneData.passiveEffects);
		if (BrainData != null)
			passiveEffects.AddRange(BrainData.passiveEffects);
		if (_actionID != EntityActionEnumID.Unknowned && GameAssets.current.game.entityActionsData.ContainsKey(_actionID))
			passiveEffects.AddRange(GameAssets.current.game.entityActionsData[_actionID].passiveEffects);

		if (arms != null)
		{
			foreach (GameDatas.PlayerSave.Component container in arms)
			{
				if (container != null && !container.isDamaged && container.TryGetData(out EntityEquipmentData equipment) && equipment.knownedActions.Contains(_actionID))
				{
					passiveEffects.AddRange(equipment.passiveEffects);
				}
			}
		}
		if (auxiliar != null)
		{
			foreach (GameDatas.PlayerSave.Component container in auxiliar)
			{
				if (container != null && !container.isDamaged && container.TryGetData(out EntityEquipmentData equipment) && equipment.knownedActions.Contains(_actionID))
				{
					passiveEffects.AddRange(equipment.passiveEffects);
				}
			}
		}
		if (chipsets != null)
		{
			foreach (GameDatas.PlayerSave.Component container in chipsets)
			{
				if (container != null && !container.isDamaged && container.TryGetData(out EntityEquipmentData equipment))
				{
					passiveEffects.AddRange(equipment.passiveEffects);
				}
			}
		}


		return passiveEffects;
	}

	public List<GameDatas.PlayerSave.Component> GetAllEquipments ()
	{
		List<GameDatas.PlayerSave.Component> eqs = GetAllMainEquipments();
		eqs.AddRange(GetAllSubEquipments());
		return eqs;
	}

	public List<GameDatas.PlayerSave.Component> GetAllMainEquipments ()
	{
		List<GameDatas.PlayerSave.Component> equipments = new();

		if (frame != null && !string.IsNullOrEmpty(frame.ID))
			equipments.Add(frame);
		if (reactor != null && !string.IsNullOrEmpty(reactor.ID))
			equipments.Add(reactor);
		if (neuronalMembrane != null && !string.IsNullOrEmpty(neuronalMembrane.ID))
			equipments.Add(neuronalMembrane);
		if (brain != null && !string.IsNullOrEmpty(brain.ID))
			equipments.Add(brain);

		return equipments;
	}

	public List<GameDatas.PlayerSave.Component> GetAllSubEquipments ()
	{
		List<GameDatas.PlayerSave.Component> equipments = new();

		if (arms != null)
		{
			foreach (var arm in arms)
				if (arm != null && !string.IsNullOrEmpty(arm.ID))
					equipments.Add(arm);
		}

		if (auxiliar != null)
		{
			foreach (var aux in auxiliar)
				if (aux != null && !string.IsNullOrEmpty(aux.ID))
					equipments.Add(aux);
		}

		if (chipsets != null)
		{
			foreach (var chipset in chipsets)
				if (chipset != null && !string.IsNullOrEmpty(chipset.ID))
					equipments.Add(chipset);
		}

		return equipments;
	}

	public EntityEquipmentData.EntityFaction GetDominentFaction ( out float _percentage )
	{
		Dictionary<EntityEquipmentData.EntityFaction, int> count = new();
		foreach (GameDatas.PlayerSave.Component eq in GetAllEquipments())
		{
			if (!eq.TryGetData(out EntityEquipmentData data))
				continue;

			if (!count.ContainsKey(data.faction))
				count.Add(data.faction, 0);
			count[data.faction]++;
		}

		EntityEquipmentData.EntityFaction dominentFaction = EntityEquipmentData.EntityFaction.Noone;
		float biggestAmount = -1;
		float total = 0;
		foreach (EntityEquipmentData.EntityFaction faction in count.Keys)
		{
			if (count[faction] > biggestAmount)
			{
				dominentFaction = faction;
				biggestAmount = count[faction];
			}
			total += count[faction];
		}

		_percentage = biggestAmount / total;
		return dominentFaction;
	}

	public int GetMaxHealth ()
	{
		float bonus = 1 + GetPermanentStatBonus(EntityEquipmentData.SecondaryStat.StatType.BaseHp);
		float maxHealth = FrameData == null ? 0 : FrameData.maxHealth;

		return Mathf.RoundToInt(maxHealth * bonus + GetPermanentStatBonus(EntityEquipmentData.SecondaryStat.StatType.BonusHp));
	}

	public int GetVisionRange ()
	{
		return NeuronalMembraneData == null ? 0 : GetVisionRange(GameConfig.current.game.rangePerVisionType[NeuronalMembraneData.visionType]);
	}

	public int GetOpticRange ()
	{
		return NeuronalMembraneData == null ? 0 : GetVisionRange(GameConfig.current.game.rangePerVisionType[NeuronalMembraneEquipmentData.VisionTypes.Optic]);
	}

	public int GetVisionRange ( int _baseRange )
	{
		return Mathf.Max(0, _baseRange + Mathf.RoundToInt(GetPermanentStatBonus(EntityEquipmentData.SecondaryStat.StatType.VisionRange)));
	}

	public float GetOccultorCamo ( NeuronalMembraneEquipmentData.VisionTypes _vision )
	{
		float result = 0;
		foreach (OccultorEquipmentData occultor in GetWorkingOccultors())
			result += occultor.GetCamo(_vision);

		return result;
	}

	public bool HasOccultorAgainst ( NeuronalMembraneEquipmentData.VisionTypes _vision )
	{
		foreach (OccultorEquipmentData occultor in GetWorkingOccultors())
		{
			if (occultor.GetCamo(_vision) > 0f)
				return true;
		}

		return false;
	}

	private IEnumerable<OccultorEquipmentData> GetWorkingOccultors ()
	{
		if (auxiliar == null)
			yield break;

		foreach (GameDatas.PlayerSave.Component container in auxiliar)
		{
			if (container != null && !container.isDamaged && container.TryGetData(out OccultorEquipmentData occultor))
				yield return occultor;
		}
	}

	public SerializableDictionary<EntityEquipmentData.SecondaryStat.StatType, EntityEquipmentData.StatDescription> GetStatsDesciptions ()
	{
		SerializableDictionary<EntityEquipmentData.SecondaryStat.StatType, EntityEquipmentData.StatDescription> statsDictionary = new();
		foreach (GameDatas.PlayerSave.Component component in GetAllEquipments())
		{
			if (!component.TryGetData(out EntityEquipmentData data))
				continue;

			foreach (EntityEquipmentData.StatDescription stat in data.GetDesciption())
				if (!stat.IsConditional)
					MergeDescription(statsDictionary, stat);
		}

		return statsDictionary;
	}

	public static void MergeDescription ( SerializableDictionary<EntityEquipmentData.SecondaryStat.StatType, EntityEquipmentData.StatDescription> _stats, EntityEquipmentData.StatDescription _stat )
	{
		if (_stat.isInfo)
			return;

		if (_stats.TryGetValue(_stat.ID, out EntityEquipmentData.StatDescription merged))
			merged.Add(_stat);
		else
			_stats.Add(_stat.ID, _stat);
	}

}

/*[System.Serializable]
public class StringContainer : INetworkSerializable
{
	public string value;

	public void NetworkSerialize<T> ( BufferSerializer<T> serializer ) where T : IReaderWriter
	{
		serializer.SerializeValue(ref value);
	}
}*/
