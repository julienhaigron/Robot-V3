using Sirenix.OdinInspector;
using System;
using System.IO;
using System.Text;
using UnityEngine;
using System.Collections.Generic;
using System.Collections;
using System.Linq;
using Unity.Netcode;
#if UNITY_EDITOR
using UnityEditor;
#endif


[CreateAssetMenu(fileName = "GameDatas", menuName = "ScriptableObject/GameDatas")]
public partial class GameDatas : ScriptableObject
{
	public static GameDatas current => ApplicationManager.datas;
	private static string m_defaultSaveFile = "product.sav";
	public static string defaultSaveFile => m_defaultSaveFile;

	public static Action onBeforeSave;
	public static Action onAfterSave;
	public static Action onBeforeLoad;
	public static Action onAfterLoad;

	public static Action<CurrencyType> onCurrencyChanged;
	public static Action<CurrencyType, ulong> onCurrencyAdded;
	public static Action<CurrencyType, ulong, PlayerSave.CurrencyRemoveMode> onCurrencyRemoved;

	public static Action onNewDay;
	public static Action onNewCycle;

	private const int c_saveVersion = 1;
	private const string c_tempSuffix = ".tmp";
	private const string c_backupSuffix = ".bak";
	private const string c_bootSuffix = ".boot";
	private const byte c_saveFileEnd = 11;
	private static readonly byte[] s_saveFilePrefix = { 0, 1, 0, 0, 0, 255, 255, 255, 255, 1, 0, 0, 0, 0, 0, 0, 0, 6, 1, 0, 0, 0 };

#if UNITY_EDITOR
	[TitleGroup("Quick Settings")]
	[InfoBox("PreventSave is ignored in builds.")]
	public bool preventSave = false;

#endif

	[TitleGroup("Saved Datas")]
	public int saveVersion;
	[TitleGroup("Saved Datas")]
	public App app = new App();
	[TitleGroup("Saved Datas")]
	public Game game = new Game();
	[TitleGroup("Saved Datas")]
	public List<PlayerSave> playerSaves = new List<PlayerSave>();
	private static int s_onlineEquipmentCounter;

	public int GetNextEquipmentIndex ()
	{
		return GameManager.Instance != null && GameManager.Instance.IsOnline ? s_onlineEquipmentCounter++ : currentPlayerSave.equipmentCounter++;
	}

	public PlayerSave currentPlayerSave
	{
		get
		{
			if (playerSaves == null)
				playerSaves = new List<PlayerSave>();

			if (!IsValidSaveID(game.lastPlayerSaveSelectedID))
			{
				int fallbackID = playerSaves.FindIndex(save => save != null);
				if (fallbackID < 0)
				{
					CreateSave("NewSave");
					fallbackID = playerSaves.Count - 1;
				}

				game.lastPlayerSaveSelectedID = fallbackID;
			}

			return playerSaves[game.lastPlayerSaveSelectedID];
		}
	}

	[System.Serializable]
	public partial class App
	{
		public float masterVolume = 1f;
		public float musicVolume = 1f;
		public float sfxVolume = 1f;
		public float uiVolume = 1f;
		public SystemLanguage language = SystemLanguage.French;
		public int qualityLevel = -1;
		public string inputBindingOverridesJson = "";
		public bool fogVisionLayers = false;
		public bool showTips = true;
	}

	[System.Serializable]
	public partial class Game
	{
		public int lastPlayerSaveSelectedID = -1;
	}

	public void CreateSave ( string _saveName, bool _hasTutorials = true )
	{
		PlayerSave newSave = new PlayerSave();
		newSave.saveName = _saveName;
		newSave.hasTutorials = _hasTutorials;
		playerSaves.Add(newSave);
		newSave.Initialize();
	}

	public bool RenameSave ( int _saveID, string _newName )
	{
		string trimmedName = _newName == null ? null : _newName.Trim();
		if (!IsValidSaveID(_saveID) || string.IsNullOrEmpty(trimmedName))
			return false;

		playerSaves[_saveID].saveName = trimmedName;
		return true;
	}

	public bool DeleteSave ( int _saveID )
	{
		if (!IsValidSaveID(_saveID))
			return false;

		playerSaves.RemoveAt(_saveID);

		if (playerSaves.Count == 0 || game.lastPlayerSaveSelectedID == _saveID)
			game.lastPlayerSaveSelectedID = -1;
		else if (game.lastPlayerSaveSelectedID > _saveID)
			game.lastPlayerSaveSelectedID--;

		return true;
	}

	public bool hasAnySave
	{
		get
		{
			if (playerSaves == null)
				return false;

			for (int i = 0; i < playerSaves.Count; i++)
				if (playerSaves[i] != null)
					return true;

			return false;
		}
	}

	public bool IsValidSaveID ( int _saveID )
	{
		return playerSaves != null && _saveID >= 0 && _saveID < playerSaves.Count && playerSaves[_saveID] != null;
	}

