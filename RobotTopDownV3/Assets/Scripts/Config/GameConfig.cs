using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using Sirenix.OdinInspector;
using System.Linq;

[CreateAssetMenu(fileName = "GameConfig", menuName = "ScriptableObject/GameConfig")]
public partial class GameConfig : ScriptableObject
{
	public static GameConfig current => ApplicationManager.config;

	public DebugSettings debug = new DebugSettings();
	public GameSettings game = new GameSettings();
	public Input input = new Input();
	public Meta meta = new Meta();
	public UI ui = new UI();
	public DatasConfigs datas = new DatasConfigs();
	public Parsing parsing = new Parsing();
	public Online online = new Online();

	[System.Serializable]
	public class Online
	{
		public float disconnectionWaitDuration = 60f;
		public float reconnectionAttemptInterval = 2f;
		[Tooltip("480 is Valve's public test application.")]
		public uint steamAppID = 480;
		[Min(1f)] public float lobbyRefreshInterval = 4f;
		[Tooltip("Units each player fields until online squads can be composed.")]
		public UnitPreset[] defaultSquad;
	}

	[System.Serializable]
	public class DebugSettings
	{
		public bool saveEntityDeathAndDamages = true;
		public bool skipFTUE = false;
	}

	[System.Serializable]
	public partial class GameSettings
	{
		[Title("Macro")]
		public int nbOfDayInCycle = 7;

		[Title("Micro")]
		public int zonePointsToWin = 5;
		public int sabotagePointHealth = 10;
		public float demolisherSabotageHitBonus = 1f;
		[Tooltip("Health of the walls a map marks as breakable. Fixed walls never break.")]
		[Min(1)] public int breakableWallHealth = 45;
		[Tooltip("Health of the covers a map marks as breakable.")]
		[Min(1)] public int coverHealth = 30;
		[Tooltip("Rounds in a row without any damage after which a match ends in a draw. 0 turns the rule off.")]
		[Min(0)] public int stalemateRounds = 3;

		[Title("Actions")]
		public EntityActionData defaultStartAction;
		public float actionDuration = 1f;
		public float entityRotationDuration = .5f;
		public int actionTokenPerRound = 10;

		[Title("Camera")]
		public float cameraMovementSpeed = 15f;
		public float cameraRotationDuration = .5f;
		public float cameraRotationStep = 90f;
		public Vector2 cameraMovementBoundsOffset = new Vector2(7f, 1.75f);
		public float cameraZoomSpeed;
		public Vector2 cameraZoomBounds;
		public float cameraPanSpeed = .05f;

		[Title("Entity")]
		[Range(0f, 1f)] public float baseHitChance = .4f;
		[MinMaxSlider(0f, 1f, true)] public Vector2 hitChanceBounds = new(.05f, .95f);
		[Tooltip("Evasion added against ranged attacks when the target moves during the tick of the attack.")]
		[Range(0f, 1f)] public float movingEvasion = .15f;
		[Range(0f, 2f)] public float aoeDefenseFactor = 1f;
		[Range(0f, 1f)] public float aoeEvadedDamageRatio = .5f;
		public SerializableDictionary<Tile.TileDirectionType, float> entityFlankRatio = new();
		public SerializableDictionary<TileGroundType, float> coverBonusPerGroundType;
		//public int SerializableDictionary<EntityActionData., > maxSlotAmountPerType
		public SerializableDictionary<NeuronalMembraneEquipmentData.VisionTypes, int> rangePerVisionType;

		[Title("Detection")]
		[Min(0)] public int heatedThermicRange = 10;
		[Min(1)] public int heatDuration = 10;
		[Min(1)] public int radarMotionDuration = 10;
		[Min(0)] public int occultedOpticRange = 5;
		[Range(0f, 1f)] public float radarShotPenalty = .2f;

		public int pushCollisionDamage = 2;
		public EntityStatusEnumID pushCollisionStatus = EntityStatusEnumID.Marked;
		[Min(0)] public int pushCollisionStatusDuration = 1;
		[Range(0f, 1f)] public float maxStatusDurationReduction = .5f;

		[Title("Hub")]
		public string hubSceneName;
		public string startScreenSceneName;
		[Min(1)] public int dailyMatchAmount = 4;
		[Min(1)] public int maxRewardComponentCount = 3;

		[Title("Day events")]
		[Range(0f, 1f)] public float randomDayEventChance = .5f;
		[Range(0f, 1f)] public float matchNextDayEventChance = .2f;
		[InfoBox("Cycle and day as shown in the hub, counted from 1.")]
		public List<ScriptedDayEvent> scriptedDayEvents = new();

		[Title("Procedural matches")]
		public StrategyArchetypes[] strategyArchetypes;
		[Range(0f, 1f)]
		public float expensiveEnemyChance = 0.35f;
		[Range(1f, 5f)]
		public float expensiveEnemyEnergyRatio = 2f;

