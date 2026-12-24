using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

[Serializable]
public enum MatchStrategy
{
	Rush,
	Encerclement,
	Isolation,
	Groupement,
}

[Serializable]
public enum PlaythroughPhase
{
	Early,
	Mid,
	Late,
}

[Serializable]
public class MapList
{
	public List<GridData> maps = new();
}

[Serializable]
public class UnitPresetList
{
	public List<UnitPreset> presets = new();
}

[Serializable]
public class ChallengerData
{
	public string id;
	public MissionData.MissionType type;
	public MatchStrategy strategy;
	public List<UnitPreset> team = new();
	public List<EntityEquipmentData> signatureComponents = new();

	public string NameKey => "challenger/" + id;
}

public static class ProceduralMatchGenerator
{
	public static List<GameDatas.ProceduralMatchData> GenerateDay ( GameDatas.PlayerSave _save )
	{
		DivisionLadder ladder = _save.Ladder;
		GameConfig.DivisionRules rules = DivisionLadder.GetRulesOrFirst(ladder.division);
		float progress = ladder.IsStarted ? ladder.Progress : 0f;
		int unitCount = Mathf.RoundToInt(Mathf.Lerp(rules.classicUnits.x, rules.classicUnits.y, progress));
		int maxEnergy = Mathf.RoundToInt(Mathf.Lerp(rules.classicEnergy.x, rules.classicEnergy.y, progress));
		DayEventState dayEvent = _save.dayEvent;
		bool canPromiseEvent = !_save.IsTomorrowScripted;
		List<EntityEquipmentData.EntityFaction> sponsors = GameDatas.PlayerSave.DayData.ShopFactions.OrderBy(_ => UnityEngine.Random.value).ToList();
		List<GameDatas.ProceduralMatchData> matches = new();
		for (int i = 0; i < dayEvent.DailyMatchCount; i++)
		{
			GameDatas.ProceduralMatchData match = Generate(rules, unitCount, maxEnergy, dayEvent.faction, dayEvent.EnemyFactionShare, dayEvent);
			if (match == null)
				continue;

			if (canPromiseEvent && UnityEngine.Random.value < GameConfig.current.game.matchNextDayEventChance)
			{
				DayEventData nextDayEvent = DayEventState.PickRandom(dayEvent.eventName);
				match.nextDayEventName = nextDayEvent == null ? "" : nextDayEvent.name;
			}
			match.sponsor = sponsors[matches.Count % sponsors.Count];
			matches.Add(match);
		}

		if (ladder.exhibitionDue)
		{
			ladder.exhibitionDue = false;
			GameDatas.ProceduralMatchData exhibition = rules.HasExhibition ? GenerateZenithMatch(rules.exhibition, rules, _save) : null;
			if (exhibition != null)
			{
				exhibition.isExhibition = true;
				exhibition.briefingName = rules.exhibition.briefing != null ? rules.exhibition.briefing.name : "";
				matches.Insert(0, exhibition);
			}
		}

		return matches;
	}

	public static GameDatas.ProceduralMatchData GenerateZenithMatch ( GameConfig.ZenithMatchRules _zenith, GameConfig.DivisionRules _rules, GameDatas.PlayerSave _save )
	{
		List<GridData> maps = _zenith.map != null ? new List<GridData> { _zenith.map } : GetMaps(_zenith.type);
		if (maps.Count == 0)
			return null;

		GameDatas.ProceduralMatchData match = new();
		match.phase = _rules.phase;
		match.type = _zenith.type;
		Array strategies = Enum.GetValues(typeof(MatchStrategy));
		match.strategy = (MatchStrategy)strategies.GetValue(UnityEngine.Random.Range(0, strategies.Length));
		match.mapName = maps[UnityEngine.Random.Range(0, maps.Count)].name;
		match.titleKey = _zenith.nameKey;

		List<UnitPreset> stars = _zenith.challengerStarIds.Where(_save.beatenChallengers.Contains).Select(FindChallenger).Where(challenger => challenger != null)
			.Select(GetStar).Where(star => star != null).ToList();
		match.enemyPresetNames = stars.Select(star => star.name).ToList();
		match.generatedEnemies = _save.disassembledUnits.AsEnumerable().Reverse().Take(_zenith.recycledUnits).ToList();
		int usedEnergy = stars.Sum(star => star.GetEnergyCost())
			+ match.generatedEnemies.Select(EnemyUnitGenerator.BuildPreset).Where(preset => preset != null).Sum(preset => preset.GetEnergyCost());
		int freeUnits = _zenith.units - stars.Count - match.generatedEnemies.Count;
		if (freeUnits > 0 && _zenith.energy > usedEnergy)
			match.generatedEnemies.AddRange(EnemyUnitGenerator.GenerateSquad(freeUnits, _zenith.energy - usedEnergy));

		match.SetRewards(MissionData.GenerateRewardSet(MissionData.RollRewardTemplate(), _rules.creditPerPoint));
		return match;
	}