	private void StampCurrentSaveTime ()
	{
		if (IsValidSaveID(game.lastPlayerSaveSelectedID))
			playerSaves[game.lastPlayerSaveSelectedID].lastSaveTimeTicks = DateTime.Now.Ticks;
	}

	[System.Serializable]
	public class PlayerSave
	{
		public string saveName;

		public long lastSaveTimeTicks = 0;

		public string GetLastSaveTimeText ()
		{
			if (lastSaveTimeTicks <= 0)
				return LocalizationManager.Instance.Get(LocalizationKey.save_never_saved);

			DateTime lastSave = new DateTime(lastSaveTimeTicks);
			TimeSpan elapsed = DateTime.Now - lastSave;
			if (elapsed < TimeSpan.Zero)
				elapsed = TimeSpan.Zero;

			if (elapsed.TotalMinutes < 1d)
				return string.Format(LocalizationManager.Instance.Get(LocalizationKey.save_time_seconds), (int)elapsed.TotalSeconds);
			if (elapsed.TotalHours < 1d)
				return string.Format(LocalizationManager.Instance.Get(LocalizationKey.save_time_minutes), (int)elapsed.TotalMinutes);
			if (elapsed.TotalDays < 1d)
				return string.Format(LocalizationManager.Instance.Get(LocalizationKey.save_time_hours), (int)elapsed.TotalHours);
			if (elapsed.TotalDays < 7d)
				return string.Format(LocalizationManager.Instance.Get(LocalizationKey.save_time_days), (int)elapsed.TotalDays);

			return string.Format(LocalizationManager.Instance.Get(LocalizationKey.save_last_played), lastSave.ToString("g"));
		}

		public List<EntitySavedData> allBuiltUnits = new();
		public List<int> squadUnitsIndex = new();
		public List<Component> equipmentInventory = new();
		public List<Component> unavailableComponents = new();
		public int equipmentCounter = 0;

		public SerializableDictionary<CurrencyType, ulong> currencies = new SerializableDictionary<CurrencyType, ulong>();
		public SerializableDictionary<CurrencyType, ulong> totalCurrenciesGot = new SerializableDictionary<CurrencyType, ulong>();
		public SerializableDictionary<CurrencyType, ulong> totalCurrenciesSpent = new SerializableDictionary<CurrencyType, ulong>();

		public SerializableDictionary<string, int> upgradeLevels = new SerializableDictionary<string, int>();

		public List<string> unlockedBlueprints = new();
		public List<string> ownedBlueprints = new();
		public List<string> beatenChallengers = new();
		public List<string> discoveredEntries = new();
		public DivisionLadder ladder = new();
		public List<string> pendingStoryScenes = new();
		public List<GeneratedUnitData> disassembledUnits = new();
		public bool pendingEnding;
		public string sponsorSquadId = "";

		public DayData dayData = new();
		public int cycleCount = 0;
		public int dayCount = 0;
		public DayEventState dayEvent = new();
		public string pendingDayEventName = "";

		public DivisionLadder Ladder
		{
			get
			{
				if (!ladder.IsStarted && !IsTutorialPhase)
					ladder.Start(1, this);
				return ladder;
			}
		}

		public bool IsRankingDay => dayCount >= GameConfig.current.game.rankingFirstDay;
		public bool CanChallenge => IsRankingDay && Ladder.Opponent != null;
		public int MaxStructureLevel => IsTutorialPhase ? 1 : Ladder.division;
		public bool AreUnitsProtected => IsTutorialPhase && dayCount < FTUEManager.FIRST_DAMAGE_DAY;
		public bool IsRecyclerOpen => !IsTutorialPhase || dayCount >= FTUEManager.RECYCLER_DAY;
		public bool IsRepairStationOpen => !IsTutorialPhase || dayCount >= FTUEManager.REPAIR_DAY;
		public bool AreShopsOpen => !IsTutorialPhase;
		public bool IsIntroPending => IsTutorialPhase && dayCount < 0;

		public bool IsTutorialPhase
		{
			get
			{
#if UNITY_EDITOR
				if (GameConfig.current.debug.skipFTUE)
					return false;
#endif
				return hasTutorials && cycleCount == 0 && dayCount < GameConfig.current.game.rankingFirstDay;
			}
		}

		public bool IsBlueprintUnlocked ( string _componentName )
		{
			return unlockedBlueprints.Contains(_componentName);
		}

		public void UnlockBlueprint ( string _componentName )
		{
			if (!string.IsNullOrEmpty(_componentName) && !unlockedBlueprints.Contains(_componentName))
				unlockedBlueprints.Add(_componentName);
		}

		public bool OwnsBlueprint ( string _componentName )
		{
			return ownedBlueprints.Contains(_componentName);
		}

		public void AddOwnedBlueprint ( string _componentName )
		{
			if (!string.IsNullOrEmpty(_componentName) && !OwnsBlueprint(_componentName) && !IsBlueprintUnlocked(_componentName))
				ownedBlueprints.Add(_componentName);
		}