		[Title("Ladder")]
		[FormerlySerializedAs("enemySquadRules")]
		public DivisionRules[] divisions;
		[Tooltip("dayCount of the first ranking day of a cycle; the hub shows it plus one.")]
		[Min(1)] public int rankingFirstDay = 4;
		public List<string> rivalNameKeys = new();
		[Range(0f, 1f)] public float rivalFactionShare = .75f;
		public BlueprintChoice classicWinBlueprints = new() { offered = 2, picked = 1 };
		public BlueprintChoice rankingWinBlueprints = new() { offered = 3, picked = 1 };
		public BlueprintChoice challengerWinBlueprints = new() { offered = 5, picked = 3 };
		[Tooltip("Offered once to every player on the first ranking day of the first cycle, on top of the tutorial squad.")]
		public SponsorSquad[] sponsorSquads;

		[Title("Story")]
		[Tooltip("Played once the first cycle is over.")]
		public DialogueData offerScene;
		public DialogueData endingScene;
		public DialogueData endCards;

		public DialogueData FindStoryScene ( string _name )
		{
			return string.IsNullOrEmpty(_name) ? null : GetStoryScenes().FirstOrDefault(scene => scene != null && scene.name == _name);
		}

		private IEnumerable<DialogueData> GetStoryScenes ()
		{
			yield return offerScene;
			yield return endingScene;
			yield return endCards;
			foreach (DivisionRules division in divisions ?? new DivisionRules[0])
			{
				yield return division.arrivalScene;
				yield return division.promotionScene;
				yield return division.thirdPlaceScene;
			}
			foreach (ZenithMatchRules match in GetZenithMatches())
				yield return match.briefing;
		}

		public IEnumerable<GridData> GetStoryMaps () => GetZenithMatches().Select(match => match.map).Where(map => map != null);

		private IEnumerable<ZenithMatchRules> GetZenithMatches ()
		{
			foreach (DivisionRules division in divisions ?? new DivisionRules[0])
			{
				if (division.exhibition != null)
					yield return division.exhibition;
				foreach (ZenithMatchRules rung in division.descentRungs ?? new List<ZenithMatchRules>())
					yield return rung;
			}
		}

		[Title("Economy")]
		[Tooltip("Share of a component's credit cost paid to repair it.")]
		[Range(0f, 1f)] public float repairPriceRatio = .25f;

	}

	[System.Serializable]
	public class ScriptedDayEvent
	{
		[Min(1)] public int cycle = 1;
		[Min(1)] public int day = 1;
		public DayEventData dayEvent;
	}

	[System.Serializable]
	public class DivisionRules
	{
		public PlaythroughPhase phase;
		public string nameKey;
		public string numeral = "I";
		[Tooltip("Challenger ids from the lower rank up: the last one is 1st.")]
		public List<string> challengerIds = new();
		[Min(0)] public int rivalCount = 5;
		[Tooltip("Squad energy budget of the weakest and of the strongest rival.")]
		public Vector2Int rivalEnergy = new(300, 650);
		public Vector2Int rivalUnits = new(3, 5);
		[Tooltip("Classic match energy budget with the player last, then first.")]
		public Vector2Int classicEnergy = new(300, 700);
		public Vector2Int classicUnits = new(3, 5);
		[Min(1)] public int creditPerPoint = 45;
		[Min(0)] public int corpoCreditsPerWin = 30;
		public DayEventData promotionEvent;
		public DialogueData arrivalScene;
		public DialogueData promotionScene;
		[Tooltip("Played the day after the player reaches 3rd.")]
		public DialogueData thirdPlaceScene;
		[Tooltip("Offered once among the day's matches after the player reaches 3rd. No name key: no exhibition.")]
		public ZenithMatchRules exhibition = new();
		[Tooltip("Not empty: this division is the Descente, from its first rung to the final.")]
		public List<ZenithMatchRules> descentRungs = new();

		public bool IsDescent => descentRungs != null && descentRungs.Count > 0;
		public bool HasExhibition => exhibition != null && !string.IsNullOrEmpty(exhibition.nameKey);
		[Tooltip("Map sizes this division can draw. Empty: any size.")]
		public List<GridData.MapSize> mapSizes = new();
	}

	[System.Serializable]
	public class ZenithMatchRules
	{
		public string nameKey;
		public MissionData.MissionType type = MissionData.MissionType.Extermination;
		[Tooltip("Empty: any map of the type.")]
		public GridData map;
		[Min(1)] public int units = 5;
		[Tooltip("Energy budget of the whole squad, borrowed units included.")]
		[Min(0)] public int energy = 900;
		[Tooltip("Beaten challengers whose star unit plays for Zenith.")]
		public List<string> challengerStarIds = new();
		[Tooltip("How many of the player's last disassembled units play for Zenith.")]
		[Min(0)] public int recycledUnits;
		public DialogueData briefing;
		[Tooltip("Launch button label key. Empty: the usual label.")]
		public string launchLabelKey;
	}

	[System.Serializable]
	public class BlueprintChoice
	{
		[Min(0)] public int offered;
		[Min(0)] public int picked;
	}

	[System.Serializable]
	public class SponsorSquad
	{
		public string id;
		public EntityEquipmentData.EntityFaction sponsor;
		public UnitPreset[] units;
		[Min(0)] public int corpoCredits = 75;