	private static UnitPreset GetStar ( ChallengerData _challenger )
	{
		List<UnitPreset> team = _challenger.team.Where(preset => preset != null).ToList();
		return team.FirstOrDefault(preset => preset.name.StartsWith("Star_")) ?? team.FirstOrDefault();
	}

	public static GameDatas.ProceduralMatchData GenerateRivalMatch ( GameConfig.DivisionRules _rules, int _unitCount, int _maxEnergy, EntityEquipmentData.EntityFaction _faction )
	{
		return Generate(_rules, _unitCount, _maxEnergy, _faction, GameConfig.current.game.rivalFactionShare);
	}

	private static GameDatas.ProceduralMatchData Generate ( GameConfig.DivisionRules _rules, int _unitCount, int _maxEnergy, EntityEquipmentData.EntityFaction _favouredFaction, float _favouredShare, DayEventState _dayEvent = null )
	{
		List<GridData.MapSize> sizes = _rules.mapSizes;
		List<MissionData.MissionType> types = GetTypesWithMaps(sizes, _rules.phase);
		if (types.Count == 0 && sizes != null && sizes.Count > 0)
		{
			Debug.LogWarning("No map fits the " + _rules.phase + " division sizes: any size is allowed for this match.");
			sizes = null;
			types = GetTypesWithMaps(sizes, _rules.phase);
		}
		if (_dayEvent != null && _dayEvent.TryGetForcedMatchType(out MissionData.MissionType forcedType) && types.Contains(forcedType))
			types = new() { forcedType };
		if (types.Count == 0)
		{
			Debug.LogError("No map in GameAssets.game.mapsPerMissionType: no procedural match can be generated.");
			return null;
		}

		GameDatas.ProceduralMatchData match = new();
		match.phase = _rules.phase;
		match.type = types[UnityEngine.Random.Range(0, types.Count)];

		List<GridData> maps = GetMaps(match.type, sizes, _rules.phase);
		match.mapName = maps[UnityEngine.Random.Range(0, maps.Count)].name;

		Array strategies = Enum.GetValues(typeof(MatchStrategy));
		match.strategy = (MatchStrategy)strategies.GetValue(UnityEngine.Random.Range(0, strategies.Length));
		match.enemyEnergyCap = _maxEnergy;
		match.generatedEnemies = EnemyUnitGenerator.GenerateSquad(_unitCount, _maxEnergy, _favouredFaction, _favouredShare);
		if (match.generatedEnemies.Count == 0)
		{
			Debug.LogWarning("No faction has a complete set of droppable components: the enemy squad falls back to the " + _rules.phase + " presets.");
			match.enemyPresetNames = GeneratePresetSquad(_rules.phase, match.strategy, _unitCount, _maxEnergy).Select(preset => preset.name).ToList();
		}

		MissionData.RewardSet rewardSet = MissionData.GenerateRewardSet(MissionData.RollRewardTemplate(), _rules.creditPerPoint);
		_dayEvent?.ApplyRewardModifiers(rewardSet);
		match.SetRewards(rewardSet);

		return match;
	}

	private static List<UnitPreset> GeneratePresetSquad ( PlaythroughPhase _phase, MatchStrategy _strategy, int _unitCount, int _maxEnergy )
	{
		List<UnitPreset> squad = new();
		if (!GameAssets.current.game.enemyPresetsPerPhase.TryGetValue(_phase, out UnitPresetList presetList))
		{
			Debug.LogError("Missing enemy presets for the " + _phase + " phase.");
			return squad;
		}

		List<UnitPreset> pool = presetList.presets.Where(preset => preset != null).ToList();
		Archetype[] preferredArchetypes = GetPreferredArchetypes(_strategy);
		int remainingEnergy = _maxEnergy;

		while (squad.Count < _unitCount)
		{
			List<UnitPreset> affordable = pool.Where(preset => preset.GetEnergyCost() <= remainingEnergy).ToList();
			if (affordable.Count == 0)
				break;

			List<UnitPreset> preferred = affordable.Where(preset => preferredArchetypes.Contains(preset.archetype)).ToList();
			List<UnitPreset> candidates = preferred.Count > 0 ? preferred : affordable;
			UnitPreset pick = candidates[UnityEngine.Random.Range(0, candidates.Count)];
			squad.Add(pick);
			remainingEnergy -= pick.GetEnergyCost();
		}

		if (squad.Count == 0 && pool.Count > 0)
			squad.Add(pool.OrderBy(preset => preset.GetEnergyCost()).First());

		return squad;
	}

	public static List<GridData.MapSize> GetMapSizes ( PlaythroughPhase _phase )
	{
		return GameConfig.current.game.divisions?.FirstOrDefault(rules => rules.phase == _phase)?.mapSizes;
	}

	public static Archetype[] GetPreferredArchetypes ( MatchStrategy _strategy )
	{
		GameConfig.StrategyArchetypes strategyArchetypes = GameConfig.current.game.strategyArchetypes?.FirstOrDefault(entry => entry.strategy == _strategy);
		return strategyArchetypes?.archetypes ?? Array.Empty<Archetype>();
	}