		public bool CanAfford ( System.Tuple<CurrencyType, ulong> _price )
		{
			return currencies.TryGetValue(_price.Item1, out ulong owned) && _price.Item2 <= owned;
		}

		public int GetSquadEnergyUsed ()
		{
			int total = 0;
			foreach (int index in squadUnitsIndex)
				total += allBuiltUnits[index].GetTotalEnergyUsed();

			return total;
		}

		public bool IsSquadEnergyValid => GetSquadEnergyUsed() <= GameAssets.current.game.HangarStructureUpgrade.GetCurrentMaxSquadEnergyAmount();

		public string GetSquadRefusal ()
		{
			LocalizationManager localization = LocalizationManager.Instance;
			if (squadUnitsIndex.Count == 0)
				return localization.Get(LocalizationKey.squad_refusal_empty);

			EntitySavedData unfitUnit = GetSquadEntitiesData().FirstOrDefault(unit => !unit.IsUnitValid());
			if (unfitUnit != null)
				return string.Format(localization.Get(LocalizationKey.squad_refusal_out_of_service), unfitUnit.name);

			return IsSquadEnergyValid ? null : string.Format(localization.Get(LocalizationKey.squad_refusal_energy)
				, GetSquadEnergyUsed(), GameAssets.current.game.HangarStructureUpgrade.GetCurrentMaxSquadEnergyAmount());
		}

		public int FreeHangarSlots => Mathf.Max(0, GameAssets.current.game.HangarStructureUpgrade.GetCurrentMaxHangarUnit() - allBuiltUnits.Count);
		public bool IsHangarFull => FreeHangarSlots == 0;
		public int InventoryCapacity => GameAssets.current.game.HangarStructureUpgrade.GetCurrentMaxComponentCapacity();
		public int FreeInventorySlots => Mathf.Max(0, InventoryCapacity - equipmentInventory.Count);
		public bool IsInventoryFull => FreeInventorySlots == 0;

		public bool TryProcessBlueprint ( EntityEquipmentData _component )
		{
			System.Tuple<CurrencyType, ulong> price = _component.GetBlueprintProcessingPrice();
			if (!OwnsBlueprint(_component.name) || !CanAfford(price))
				return false;

			RemoveCurrency(price.Item1, price.Item2, CurrencyRemoveMode.Spent);
			ownedBlueprints.Remove(_component.name);
			UnlockBlueprint(_component.name);
			return true;
		}

		public void QueueStoryScene ( DialogueData _scene )
		{
			if (_scene != null)
				pendingStoryScenes.Add(_scene.name);
		}

		public bool IsSponsorSquadDue => cycleCount == 0 && dayCount == GameConfig.current.game.rankingFirstDay
			&& string.IsNullOrEmpty(sponsorSquadId) && GameConfig.current.game.sponsorSquads is { Length: > 0 };

		public void JoinSponsor ( GameConfig.SponsorSquad _squad )
		{
			sponsorSquadId = _squad.id;
			for (int i = 0; i < _squad.units.Length; i++)
				_squad.units[i].AddToUnits(true, LocalizationManager.Instance.Get(_squad.GetUnitNameKey(i)));
			AddCurrency(EntityEquipmentData.GetFactionCurrency(_squad.sponsor), (ulong)_squad.corpoCredits);
		}

		public void MarkChallengerBeaten ( string _challengerId )
		{
			if (string.IsNullOrEmpty(_challengerId) || beatenChallengers.Contains(_challengerId))
				return;

			beatenChallengers.Add(_challengerId);
			ChallengerData challenger = ProceduralMatchGenerator.FindChallenger(_challengerId);
			if (challenger == null)
				return;

			foreach (EntityEquipmentData signature in challenger.signatureComponents.Where(component => component != null))
				UnlockBlueprint(signature.name);
		}

		//tutos
		public bool hasTutorials = true;
		public bool didStartTuto = false;
		public List<string> seenGuides = new();

		[Serializable]
		public class DayData
		{
			public static readonly EntityEquipmentData.EntityFaction[] ShopFactions = { EntityEquipmentData.EntityFaction.Psy, EntityEquipmentData.EntityFaction.Commando, EntityEquipmentData.EntityFaction.Paladin };

			public List<ShopComponentData> itemsInShop = new();
			public SerializableDictionary<EntityEquipmentData.EntityFaction, int> shopRerollsUsed = new();
			public SerializableDictionary<EntityEquipmentData.EntityFaction, int> shopFreezesUsed = new();
			public List<RecyclingComponentData> currentlyRecyclingComponents = new();
			public List<RepairingUnitData> repairingComponents = new();
			public List<ProceduralMatchData> dayMatches = new();

			[Serializable]
			public class ShopComponentData
			{
				public Component component;
				public EntityEquipmentData.EntityFaction shopFaction = EntityEquipmentData.EntityFaction.Noone;
				public bool isFrozen = false;
				public EntityEquipmentData.EntityFaction frozenTodayInShop = EntityEquipmentData.EntityFaction.Noone;
			}

