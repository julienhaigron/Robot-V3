using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[Serializable]
public class GeneratedUnitData
{
	public string displayName;
	public bool isExpensive;
	public int maxEnergy;
	public string frame;
	public string reactor;
	public string brain;
	public string neuronalMembrane;
	public List<string> arms = new();
	public List<string> auxiliary = new();
	public List<string> chipsets = new();
}

public static class EnemyUnitGenerator
{
	private const int c_armsSlot = 0;
	private const int c_armorSlot = 1;
	private const int c_occultorSlot = 2;
	private const int c_chipsetSlot = 3;

	private class FactionPool
	{
		public EntityEquipmentData.EntityFaction faction;
		public readonly List<FrameEquipmentData> frames = new();
		public readonly List<ReactorEquipmentData> reactors = new();
		public readonly List<BrainEquipmentData> brains = new();
		public readonly List<NeuronalMembraneEquipmentData> membranes = new();
		public readonly List<EntityEquipmentData>[] slotComponents = { new(), new(), new(), new() };

		public List<EntityEquipmentData> Weapons => slotComponents[c_armsSlot].Where(data => data is WeaponEquipmentData).ToList();
		public bool IsComplete => frames.Count > 0 && reactors.Count > 0 && brains.Count > 0 && membranes.Count > 0 && Weapons.Count > 0;
		public int MinimumUnitCost => frames.Min(data => data.energyCost) + reactors.Min(data => data.energyCost) + brains.Min(data => data.energyCost)
			+ membranes.Min(data => data.energyCost) + Weapons.Min(data => data.energyCost);
	}

	private class MainComponents
	{
		public readonly FrameEquipmentData frame;
		public readonly ReactorEquipmentData reactor;
		public readonly BrainEquipmentData brain;
		public readonly NeuronalMembraneEquipmentData membrane;
		public readonly int[] slotCounts;
		public readonly int fixedCost;

		public MainComponents ( FrameEquipmentData _frame, ReactorEquipmentData _reactor, BrainEquipmentData _brain, NeuronalMembraneEquipmentData _membrane )
		{
			frame = _frame;
			reactor = _reactor;
			brain = _brain;
			membrane = _membrane;
			slotCounts = new[] { _membrane.equipmentSlotAvailable, _frame.armouringSlotAvailable, _frame.occultorSlotAvailable, _brain.chipsetSlotAvailable };
			fixedCost = _frame.energyCost + _reactor.energyCost + _brain.energyCost + _membrane.energyCost;
		}

		public int GetEnergyCap ( int _maxEnergy )
		{
			return Mathf.Min(_maxEnergy, frame.energyCapacity);
		}

		public int GetUsableEnergy ( int _maxEnergy, int[] _maxSlotCosts )
		{
			return Mathf.Min(GetEnergyCap(_maxEnergy), GetCapacity(_maxSlotCosts));
		}

		public int GetCapacity ( int[] _maxSlotCosts )
		{
			return fixedCost + slotCounts.Select(( count, slotType ) => count * _maxSlotCosts[slotType]).Sum();
		}
	}

	public static List<GeneratedUnitData> GenerateSquad ( int _unitCount, int _maxEnergy, EntityEquipmentData.EntityFaction _favouredFaction = EntityEquipmentData.EntityFaction.Noone, float _favouredShare = 0f )
	{
		List<GeneratedUnitData> squad = new();
		List<FactionPool> pools = BuildPools();
		if (_unitCount <= 0 || pools.Count == 0)
			return squad;

		int unitCount = _unitCount;
		int cheapestUnit = pools.Min(pool => pool.MinimumUnitCost);
		while (unitCount > 1 && unitCount * cheapestUnit > _maxEnergy)
			unitCount--;

		bool[] isExpensive = RollExpensiveUnits(unitCount);
		float expensiveRatio = Mathf.Max(1f, GameConfig.current.game.expensiveEnemyEnergyRatio);
		float energyPerShare = _maxEnergy / isExpensive.Sum(expensive => expensive ? expensiveRatio : 1f);
		int cheapUnitMaxEnergy = Mathf.FloorToInt(energyPerShare);

		for (int i = 0; i < unitCount; i++)
		{
			int maxEnergy = isExpensive[i] ? Mathf.FloorToInt(energyPerShare * expensiveRatio) : cheapUnitMaxEnergy;
			int energyToExceed = isExpensive[i] ? cheapUnitMaxEnergy : 0;
			GeneratedUnitData unit = OrderPools(pools, _favouredFaction, _favouredShare).Select(pool => GenerateUnit(pool, maxEnergy, energyToExceed)).FirstOrDefault(generated => generated != null);
			if (unit == null)
				continue;

			unit.isExpensive = isExpensive[i];
			unit.maxEnergy = maxEnergy;
			squad.Add(unit);
		}

		return squad;
	}

