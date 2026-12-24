using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public partial class GameDatas
{
	[Serializable]
	public class ProceduralMatchData
	{
		public MissionData.MissionType type;
		public MatchStrategy strategy;
		public PlaythroughPhase phase;
		public string mapName;
		public List<string> enemyPresetNames = new();
		public List<GeneratedUnitData> generatedEnemies = new();
		public List<ulong> rewardCredits = new();
		public List<string> rewardComponentNames = new();
		public string challengerId;
		public string nextDayEventName = "";
		public EntityEquipmentData.EntityFaction sponsor;
		public int enemyEnergyCap;
		public string titleKey = "";
		public string briefingName = "";
		public bool isExhibition;

		[NonSerialized] private MissionData m_missionData;

		public void SetRewards ( MissionData.RewardSet _rewardSet )
		{
			rewardCredits = new List<ulong>(_rewardSet.creditAmounts);
			rewardComponentNames = _rewardSet.components.Where(component => component != null).Select(component => component.name).ToList();
			m_missionData = null;
		}

		public MissionData GetMissionData ()
		{
			if (m_missionData != null)
				return m_missionData;

			GridData map = ResolveMap();
			MissionData missionData = ScriptableObject.CreateInstance<MissionData>();
			missionData.name = "ProceduralMatch_" + type;
			missionData.type = type;
			missionData.map = map;
			missionData.missionName = type + "_" + mapName;
			List<UnitPreset> enemies = enemyPresetNames.Select(ProceduralMatchGenerator.FindEnemyPreset).ToList();
			if (generatedEnemies != null)
				enemies.AddRange(generatedEnemies.Select(EnemyUnitGenerator.BuildPreset));
			missionData.enemies = enemies.Where(preset => preset != null).ToArray();
			missionData.allies = ProceduralMatchGenerator.GetAllies(type);
			missionData.currencyRewards = Array.Empty<MissionData.CurrencyReward>();
			missionData.equipmentRewards = new();
			missionData.unitReward = new();
			missionData.SetFixedRewardSet(BuildRewardSet());
			missionData.SetSponsor(sponsor);
			missionData.SetTeamStrategy(strategy);
			missionData.SetNextDayEvent(DayEventState.Find(nextDayEventName));
			missionData.SetEnemyEnergyCap(enemyEnergyCap);
			missionData.preMissionDialogue = GameConfig.current.game.FindStoryScene(briefingName);

			if (missionData.map == null)
				Debug.LogError("Procedural match map " + mapName + " is no longer in GameAssets.game.mapsPerMissionType.");
			if (missionData.enemies.Length < enemies.Count)
				Debug.LogWarning("Some enemies of a procedural match use presets or components that are no longer in GameAssets.");

			m_missionData = missionData;
			return missionData;
		}

		private GridData ResolveMap ()
		{
			GridData map = ProceduralMatchGenerator.FindMap(mapName);
			if (map != null)
				return map;

			List<GridData> maps = ProceduralMatchGenerator.GetMaps(type, ProceduralMatchGenerator.GetMapSizes(phase), phase);
			if (maps.Count == 0)
				maps = ProceduralMatchGenerator.GetMaps(type);
			if (maps.Count == 0)
			{
				maps = ProceduralMatchGenerator.GetMaps(MissionData.MissionType.Extermination);
				if (maps.Count == 0)
					return null;
				type = MissionData.MissionType.Extermination;
			}

			map = maps[UnityEngine.Random.Range(0, maps.Count)];
			Debug.LogWarning("Procedural match map " + mapName + " is no longer drawn: replaced by " + map.name + " (" + type + ").");
			mapName = map.name;
			return map;
		}

		private MissionData.RewardSet BuildRewardSet ()
		{
			MissionData.RewardSet rewardSet = new();
			rewardSet.creditAmounts.AddRange(rewardCredits);
			foreach (string componentName in rewardComponentNames)
			{
				if (GameAssets.current.equipments.TryGetValue(componentName, out EntityEquipmentData component))
					rewardSet.components.Add(component);
			}

			return rewardSet;
		}
	}
}