			[Serializable]
			public class RecyclingComponentData
			{
				public Component component;
				public int remainingTime;
				public int yieldBonusPercent;
			}

			[Serializable]
			public class RepairingUnitData
			{
				public EntitySavedData unit;
				public bool wasUsedToday;
			}

			public static void EnsureSlots<T> ( List<T> _slots, int _count ) where T : new()
			{
				while (_slots.Count < _count)
					_slots.Add(new());
			}

		}

		[Button]
		public void NewDay ()
		{
			dayCount++;
			if (dayCount >= GameConfig.current.game.nbOfDayInCycle)
				NewCycle();

			foreach (DayData.ShopComponentData shopData in dayData.itemsInShop)
				if (shopData != null)
					shopData.frozenTodayInShop = EntityEquipmentData.EntityFaction.Noone;

			dayData.shopRerollsUsed.Clear();
			dayData.shopFreezesUsed.Clear();

			//recycling component
			foreach (DayData.RecyclingComponentData data in dayData.currentlyRecyclingComponents)
			{
				if (data == null)
					continue;

				data.remainingTime--;
				if (data.remainingTime < 0)
					data.remainingTime = 0;
			}

			foreach (DayData.RepairingUnitData data in dayData.repairingComponents)
				if (data != null)
					data.wasUsedToday = false;

			StartDay();
			onNewDay?.Invoke();
		}

		public string PassDays ( int _dayAmount, List<DayData.RecyclingComponentData> _recycledComponents )
		{
			string report = "";
			for (int i = 0; i < _dayAmount; i++)
			{
				NewDay();
				string finishedToday = ProcessRecycledComponents(out List<DayData.RecyclingComponentData> recycledToday);
				_recycledComponents.AddRange(recycledToday);
				if (!string.IsNullOrEmpty(finishedToday))
					report += string.Format(LocalizationManager.Instance.Get(LocalizationKey.return_hub_day_header), dayCount + 1) + "\n" + finishedToday;
			}

			return report;
		}

		public void StartDay ()
		{
			dayEvent = DayEventState.Roll(this, dayEvent.eventName);
			dayEvent.ApplyDayStartRepairs(this);
			RefillShop();
			dayData.dayMatches = ProceduralMatchGenerator.GenerateDay(this);
		}

		public List<ProceduralMatchData> GetDayMatches ()
		{
			if (dayData.dayMatches.Count == 0)
				dayData.dayMatches = ProceduralMatchGenerator.GenerateDay(this);

			return dayData.dayMatches;
		}

		public bool IsTomorrowScripted => dayCount + 1 >= GameConfig.current.game.nbOfDayInCycle
			? DayEventState.FindScripted(cycleCount + 1, 0) != null
			: DayEventState.FindScripted(cycleCount, dayCount + 1) != null;

		public void RefillShop ()
		{
			foreach (EntityEquipmentData.EntityFaction shopFaction in DayData.ShopFactions)
				RefillShop(shopFaction);
		}

		public void RefillShop ( EntityEquipmentData.EntityFaction _shopFaction )
		{
			EnsureShopsAreSplit();
			dayData.itemsInShop.RemoveAll(shopData => shopData.shopFaction == _shopFaction && !shopData.isFrozen);
			FillShop(_shopFaction);
		}

		public void EnsureShopsAreSplit ()
		{
			if (!dayData.itemsInShop.Any(shopData => shopData == null || shopData.shopFaction == EntityEquipmentData.EntityFaction.Noone))
				return;

			foreach (DayData.ShopComponentData shopData in dayData.itemsInShop)
			{
				if (shopData != null && shopData.shopFaction == EntityEquipmentData.EntityFaction.Noone && shopData.component != null
					&& shopData.component.TryGetData(out EntityEquipmentData equipmentData))
					shopData.shopFaction = equipmentData.faction;
			}

			dayData.itemsInShop.RemoveAll(shopData => shopData == null || !DayData.ShopFactions.Contains(shopData.shopFaction));

			foreach (EntityEquipmentData.EntityFaction shopFaction in DayData.ShopFactions)
				FillShop(shopFaction);
		}

		private void FillShop ( EntityEquipmentData.EntityFaction _shopFaction )
		{
			ShopStructureUpgrade shopUpgrade = GameAssets.current.game.GetShopStructureUpgrade(_shopFaction);
			if (shopUpgrade == null)
				return;

			List<EntityEquipmentData> shopPool = GameAssets.current.GetRandomlyDroppableEquipments().Where(data => data.faction == _shopFaction).ToList();
			int maxItemAmount = shopUpgrade.GetMaxItemAmount() + dayEvent.ShopExtraItems(_shopFaction);
			int itemAmount = dayData.itemsInShop.Count(shopData => shopData.shopFaction == _shopFaction);

			while (shopPool.Count > 0 && itemAmount < maxItemAmount)
			{
				EntityEquipmentData equipmentData = shopPool.RandomElement();
				dayData.itemsInShop.Add(new() { component = new() { ID = equipmentData.name + equipmentCounter++, dataID = equipmentData.name, isDamaged = false }, shopFaction = _shopFaction, isFrozen = false });
				itemAmount++;
			}
		}