	private static IEnumerable<FactionPool> OrderPools ( List<FactionPool> _pools, EntityEquipmentData.EntityFaction _favouredFaction, float _favouredShare )
	{
		if (_favouredShare <= 0f || !_pools.Any(pool => pool.faction == _favouredFaction))
			return Shuffle(_pools);

		bool isFavoured = UnityEngine.Random.value < _favouredShare;
		return Shuffle(_pools).OrderBy(pool => (pool.faction == _favouredFaction) == isFavoured ? 0 : 1);
	}

	public static GeneratedUnitData FromSavedUnit ( EntitySavedData _unit )
	{
		return new GeneratedUnitData
		{
			displayName = _unit.name,
			frame = _unit.frame?.dataID,
			reactor = _unit.reactor?.dataID,
			brain = _unit.brain?.dataID,
			neuronalMembrane = _unit.neuronalMembrane?.dataID,
			arms = ComponentNames(_unit.arms),
			auxiliary = ComponentNames(_unit.auxiliar),
			chipsets = ComponentNames(_unit.chipsets)
		};
	}

	private static List<string> ComponentNames ( GameDatas.PlayerSave.Component[] _components )
	{
		return _components == null ? new List<string>() : _components.Where(component => component != null && !string.IsNullOrEmpty(component.dataID)).Select(component => component.dataID).ToList();
	}

	public static UnitPreset BuildPreset ( GeneratedUnitData _unit )
	{
		FrameEquipmentData frame = Find<FrameEquipmentData>(_unit?.frame);
		ReactorEquipmentData reactor = Find<ReactorEquipmentData>(_unit?.reactor);
		BrainEquipmentData brain = Find<BrainEquipmentData>(_unit?.brain);
		NeuronalMembraneEquipmentData membrane = Find<NeuronalMembraneEquipmentData>(_unit?.neuronalMembrane);
		if (frame == null || reactor == null || brain == null || membrane == null)
			return null;

		UnitPreset preset = ScriptableObject.CreateInstance<UnitPreset>();
		preset.name = "Generated_" + _unit.displayName;
		preset.displayName = _unit.displayName;
		preset.frame = frame;
		preset.reactor = reactor;
		preset.brain = brain;
		preset.neuronalMembrane = membrane;
		preset.arms = FindAll<EntityEquipmentData>(_unit.arms);
		preset.auxiliary = FindAll<EntityEquipmentData>(_unit.auxiliary);
		preset.chipsets = FindAll<ChipsetEquipmentData>(_unit.chipsets);
		preset.icon = frame.icon;
		preset.aiRole = EnnemiAIRole.Aggressive;
		return preset;
	}

	private static bool[] RollExpensiveUnits ( int _unitCount )
	{
		float chance = GameConfig.current.game.expensiveEnemyChance;
		bool[] isExpensive = new bool[_unitCount];
		for (int i = 0; i < _unitCount; i++)
			isExpensive[i] = UnityEngine.Random.value < chance;

		if (_unitCount > 1 && isExpensive.All(expensive => expensive == isExpensive[0]))
			isExpensive[UnityEngine.Random.Range(0, _unitCount)] ^= true;

		return isExpensive;
	}

	private static GeneratedUnitData GenerateUnit ( FactionPool _pool, int _maxEnergy, int _energyToExceed )
	{
		MainComponents main = PickMainComponents(_pool, _maxEnergy, _energyToExceed);
		if (main == null)
			return null;

		int energyCap = main.GetEnergyCap(_maxEnergy);
		GeneratedUnitData unit = new()
		{
			displayName = GetDisplayName(_pool.faction, main.frame),
			frame = main.frame.name,
			reactor = main.reactor.name,
			brain = main.brain.name,
			neuronalMembrane = main.membrane.name
		};

		List<string>[] containers = { unit.arms, unit.auxiliary, unit.auxiliary, unit.chipsets };
		int[] freeSlots = (int[])main.slotCounts.Clone();
		int usedEnergy = main.fixedCost;

		void Equip ( int _slotType, EntityEquipmentData _data )
		{
			containers[_slotType].Add(_data.name);
			freeSlots[_slotType]--;
			usedEnergy += _data.energyCost;
		}

		EntityEquipmentData weapon = PickRandom(_pool.Weapons.Where(data => usedEnergy + data.energyCost <= energyCap).ToList());
		Equip(c_armsSlot, weapon);
		unit.reactor = PickFedReactor(_pool, main, weapon).name;

		while (true)
		{
			List<(int slotType, EntityEquipmentData data)> options = new();
			for (int slotType = 0; slotType < freeSlots.Length; slotType++)
			{
				if (freeSlots[slotType] > 0)
					options.AddRange(_pool.slotComponents[slotType].Where(data => usedEnergy + data.energyCost <= energyCap).Select(data => (slotType, data)));
			}

			if (options.Count == 0)
				return unit;

			(int slotType, EntityEquipmentData data) option = PickRandom(options);
			Equip(option.slotType, option.data);
		}
	}