	public static List<GridData> GetMaps ( MissionData.MissionType _type, List<GridData.MapSize> _sizes, PlaythroughPhase _phase )
	{
		return GetMaps(_type).Where(map => map.earliestPhase <= _phase && (_sizes == null || _sizes.Count == 0 || _sizes.Contains(map.size))).ToList();
	}

	private static List<MissionData.MissionType> GetTypesWithMaps ( List<GridData.MapSize> _sizes, PlaythroughPhase _phase )
	{
		return GameAssets.current.game.mapsPerMissionType.Select(pair => pair.Key).Where(type => GetMaps(type, _sizes, _phase).Count > 0).ToList();
	}

	public static string GetMapDisplayName ( string _mapName )
	{
		return string.IsNullOrEmpty(_mapName) ? "" : LocalizationManager.Instance.Get("map/" + _mapName.ToLowerInvariant(), _mapName.Replace('_', ' '));
	}

	public static GridData FindMap ( string _mapName )
	{
		foreach (MapList mapList in GameAssets.current.game.mapsPerMissionType.Values)
		{
			GridData map = mapList?.maps.FirstOrDefault(candidate => candidate != null && candidate.name == _mapName);
			if (map != null)
				return map;
		}

		return GameConfig.current.game.GetStoryMaps().FirstOrDefault(map => map.name == _mapName);
	}

	public static UnitPreset FindEnemyPreset ( string _presetName )
	{
		foreach (UnitPresetList presetList in GameAssets.current.game.enemyPresetsPerPhase.Values)
		{
			UnitPreset preset = presetList?.presets.FirstOrDefault(candidate => candidate != null && candidate.name == _presetName);
			if (preset != null)
				return preset;
		}

		foreach (ChallengerData challenger in GameAssets.current.game.challengers)
		{
			UnitPreset preset = challenger?.team.FirstOrDefault(candidate => candidate != null && candidate.name == _presetName);
			if (preset != null)
				return preset;
		}

		return null;
	}

	public static List<GridData> GetMaps ( MissionData.MissionType _type )
	{
		return GameAssets.current.game.mapsPerMissionType.TryGetValue(_type, out MapList mapList) && mapList != null
			? mapList.maps.Where(map => map != null).ToList()
			: new List<GridData>();
	}

	public static GameDatas.ProceduralMatchData GenerateChallengerMatch ( ChallengerData _challenger, GameConfig.DivisionRules _rules )
	{
		List<GridData> maps = GetMaps(_challenger.type);
		if (maps.Count == 0 || !_challenger.team.Any(preset => preset != null))
			return null;

		GameDatas.ProceduralMatchData match = new();
		match.phase = _rules.phase;
		match.type = _challenger.type;
		match.strategy = _challenger.strategy;
		match.mapName = maps[UnityEngine.Random.Range(0, maps.Count)].name;
		match.challengerId = _challenger.id;
		match.enemyPresetNames = _challenger.team.Where(preset => preset != null).Select(preset => preset.name).ToList();
		match.enemyEnergyCap = _challenger.team.Where(preset => preset != null).Sum(preset => preset.GetEnergyCost());
		match.SetRewards(MissionData.GenerateRewardSet(MissionData.RollRewardTemplate(), _rules.creditPerPoint));
		return match;
	}

	public static ChallengerData FindChallenger ( string _id )
	{
		return string.IsNullOrEmpty(_id) ? null : GameAssets.current.game.challengers.FirstOrDefault(challenger => challenger != null && challenger.id == _id);
	}

	public static List<EntityEquipmentData> RollBlueprintOffers ( int _count, int _maxTier )
	{
		List<EntityEquipmentData> pool = GetLockedBlueprints().Where(data => data.blueprintTier <= _maxTier).ToList();
		List<EntityEquipmentData> offers = new();
		while (offers.Count < _count && pool.Count > 0)
		{
			int index = UnityEngine.Random.Range(0, pool.Count);
			offers.Add(pool[index]);
			pool.RemoveAt(index);
		}

		return offers;
	}

	private static IEnumerable<EntityEquipmentData> GetLockedBlueprints ()
	{
		GameDatas.PlayerSave save = GameDatas.current.currentPlayerSave;
		return GameAssets.current.equipments.Values
			.Where(data => data != null && data.canDropRandomly && data.requiresBlueprint && !save.IsBlueprintUnlocked(data.name) && !save.OwnsBlueprint(data.name)
				&& !IsChallengerSignature(data));
	}

	public static bool IsChallengerSignature ( EntityEquipmentData _data )
	{
		return _data != null && GameAssets.current.game.challengers.Any(challenger => challenger != null && challenger.signatureComponents.Contains(_data));
	}

	public static UnitPreset[] GetAllies ( MissionData.MissionType _type )
	{
		return GameAssets.current.game.alliesPerMissionType.TryGetValue(_type, out UnitPresetList allies) && allies != null
			? allies.presets.Where(preset => preset != null).ToArray()
			: Array.Empty<UnitPreset>();
	}
}