		public void RepairEverything ()
		{
			foreach (EntitySavedData unit in allBuiltUnits)
			{
				if (unit == null)
					continue;

				foreach (Component equipment in unit.GetAllEquipments())
					equipment.isDamaged = false;

				unit.isRepairing = false;
			}

			foreach (Component equipment in equipmentInventory)
				if (equipment != null)
					equipment.isDamaged = false;
		}

		public string ProcessRecycledComponents (out List<DayData.RecyclingComponentData> _recycledComponent )
		{
			string report = "";
			_recycledComponent = new();

			for (int i = 0; i < dayData.currentlyRecyclingComponents.Count; i++)
			{
				DayData.RecyclingComponentData data = dayData.currentlyRecyclingComponents[i];
				if (data == null || data.component == null || string.IsNullOrEmpty(data.component.ID) || data.remainingTime > 0)
					continue;

				_recycledComponent.Add(data);
				EntityEquipmentData componentData = data.component.GetData<EntityEquipmentData>();
				report += string.Format(LocalizationManager.Instance.Get(LocalizationKey.return_hub_recycled), componentData.GetLocalizedName()) + "\n";

				System.Tuple<CurrencyType, ulong> sellingPrice = componentData.GetRecyclingPrice(data.yieldBonusPercent);
				AddCurrency(sellingPrice.Item1, sellingPrice.Item2);
				dayData.currentlyRecyclingComponents[i] = null;
			}

			return report;
		}

		[Button]
		public void NewCycle ()
		{
			cycleCount++;
			dayCount = 0;
			if (cycleCount == 1)
				QueueStoryScene(GameConfig.current.game.offerScene);
			onNewCycle?.Invoke();
		}

		public List<EntitySavedData> GetSquadEntitiesData ()
		{
			List<EntitySavedData> squadData = new();
			foreach (int entityIndex in squadUnitsIndex)
				squadData.Add(allBuiltUnits[entityIndex]);

			return squadData;
		}

		public List<int> GetUnitIndicesSquadFirst ()
		{
			List<int> orderedIndices = squadUnitsIndex.Where(index => index >= 0 && index < allBuiltUnits.Count).Distinct().ToList();
			for (int i = 0; i < allBuiltUnits.Count; i++)
			{
				if (!orderedIndices.Contains(i))
					orderedIndices.Add(i);
			}

			return orderedIndices;
		}

		public Component AddComponentToInventory ( EntityEquipmentData _data )
		{
			string newID = _data == null ? null : _data.name + equipmentCounter;
			if (_data == null || string.IsNullOrEmpty(newID))
				return null;

			Component equipment = new() { ID = newID, dataID = _data.name };

			AddEquipmentToInventory(equipment);

			return equipment;
		}

		public void AddEquipmentToInventory(Component _equipment )
		{
			if (_equipment == null || string.IsNullOrEmpty(_equipment.ID) || equipmentInventory.Contains(_equipment))
				return;

			if (_equipment.acquisitionDateTicks <= 0)
				_equipment.acquisitionDateTicks = DateTime.UtcNow.Ticks;

			equipmentInventory.Add(_equipment);
			equipmentCounter++;
		}

		public void RemoveEquipmentFromInventory ( Component _data )
		{
			equipmentInventory.Remove(_data);
		}

		public bool DisassembleUnit ( EntitySavedData _unit, bool _joinsZenith = false )
		{
			if (_unit == null)
				return false;

			if (_joinsZenith)
				disassembledUnits.Add(EnemyUnitGenerator.FromSavedUnit(_unit));
			foreach (Component component in _unit.GetAllComponents())
				AddEquipmentToInventory(component);

			_unit.ClearAllComponents();
			
			int removedIndex = allBuiltUnits.IndexOf(_unit);
			if (removedIndex < 0)
				return false;
			allBuiltUnits.RemoveAt(removedIndex);
			squadUnitsIndex.Remove(removedIndex);

			for (int i = 0; i < squadUnitsIndex.Count; i++)
				if (squadUnitsIndex[i] > removedIndex)
					squadUnitsIndex[i]--;

			for (int i = 0; i < allBuiltUnits.Count; i++)
				allBuiltUnits[i].index = i;

			return true;
		}

		public EntitySavedData AddNewUnit ( EntitySavedData _newUnit, bool _addToSquad )
		{
			//_newUnit.name = "New Unit";
			_newUnit.index = allBuiltUnits.Count;

			if (_newUnit.currentHp <= 0)
				_newUnit.currentHp = _newUnit.GetMaxHealth();

			if (_addToSquad && _newUnit.CanAddToSquad())
				squadUnitsIndex.Add(allBuiltUnits.Count);
			allBuiltUnits.Add(_newUnit);

			return _newUnit;
		}

		[Serializable]
		public class Component : INetworkSerializable
		{
			public string ID;
			public string dataID;
			public bool isDamaged = false;
			public long acquisitionDateTicks;
			//public bool[] areSlotsDamaged;