	private static ReactorEquipmentData PickFedReactor ( FactionPool _pool, MainComponents _main, EntityEquipmentData _weapon )
	{
		EntityEquipmentData[] components = { _main.frame, _main.brain, _main.membrane, _weapon };
		if (CanFeed(_main.reactor, components))
			return _main.reactor;

		List<ReactorEquipmentData> fedReactors = _pool.reactors.Where(reactor => reactor.energyCost <= _main.reactor.energyCost && CanFeed(reactor, components)).ToList();
		return fedReactors.Count > 0 ? PickRandom(fedReactors) : _main.reactor;
	}

	private static bool CanFeed ( ReactorEquipmentData _reactor, EntityEquipmentData[] _components )
	{
		var actions = GameAssets.current.game.entityActionsData;
		EntityActionData ability = _reactor.knownedActions?.Select(id => actions.TryGetValue(id, out EntityActionData data) ? data : null).FirstOrDefault(data => data != null && data.IsSpecialAbility);
		return ability == null || _components.Any(component => component != null && component.knownedActions != null
			&& component.knownedActions.Any(id => actions.TryGetValue(id, out EntityActionData data) && data != null && data.CanCarrySpecialAbility(ability)));
	}

	private static MainComponents PickMainComponents ( FactionPool _pool, int _maxEnergy, int _energyToExceed )
	{
		int cheapestWeapon = _pool.Weapons.Min(data => data.energyCost);
		int[] maxSlotCosts = _pool.slotComponents.Select(components => components.Count == 0 ? 0 : components.Max(data => data.energyCost)).ToArray();
		List<MainComponents> candidates = _pool.frames
			.SelectMany(frame => _pool.reactors.SelectMany(reactor => _pool.brains.SelectMany(brain => _pool.membranes.Select(membrane => new MainComponents(frame, reactor, brain, membrane)))))
			.Where(main => main.slotCounts[c_armsSlot] > 0 && main.fixedCost + cheapestWeapon <= main.GetEnergyCap(_maxEnergy))
			.ToList();
		if (candidates.Count == 0)
			return null;

		List<MainComponents> bigEnough = candidates.Where(main => main.GetUsableEnergy(_maxEnergy, maxSlotCosts) > _energyToExceed).ToList();
		if (bigEnough.Count > 0)
			return PickRandom(bigEnough);

		int bestUsableEnergy = candidates.Max(main => main.GetUsableEnergy(_maxEnergy, maxSlotCosts));
		return PickRandom(candidates.Where(main => main.GetUsableEnergy(_maxEnergy, maxSlotCosts) == bestUsableEnergy).ToList());
	}

	private static List<FactionPool> BuildPools ()
	{
		Dictionary<EntityEquipmentData.EntityFaction, FactionPool> pools = new();
		foreach (EntityEquipmentData data in GameAssets.current.equipments.Values)
		{
			if (data == null || !data.canDropRandomly || data.faction == EntityEquipmentData.EntityFaction.Noone
				|| ProceduralMatchGenerator.IsChallengerSignature(data))
				continue;

			if (!pools.TryGetValue(data.faction, out FactionPool pool))
			{
				pool = new FactionPool { faction = data.faction };
				pools.Add(data.faction, pool);
			}

			switch (data)
			{
				case FrameEquipmentData frame:
					if (!frame.isImmortal && frame.prefab != null)
						pool.frames.Add(frame);
					break;
				case ReactorEquipmentData reactor:
					pool.reactors.Add(reactor);
					break;
				case BrainEquipmentData brain:
					pool.brains.Add(brain);
					break;
				case NeuronalMembraneEquipmentData membrane:
					pool.membranes.Add(membrane);
					break;
				case WeaponEquipmentData _:
				case ToolEquipmentData _:
					pool.slotComponents[c_armsSlot].Add(data);
					break;
				case ArmorEquipmentData _:
					pool.slotComponents[c_armorSlot].Add(data);
					break;
				case OccultorEquipmentData _:
					pool.slotComponents[c_occultorSlot].Add(data);
					break;
				case ChipsetEquipmentData _:
					pool.slotComponents[c_chipsetSlot].Add(data);
					break;
			}
		}

		return pools.Values.Where(pool => pool.IsComplete).ToList();
	}

	private static string GetDisplayName ( EntityEquipmentData.EntityFaction _faction, FrameEquipmentData _frame )
	{
		string frameName = string.IsNullOrEmpty(_frame.displayName) || _frame.displayName == "default" ? _frame.name : _frame.displayName;
		return _faction + " " + frameName;
	}

	private static T Find<T> ( string _name ) where T : EntityEquipmentData
	{
		return !string.IsNullOrEmpty(_name) && GameAssets.current.equipments.TryGetValue(_name, out EntityEquipmentData data) ? data as T : null;
	}

	private static T[] FindAll<T> ( List<string> _names ) where T : EntityEquipmentData
	{
		return _names == null ? Array.Empty<T>() : _names.Select(Find<T>).Where(data => data != null).ToArray();
	}

	private static List<T> Shuffle<T> ( List<T> _items )
	{
		return _items.OrderBy(_ => UnityEngine.Random.value).ToList();
	}

	private static T PickRandom<T> ( List<T> _items )
	{
		return _items.Count == 0 ? default : _items[UnityEngine.Random.Range(0, _items.Count)];
	}
}