		public string NameKey => "sponsor_squad/" + id;
		public string DescriptionKey => "sponsor_squad/" + id + "_desc";

		public string GetUnitNameKey ( int _index )
		{
			return NameKey + "_unit" + (_index + 1);
		}

		public int GetEnergyCost ()
		{
			return units.Sum(_unit => _unit.GetEnergyCost());
		}
	}

	[System.Serializable]
	public class StrategyArchetypes
	{
		public MatchStrategy strategy;
		public Archetype[] archetypes;
	}

	[System.Serializable]
	public class Meta
	{
		public SerializableDictionary<LogConsole.LogEventType, Color> colorsPerType = new();
		public SerializableDictionary<EntityEquipmentData.SecondaryStat.StatType, EntityEquipmentData.SecondaryStat.StatTypeFormat> formatPerStartTypeDictionary = new();
	}
	
	[System.Serializable]
	public class UI
	{
		public float doubleClickDelay = 0.25f;
		public EntityEquipmentData.SecondaryStat.StatType[] damageStats;
		public EntityEquipmentData.SecondaryStat.StatType[] resistanceStats;
		public EntityEquipmentData.SecondaryStat.StatType[] statusStats;
		public Color opticVisionColor = new(.93f, .95f, .97f);
		public Color thermalVisionColor = new(1f, .42f, .24f);
		public Color radarVisionColor = new(.49f, 1f, .42f);
		public Color damageBonusColor = new(1f, .55f, .26f);
		public Color resistanceBonusColor = new(.36f, .78f, 1f);
		public Color statusBonusColor = new(.96f, .84f, .43f);
		public Color neutralBonusColor = new(.6f, .64f, .72f);
		public PanelMotion motion = new();

		public Color GetBonusColor ( EntityEquipmentData.SecondaryStat.StatType _stat )
		{
			return System.Array.IndexOf(damageStats, _stat) >= 0 ? damageBonusColor
				: System.Array.IndexOf(resistanceStats, _stat) >= 0 ? resistanceBonusColor
				: System.Array.IndexOf(statusStats, _stat) >= 0 ? statusBonusColor
				: neutralBonusColor;
		}

		public Color GetVisionColor ( NeuronalMembraneEquipmentData.VisionTypes _vision )
		{
			return _vision switch
			{
				NeuronalMembraneEquipmentData.VisionTypes.Thermic => thermalVisionColor,
				NeuronalMembraneEquipmentData.VisionTypes.Radar => radarVisionColor,
				_ => opticVisionColor
			};
		}
	}

	[System.Serializable]
	public class PanelMotion
	{
		[Title("Holo reveal of panel sections")]
		[Min(0f)] public float revealDuration = .5f;
		[Min(0f)] public float revealStagger = .1f;
		[Min(0f)] public float revealSoftness = 28f;
		[Min(1f)] public float scanLineHeight = 12f;
		public Color revealColor = new(.33f, .86f, .95f, 1f);
		[Range(0f, 1f)] public float trailAlpha = .16f;
		[Min(0f)] public float trailHeight = 110f;

		[Title("Leaving a hub place")]
		[Min(0f)] public float exitDuration = .24f;
		[Min(0f)] public float exitStagger = .05f;
		[Min(0f)] public float exitDistance = 90f;
		[Min(0f)] public float slideEntranceDelay = .14f;

		[Title("Micro-interactions")]
		[Min(1f)] public float buttonHoverScale = 1.03f;
		[Min(0f)] public float hoverDuration = .14f;
		[Range(.5f, 1f)] public float pressScale = .94f;
		[Min(0f)] public float pressDuration = .06f;
		[Range(0f, 1f)] public float shineAlpha = .3f;
		[Min(0f)] public float shineDuration = .45f;
		[Range(0f, 1f)] public float swapStartAlpha = .45f;
		[Min(0f)] public float swapDuration = .14f;
		[Min(0f)] public float fillDuration = .35f;
		[Min(0f)] public float growDuration = .22f;
	}

	[System.Serializable]
	public partial class DatasConfigs
	{
		public bool editorLoadDatasFromGamedatasFile = true;
	}

	[System.Serializable]
	public class Input
	{
		public float interactionRayCastLength = 100f;
		public LayerMask entityLayer;
		public LayerMask interactionRayCastLayer;
	}
	
	[System.Serializable]
	public class Parsing
	{
		public SerializableDictionary<string, AParsableScriptableObject> baseParsableScriptablePerType = new();
		public string componentsSpreadSheetID = "1asPOTM5y7hfi9BTQfmhWnc5LE11u-AnJiJSy8e4N2nw";
		public SerializableDictionary<EntityEquipmentData.EquipmentType, string> componentGUIDPerPage;
		public string unitSpreadSheetID = "1VPTLW1OzGi5roeEoKv5m_Snyd7L1KLC6NpavAElOX9g";
		public string actionSpreadSheetID = "1gWB84SxvMiAjTSE5vd_Hw6hnH3x50StHQw8tKQ9_fi8";
		public SerializableDictionary<EntityActionData.ActionType, string> actionGUIDPerPage;
	}

	public void Initialize ()
	{
	}
}