			public void NetworkSerialize<T> ( BufferSerializer<T> serializer ) where T : IReaderWriter
			{
				serializer.SerializeNullable(ref ID);
				serializer.SerializeNullable(ref dataID);
				serializer.SerializeValue(ref isDamaged);
				serializer.SerializeValue(ref acquisitionDateTicks);
				//serializer.SerializeValue(ref areSlotsDamaged);
			}

			public T GetData<T> () where T : EntityEquipmentData
			{
				if (string.IsNullOrEmpty(dataID) || !GameAssets.current.equipments.ContainsKey(dataID))
					return null;

				return GameAssets.current.equipments[dataID] as T;
			}

			public bool TryGetData<T> ( out T _data ) where T : EntityEquipmentData
			{
				_data = GetData<T>();
				return _data != null;
			}
		}

		public void Initialize ()
		{
			AddMissingEntries();
			NewDay();
			dayCount = 0;
		}

		public void RepairAfterLoad ()
		{
			AddMissingEntries();
			SetAsideUnavailableComponents();
		}

		private void AddMissingEntries ()
		{
			if (currencies == null)
			{
				currencies = new SerializableDictionary<CurrencyType, ulong>();
			}
			if (totalCurrenciesGot == null)
			{
				totalCurrenciesGot = new SerializableDictionary<CurrencyType, ulong>();
			}
			if (totalCurrenciesSpent == null)
			{
				totalCurrenciesSpent = new SerializableDictionary<CurrencyType, ulong>();
			}
			foreach (KeyValuePair<CurrencyType, Currency> currency in GameAssets.current.currencies)
			{
				if (!currencies.ContainsKey(currency.Key))
				{
					currencies.Add(currency.Key, currency.Value.baseCurrency);
				}
				if (!totalCurrenciesGot.ContainsKey(currency.Key))
				{
					totalCurrenciesGot.Add(currency.Key, currency.Value.baseCurrency);
				}
				if (!totalCurrenciesSpent.ContainsKey(currency.Key))
				{
					totalCurrenciesSpent.Add(currency.Key, 0);
				}
			}

			if (upgradeLevels == null)
			{
				upgradeLevels = new SerializableDictionary<string, int>();
			}
			foreach (UpgradeAsset upgrade in GameAssets.current.upgrades)
			{
				if (!upgradeLevels.ContainsKey(upgrade.saveKey))
				{
					upgradeLevels.Add(upgrade.saveKey, 0);
				}
			}
		}

		private static bool IsUnavailable ( Component _component )
		{
			return _component != null && !string.IsNullOrEmpty(_component.ID) && _component.GetData<EntityEquipmentData>() == null;
		}

		private void SetAside ( Component _component )
		{
			if (unavailableComponents.Contains(_component))
				return;

			Debug.LogWarning("Save: component " + _component.dataID + " no longer exists, set aside.");
			unavailableComponents.Add(_component);
		}

		private void SetAsideUnavailableSlots ( Component[] _slots )
		{
			if (_slots == null)
				return;

			for (int i = 0; i < _slots.Length; i++)
			{
				if (IsUnavailable(_slots[i]))
				{
					SetAside(_slots[i]);
					_slots[i] = null;
				}
			}
		}

		private void SetAsideUnavailableComponents ()
		{
			for (int i = unavailableComponents.Count - 1; i >= 0; i--)
			{
				if (!IsUnavailable(unavailableComponents[i]))
				{
					AddEquipmentToInventory(unavailableComponents[i]);
					unavailableComponents.RemoveAt(i);
				}
			}

			foreach (EntitySavedData unit in allBuiltUnits.ToArray())
			{
				if (IsUnavailable(unit.frame) || IsUnavailable(unit.reactor) || IsUnavailable(unit.neuronalMembrane) || IsUnavailable(unit.brain))
				{
					DisassembleUnit(unit);
					continue;
				}

				SetAsideUnavailableSlots(unit.arms);
				SetAsideUnavailableSlots(unit.auxiliar);
				SetAsideUnavailableSlots(unit.chipsets);
			}

			for (int i = equipmentInventory.Count - 1; i >= 0; i--)
			{
				if (IsUnavailable(equipmentInventory[i]))
				{
					SetAside(equipmentInventory[i]);
					equipmentInventory.RemoveAt(i);
				}
			}

			for (int i = 0; i < dayData.currentlyRecyclingComponents.Count; i++)
			{
				DayData.RecyclingComponentData data = dayData.currentlyRecyclingComponents[i];
				if (data != null && IsUnavailable(data.component))
				{
					SetAside(data.component);
					dayData.currentlyRecyclingComponents[i] = null;
				}
			}

			dayData.itemsInShop.RemoveAll(shopData => shopData != null && IsUnavailable(shopData.component));
		}

		#region Currencies

		public enum CurrencyRemoveMode
		{
			Spent,
			Lost,
		}

		public void AddCurrency ( CurrencyType _type, ulong _amount, string eventID )
		{
			if (_amount <= 0ul)
				return;

			AddCurrency(_type, _amount);
		}

		public void RemoveCurrency ( CurrencyType _type, ulong _amount, string eventID, CurrencyRemoveMode _currencyRemoveMode = CurrencyRemoveMode.Spent )
		{
			if (_amount <= 0ul)
				return;

			RemoveCurrency(_type, _amount, _currencyRemoveMode);
		}

		public void AddCurrency ( CurrencyType _type, ulong _amount )
		{
			if (_amount <= 0ul)
				return;

			//GameConfig.current.feedbacks.addCurrencyFeedback.PlayQueue(0, feedback);
			currencies[_type] += _amount;
			totalCurrenciesGot[_type] += _amount;

			onCurrencyChanged?.Invoke(_type);
			onCurrencyAdded?.Invoke(_type, _amount);
		}

		public void RemoveCurrency ( CurrencyType _type, ulong _amount, CurrencyRemoveMode _currencyRemoveMode = CurrencyRemoveMode.Spent )
		{
			if (_amount <= 0ul)
				return;

			//GameConfig.current.feedbacks.removeCurrencyFeedback.Play(feedback);
			if (_amount > currencies[_type])
			{
				Debug.LogWarning("TRIED TO REMOVE MORE CURRENCY " + _type.ToString() + " THAN POSSESSED (" + currencies[_type] + " - " + _amount + ")");
				totalCurrenciesSpent[_type] += currencies[_type];
				onCurrencyRemoved?.Invoke(_type, currencies[_type], _currencyRemoveMode);
				currencies[_type] = 0;
			}
			else
			{
				currencies[_type] -= _amount;
				totalCurrenciesSpent[_type] += _amount;
				onCurrencyRemoved?.Invoke(_type, _amount, _currencyRemoveMode);
			}
			onCurrencyChanged?.Invoke(_type);
		}

		#endregion

	}

	#region Saving
	public static void Save ( GameDatas datas, string savePath = null, bool usePersistentPath = true )
	{
		if (datas == null)
		{
			return;
		}
#if UNITY_EDITOR
		if (datas.preventSave)
		{
			return;
		}
#endif

		onBeforeSave?.Invoke();

		datas.StampCurrentSaveTime();
		datas.saveVersion = c_saveVersion;

		string path = ResolveSavePath(savePath, usePersistentPath);
		try
		{
			WriteSaveFile(path, DatasToJson(datas), IsMainSaveFile(path));
		}
		catch (Exception e)
		{
			Debug.LogError("Save failed, the previous file is kept: " + e);
		}
		SetDatasDirty(datas);

		onAfterSave?.Invoke();
	}

	public static void Save ( string savePath = null )
	{
		Save(ApplicationManager.datas, savePath);
	}

	public void Save ()
	{
		Save(this, m_defaultSaveFile);
	}

	private static void WriteSaveFile ( string _path, string _json, bool _keepBackup )
	{
		string tempPath = _path + c_tempSuffix;
		using (FileStream stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
		using (BinaryWriter writer = new BinaryWriter(stream, new UTF8Encoding(false)))
		{
			writer.Write(s_saveFilePrefix);
			writer.Write(_json);
			writer.Write(c_saveFileEnd);
			writer.Flush();
			stream.Flush(true);
		}

		if (!File.Exists(_path))
		{
			File.Move(tempPath, _path);
			return;
		}

		string backupPath = _keepBackup ? _path + c_backupSuffix : null;
		try
		{
			File.Replace(tempPath, _path, backupPath, true);
		}
		catch (Exception e)
		{
			Debug.LogWarning("Atomic save replace failed, copying instead: " + e.Message);
			if (backupPath != null)
				File.Copy(_path, backupPath, true);
			File.Copy(tempPath, _path, true);
			File.Delete(tempPath);
		}
	}

	public static GameDatas LoadFromJson ( string jsonDatas )
	{
		GameDatas gameDatas = ScriptableObject.CreateInstance<GameDatas>();

		if (jsonDatas != null)
		{
			try
			{
				JsonUtility.FromJsonOverwrite(jsonDatas, gameDatas);
			}
			catch (Exception e)
			{
				Debug.LogError(e.Message);
			}
		}

		gameDatas.Initialize();

		//Save(gameDatas);
		return gameDatas;
	}

	private static string ResolveSavePath ( string _savePath, bool _usePersistentPath = true )
	{
		string savePath = _savePath ?? m_defaultSaveFile;
		return _usePersistentPath && !savePath.StartsWith(Application.persistentDataPath) ? Application.persistentDataPath + "/" + savePath : savePath;
	}

	private static bool IsMainSaveFile ( string _resolvedPath )
	{
		return _resolvedPath == ResolveSavePath(m_defaultSaveFile);
	}

	private static string ReadSaveJson ( string _savePath, bool _usePersistentPath )
	{
		string savePath = ResolveSavePath(_savePath, _usePersistentPath);
		if (!File.Exists(savePath))
			return null;

		if (TryReadSaveFile(savePath, out string json, out int version))
		{
			if (IsMainSaveFile(savePath))
			{
				TryCopy(savePath, savePath + c_bootSuffix);
				if (version > c_saveVersion && !File.Exists(savePath + ".v" + version))
					TryCopy(savePath, savePath + ".v" + version);
			}
			return json;
		}

		if (!IsMainSaveFile(savePath))
			return null;

		TryCopy(savePath, savePath + ".corrupt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
		foreach (string backupPath in new[] { savePath + c_backupSuffix, savePath + c_bootSuffix })
		{
			if (File.Exists(backupPath) && TryReadSaveFile(backupPath, out json, out _))
			{
				Debug.LogWarning("Save file unreadable, restored from " + backupPath);
				TryCopy(backupPath, savePath);
				return json;
			}
		}
		return null;
	}

	private static bool TryReadSaveFile ( string _path, out string _json, out int _version )
	{
		_json = null;
		_version = 0;
		GameDatas probe = CreateInstance<GameDatas>();
		try
		{
			using (BinaryReader reader = new BinaryReader(File.OpenRead(_path), new UTF8Encoding(false, true)))
			{
				if (!reader.ReadBytes(s_saveFilePrefix.Length).SequenceEqual(s_saveFilePrefix))
					throw new InvalidDataException("unknown file header");
				_json = reader.ReadString();
				if (string.IsNullOrWhiteSpace(_json) || reader.ReadByte() != c_saveFileEnd)
					throw new InvalidDataException("truncated file");
			}
			JsonUtility.FromJsonOverwrite(_json, probe);
			_version = probe.saveVersion;
			return true;
		}
		catch (Exception e)
		{
			Debug.LogError("Unreadable save file " + _path + ": " + e.Message);
			_json = null;
			return false;
		}
		finally
		{
			DestroyImmediate(probe);
		}
	}

	private static void TryCopy ( string _from, string _to )
	{
		try
		{
			File.Copy(_from, _to, true);
		}
		catch (Exception e)
		{
			Debug.LogError("Couldn't copy " + _from + " to " + _to + ": " + e.Message);
		}
	}

	public static GameDatas Load ( string savePath = null, bool usePersistentPath = true )
	{
		onBeforeLoad?.Invoke();
		GameDatas gameDatas = LoadFromJson(ReadSaveJson(savePath, usePersistentPath));
		onAfterLoad?.Invoke();
		return gameDatas;
	}

	public void Load ()
	{
		onBeforeLoad?.Invoke();
		if (!File.Exists(ResolveSavePath(m_defaultSaveFile)))
		{
			GameDatas gameDatas = ScriptableObject.CreateInstance<GameDatas>();
			gameDatas.name = name;
			OverrideFromJson(this, DatasToJson(gameDatas));
		}
		else
		{
			Override(this, m_defaultSaveFile);
		}
		onAfterLoad?.Invoke();
	}

	public static string DatasToJson ( GameDatas datas )
	{
		if (datas == null)
		{
			return null;
		}
		return JsonUtility.ToJson(datas);
	}

	public static void OverrideFromJson ( GameDatas gameDatasToOverride, string jsonDatas )
	{
		if (jsonDatas != null)
		{
			try
			{
				JsonUtility.FromJsonOverwrite(jsonDatas, gameDatasToOverride);
				Debug.Log("Datas Loaded with override from Json.");
			}
			catch (Exception e)
			{
				Debug.LogError(e.Message);
			}
		}
		else
			Debug.LogWarning("couldn't override datas : Json null");
		gameDatasToOverride.Initialize();
	}

	public static void Override ( GameDatas gameDatasToOverride, string savePath = null, bool usePersistentPath = true )
	{
		OverrideFromJson(gameDatasToOverride, ReadSaveJson(savePath, usePersistentPath));
	}

	[Title("Editor Tools")]
	public static void SetDatasDirty ( GameDatas datas = null )
	{
#if UNITY_EDITOR
		if (datas == null)
			datas = GameDatas.current;
		EditorUtility.SetDirty(datas);
#endif
	}

	#endregion

#if UNITY_EDITOR
	public static string GetEmptyDatas ()
	{
		GameDatas gameDatas = ScriptableObject.CreateInstance<GameDatas>();
		gameDatas.name = "GameDatas";
		string datas = DatasToJson(gameDatas);
		DestroyImmediate(gameDatas);
		return datas;
	}

	public static void Clear ()
	{
		bool prevSave = current.preventSave;
		string savePath = ResolveSavePath(defaultSaveFile);
		if (File.Exists(savePath))
		{
			File.Delete(savePath);
		}

		OverrideFromJson(current, GetEmptyDatas());
		current.preventSave = prevSave;
		EditorUtility.SetDirty(current);
	}
#endif

	public void Initialize ()
	{
		if (playerSaves != null)
			foreach (PlayerSave save in playerSaves)
				save?.RepairAfterLoad();

		Debug.Log("Game Datas Initialized.");
	}

}
