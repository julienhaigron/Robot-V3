using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

[InitializeOnLoad]
public static class ZzBalanceRunner
{
	private const string c_folder = "Temp/BalanceRunner";
	private const string c_job = c_folder + "/job.json";
	private const string c_stop = c_folder + "/stop";
	private const string c_results = c_folder + "/results.jsonl";
	private const string c_status = c_folder + "/status.txt";
	private const BindingFlags c_private = BindingFlags.Instance | BindingFlags.NonPublic;

	[Serializable]
	public class Job
	{
		public float timeScale = 8f;
		public int roundCap = 26;
		public int zonePoints;
		public bool killOnAbility;
		public List<MatchDef> matches = new();
	}

	[Serializable]
	public class MatchDef
	{
		public string id;
		public string group;
		public string type;
		public string map;
		public string strategy;
		public string opponent;
		public int division;
		public float strength;
		public bool flow;
		public string[] mine;
		public string[] gear;
		public string[] theirs;
	}

	[Serializable]
	public class UnitResult
	{
		public int id;
		public int owner;
		public string name;
		public int energy;
		public int maxHp;
		public int hp;
		public bool dead;
		public int deathTick = -1;
		public int dealt;
		public int droneDealt;
		public int friendly;
		public int taken;
		public int absorbed;
		public int healed;
		public int hits;
		public int kills;
		public int firstHitTick = -1;
		public string ability = "";
		public int abilityUses;
		public List<string> actions = new();
		[NonSerialized] public Dictionary<string, int> launches = new();
		[NonSerialized] public AEntityAction lastAction;
		[NonSerialized] public bool wasActive;
	}

	[Serializable]
	public class MatchResult
	{
		public string id;
		public string group;
		public string opponent;
		public int division;
		public float strength;
		public string type;
		public string map;
		public string strategy;
		public string result;
		public string reason;
		public int rounds;
		public int ticks;
		public float seconds;
		public float playSeconds;
		public float longestTick;
		public int alive0;
		public int alive1;
		public int energy0;
		public int energy1;
		public int units0;
		public int units1;
		public int points0;
		public int points1;
		public int firstDamageTick = -1;
		public int lastDamageTick = -1;
		public int unattributed;
		public int rolls;
		public int rollHits;
		public float rollChance;
		public int rollsAtZero;
		public int rollsAtOne;
		public int notDetected;
		public long memoryMb;
		public string note = "";
		public List<UnitResult> units = new();
		public List<string> errors = new();
	}

	private static readonly Stack<IEnumerator> s_stack = new();
	private static bool s_isRunning;
	private static MatchResult s_result;
	private static readonly Dictionary<int, UnitResult> s_units = new();
	private static readonly HashSet<string> s_seenCards = new();
	private static readonly Dictionary<string, int> s_errors = new();
	private static TeamBrain s_brain;
	private static UnitPreset[] s_presets;
	private static StringBuilder s_lines;
	private static string s_notDetectedLabel;
	private static float s_tickStart = -1f;
	private static int s_originalZonePoints = -1;
	private static bool s_didKill;
	private static Dictionary<string, string> s_actionByName;

	static ZzBalanceRunner ()
	{
		EditorApplication.update += Update;
	}

	private static void Update ()
	{
		if (!EditorApplication.isPlaying)
		{
			if (s_isRunning)
				Unsubscribe();
			s_stack.Clear();
			s_isRunning = false;
			if (s_originalZonePoints >= 0)
				GameConfig.current.game.zonePointsToWin = s_originalZonePoints;
			s_originalZonePoints = -1;
			return;
		}

		if (!s_isRunning)
		{
			if (!File.Exists(c_job))
				return;
			s_isRunning = true;
			s_stack.Clear();
			s_stack.Push(RunAll());
		}

		if (s_stack.Count == 0)
			return;

		try
		{
			IEnumerator top = s_stack.Peek();
			if (!top.MoveNext())
				s_stack.Pop();
			else if (top.Current is IEnumerator nested)
				s_stack.Push(nested);
		}
		catch (Exception exception)
		{
			Debug.LogException(exception);
			Status("crashed: " + exception);
			Unsubscribe();
			s_stack.Clear();
		}
	}

	private static void Status ( string _text )
	{
		File.WriteAllText(c_status, DateTime.Now.ToString("HH:mm:ss") + " " + _text);
	}

	private static IEnumerator RunAll ()
	{
		Job job = JsonUtility.FromJson<Job>(File.ReadAllText(c_job));
		HashSet<string> done = new();
		if (File.Exists(c_results))
			foreach (string line in File.ReadAllLines(c_results))
				if (line.StartsWith("{"))
					done.Add(JsonUtility.FromJson<MatchResult>(line).id);

		Status("waiting for the menu");
		while (Object.FindFirstObjectByType<StartMenuPanel>() == null)
			yield return null;
		for (int i = 0; i < 60; i++)
			yield return null;

		GameDatas.current.preventSave = true;
		if (job.zonePoints > 0)
		{
			s_originalZonePoints = GameConfig.current.game.zonePointsToWin;
			GameConfig.current.game.zonePointsToWin = job.zonePoints;
		}
		PrepareSave();
		s_presets = AssetDatabase.FindAssets("t:UnitPreset").Select(AssetDatabase.GUIDToAssetPath).Select(AssetDatabase.LoadAssetAtPath<UnitPreset>).Where(preset => preset != null).ToArray();
		s_seenCards.Clear();
		GameManager.Instance.LoadSaveAndGoToHub(0);
		yield return WaitHub();

		int index = 0;
		foreach (MatchDef def in job.matches)
		{
			index++;
			if (done.Contains(def.id))
				continue;
			if (File.Exists(c_stop))
			{
				Status("stopped before " + def.id);
				yield break;
			}

			Status("match " + index + "/" + job.matches.Count + " " + def.id);
			yield return RunMatch(def, job);
		}

		Status("done");
	}

	private static void PrepareSave ()
	{
		GameDatas datas = GameDatas.current;
		if (datas.playerSaves.Count == 0)
			datas.CreateSave("Banc");
		datas.game.lastPlayerSaveSelectedID = 0;
		GameDatas.PlayerSave save = datas.playerSaves[0];
		save.cycleCount = 1;
		save.dayCount = 1;
		save.didStartTuto = true;
		save.hasTutorials = false;
		save.dayData.dayMatches.Clear();
		save.equipmentInventory.Clear();
	}

	private static IEnumerator WaitHub ()
	{
		double start = EditorApplication.timeSinceStartup;
		while (true)
		{
			SoloHubPanel panel = Object.FindFirstObjectByType<SoloHubPanel>();
			if (panel != null && panel.gameObject.activeInHierarchy && UIManager.Instance.currentPanel == panel)
				break;
			if (EditorApplication.timeSinceStartup - start > 120d)
				throw new Exception("the hub never came back");
			yield return null;
		}

		for (int i = 0; i < 20; i++)
			yield return null;
		foreach (ReturnToHubPopup popup in Object.FindObjectsByType<ReturnToHubPopup>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
			popup.Close();
		CloseDialogues();
		for (int i = 0; i < 20; i++)
			yield return null;
	}

	private static void CloseDialogues ()
	{
		MethodInfo end = typeof(DialogueManager).GetMethod("EndDialogue", c_private);
		for (int i = 0; i < 20 && DialogueManager.Instance.IsPlaying; i++)
			end.Invoke(DialogueManager.Instance, null);
	}

	private static UnitPreset Preset ( string _name )
	{
		return s_presets.First(preset => preset.name == _name);
	}

	private static void Fit ( EntitySavedData _unit, string _components )
	{
		foreach (string id in _components.Split(',').Where(id => id != ""))
		{
			GameDatas.PlayerSave.Component component = new() { ID = id + GameDatas.current.currentPlayerSave.equipmentCounter++, dataID = id };
			switch (component.GetData<EntityEquipmentData>().GetEquipmentType())
			{
				case EntityEquipmentData.EquipmentType.Frame: _unit.frame = component; break;
				case EntityEquipmentData.EquipmentType.Brain: _unit.brain = component; break;
				case EntityEquipmentData.EquipmentType.Reactor: _unit.reactor = component; break;
				case EntityEquipmentData.EquipmentType.NeuronalMembrane: _unit.neuronalMembrane = component; break;
				case EntityEquipmentData.EquipmentType.Chipset: _unit.chipsets = new[] { component }; break;
				case EntityEquipmentData.EquipmentType.Armor:
				case EntityEquipmentData.EquipmentType.Occultor: _unit.auxiliar = _unit.auxiliar.Append(component).ToArray(); break;
				default: _unit.arms = new[] { component }; break;
			}
		}

		_unit.currentHp = _unit.GetMaxHealth();
	}

	private static MissionData BuildMission ( MatchDef _def )
	{
		if (string.IsNullOrEmpty(_def.opponent))
		{
			GameDatas.ProceduralMatchData match = new()
			{
				type = (MissionData.MissionType)Enum.Parse(typeof(MissionData.MissionType), _def.type),
				strategy = (MatchStrategy)Enum.Parse(typeof(MatchStrategy), _def.strategy),
				phase = PlaythroughPhase.Late,
				mapName = _def.map,
				enemyPresetNames = _def.theirs.ToList()
			};
			match.SetRewards(new MissionData.RewardSet());
			MissionData custom = match.GetMissionData();
			custom.enemies = _def.theirs.Select(Preset).ToArray();
			return custom;
		}

		GameDatas.PlayerSave save = GameDatas.current.currentPlayerSave;
		GameConfig.DivisionRules rules = DivisionLadder.GetRules(_def.division);
		string[] parts = _def.opponent.Split(':');
		GameDatas.ProceduralMatchData generated;
		switch (parts[0])
		{
			case "scripted":
				return GameAssets.current.game.missions[(MissionDataEnumID)Enum.Parse(typeof(MissionDataEnumID), parts[1])];
			case "rival":
				EntityEquipmentData.EntityFaction[] factions = GameDatas.PlayerSave.DayData.ShopFactions;
				generated = ProceduralMatchGenerator.GenerateRivalMatch(rules, Mathf.RoundToInt(Mathf.Lerp(rules.rivalUnits.x, rules.rivalUnits.y, _def.strength))
					, Mathf.RoundToInt(Mathf.Lerp(rules.rivalEnergy.x, rules.rivalEnergy.y, _def.strength)), factions[UnityEngine.Random.Range(0, factions.Length)]);
				break;
			case "challenger":
				generated = ProceduralMatchGenerator.GenerateChallengerMatch(ProceduralMatchGenerator.FindChallenger(parts[1]), rules);
				break;
			default:
				foreach (ChallengerData challenger in GameAssets.current.game.challengers)
					if (!save.beatenChallengers.Contains(challenger.id))
						save.beatenChallengers.Add(challenger.id);
				generated = ProceduralMatchGenerator.GenerateZenithMatch(rules.descentRungs[int.Parse(parts[1])], rules, save);
				break;
		}

		MissionData mission = generated.GetMissionData();
		mission.preMissionDialogue = null;
		return mission;
	}

	private static IEnumerator RunMatch ( MatchDef _def, Job _job )
	{
		double started = EditorApplication.timeSinceStartup;
		GameDatas.PlayerSave save = GameDatas.current.currentPlayerSave;
		save.allBuiltUnits.Clear();
		save.squadUnitsIndex.Clear();
		for (int i = 0; i < _def.mine.Length; i++)
		{
			EntitySavedData unit = Preset(_def.mine[i]).GetSavedData();
			if (_def.gear != null && i < _def.gear.Length)
				Fit(unit, _def.gear[i]);
			save.squadUnitsIndex.Add(save.AddNewUnit(unit, false).index);
		}

		MissionData mission = BuildMission(_def);
		mission.TryGetTeamStrategy(out MatchStrategy strategy);
		s_result = new MatchResult { id = _def.id, group = _def.group, opponent = _def.opponent ?? "", division = _def.division, strength = _def.strength, type = mission.type.ToString(), map = mission.map.name, strategy = strategy.ToString() };
		s_units.Clear();
		s_errors.Clear();
		s_lines = new StringBuilder();
		s_brain = null;
		Application.logMessageReceived += OnLog;

		GameManager.Instance.SetupLevel(mission);
		double wait = EditorApplication.timeSinceStartup;
		FieldInfo startButton = typeof(MatchBriefing).GetField("m_startButton", c_private);
		while (true)
		{
			BaseButton button = (BaseButton)startButton.GetValue(UIManager.Instance.MatchBriefing);
			if (button != null && button.gameObject.activeInHierarchy && button.transform.localScale.x > .5f)
				break;
			if (EditorApplication.timeSinceStartup - wait > 120d)
				throw new Exception("no briefing for " + _def.id);
			yield return null;
		}

		for (int i = 0; i < 5; i++)
			yield return null;
		typeof(MatchBriefing).GetMethod("OnClickStart", c_private).Invoke(UIManager.Instance.MatchBriefing, null);
		wait = EditorApplication.timeSinceStartup;
		while (TurnManager.Instance == null || TurnManager.Instance.currentPhase != TurnManager.TurnPhase.Recording)
		{
			if (EditorApplication.timeSinceStartup - wait > 120d)
				throw new Exception("no input phase for " + _def.id);
			yield return null;
		}

		foreach (Camera camera in Camera.allCameras)
			camera.cullingMask = 0;
		Subscribe();
		foreach (Entity entity in AllEntities())
			Track(entity);
		s_didKill = !_job.killOnAbility;
		foreach (Entity entity in AllEntities().ToList())
		{
			Entity carrier = entity;
			carrier.onStatusAdded += status => KillDuringTickStart(carrier);
		}
		s_result.units0 = s_units.Values.Count(unit => unit.owner == 0);
		s_result.units1 = s_units.Values.Count(unit => unit.owner == 1);
		s_result.energy0 = s_units.Values.Where(unit => unit.owner == 0).Sum(unit => unit.energy);
		s_result.energy1 = s_units.Values.Where(unit => unit.owner == 1).Sum(unit => unit.energy);

		TurnManager manager = TurnManager.Instance;
		string forced = null;
		while (true)
		{
			wait = EditorApplication.timeSinceStartup;
			while (manager.currentPhase != TurnManager.TurnPhase.Recording && manager.currentPhase != TurnManager.TurnPhase.Off)
			{
				if (EditorApplication.timeSinceStartup - wait > 120d)
				{
					forced = "stuck";
					s_result.note = "round " + manager.RoundCount + " tick " + TurnManager.currentTick + " phase " + manager.currentPhase + " " + DescribeActions(manager);
					break;
				}
				yield return null;
			}

			if (forced != null || manager.currentPhase == TurnManager.TurnPhase.Off)
				break;
			if (manager.RoundCount >= _job.roundCap)
			{
				forced = "cap";
				break;
			}

			for (int i = 0; i < 3; i++)
				yield return null;
			Time.timeScale = _job.timeScale;
			s_result.rounds = manager.RoundCount + 1;
			PlanPlayerSide(manager);
			TurnManager.onEndInputPhase?.Invoke();
			manager.EndInputPhase();
			float playStart = Time.time;
			yield return null;
			while (manager.currentPhase == TurnManager.TurnPhase.Playing && EditorApplication.timeSinceStartup - wait < 115d)
				yield return null;
			s_result.playSeconds += Time.time - playStart;
			s_tickStart = -1f;
		}

		Time.timeScale = 1f;
		for (int i = 0; i < 10; i++)
			yield return null;
		EndLevelPopup popup = Object.FindFirstObjectByType<EndLevelPopup>();
		s_result.result = forced ?? (popup == null ? "unknown" : typeof(EndLevelPopup).GetField("m_gameResult", c_private).GetValue(popup).ToString());
		Close(started);
		if (forced != null)
		{
			manager.EndLevel(EndLevelPopup.GameResult.Draw);
			for (int i = 0; i < 10; i++)
				yield return null;
			popup = Object.FindFirstObjectByType<EndLevelPopup>();
		}

		for (int i = 0; i < 60; i++)
			yield return null;
		if (_def.flow && popup != null)
			typeof(EndLevelPopup).GetMethod("OnClickContinue", c_private).Invoke(popup, null);
		else
		{
			UIManager.Instance.ClosePopup<EndLevelPopup>();
			for (int i = 0; i < 5; i++)
				yield return null;
			GameManager.Instance.GoBackToHub();
		}

		yield return WaitHub();
		Application.logMessageReceived -= OnLog;
		s_result.errors = s_errors.Select(pair => pair.Value + "x " + pair.Key).ToList();
		s_result.memoryMb = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / (1024 * 1024);
		File.AppendAllText(c_results, JsonUtility.ToJson(s_result) + "\n");
	}

	private static void Close ( double _started )
	{
		Unsubscribe();
		s_result.seconds = (float)(EditorApplication.timeSinceStartup - _started);
		s_result.ticks = TurnManager.Instance.CurrentAbsoluteTick;
		foreach (Entity entity in AllEntities())
		{
			if (!s_units.TryGetValue(entity.ID, out UnitResult unit))
				continue;
			unit.hp = entity.Equipment.CurrentHealth;
			unit.dead = entity.Equipment.IsDead;
		}

		foreach (UnitResult unit in s_units.Values)
		{
			unit.actions = unit.launches.OrderByDescending(pair => pair.Value).Select(pair => pair.Key + ":" + pair.Value).ToList();
			s_result.units.Add(unit);
		}

		s_result.alive0 = s_units.Values.Count(unit => unit.owner == 0 && !unit.dead);
		s_result.alive1 = s_units.Values.Count(unit => unit.owner == 1 && !unit.dead);
		s_result.points0 = GameManager.Instance.GetPlayerPoints(0);
		s_result.points1 = GameManager.Instance.GetPlayerPoints(1);
		s_result.reason = s_result.alive0 == 0 || s_result.alive1 == 0 ? "elimination" : s_result.result is "cap" or "stuck" ? "none" : "objective";
		File.WriteAllText(c_folder + "/" + s_result.id + ".txt", s_lines.ToString());
	}

	private static void KillDuringTickStart ( Entity _carrier )
	{
		TurnManager manager = TurnManager.Instance;
		if (s_didKill || manager.currentPhase != TurnManager.TurnPhase.Calculating || _carrier.SpecialAbility == null || !_carrier.SpecialAbility.IsActiveAt(manager.AbsoluteTick(TurnManager.currentTick)))
			return;

		Entity victim = AllEntities().FirstOrDefault(entity => entity != _carrier && !entity.Equipment.IsDead && manager.ActionsToPlay.ContainsKey(entity.ID));
		if (victim == null)
			return;

		s_didKill = true;
		s_result.note += "killed " + victim.Data.name + " while tick " + TurnManager.currentTick + " of round " + manager.RoundCount + " was starting; ";
		victim.Equipment.InstantDeath();
	}

	private static IEnumerable<Entity> AllEntities ()
	{
		foreach (EntityAnchor anchor in GameManager.Instance.PlayersEntityAnchor)
			foreach (Entity entity in anchor.Entities)
				if (entity != null)
					yield return entity;
	}

	private static void Subscribe ()
	{
		TurnManager.onNewRoundStart += OnTick;
	}

	private static void Unsubscribe ()
	{
		TurnManager.onNewRoundStart -= OnTick;
	}

	private static void Track ( Entity _entity )
	{
		if (s_units.ContainsKey(_entity.ID) || _entity.IsInvocation || _entity.IsIllusion)
			return;

		UnitResult unit = new()
		{
			id = _entity.ID,
			owner = _entity.OwnerID,
			name = _entity.Data.name,
			energy = _entity.Data.GetTotalEnergyUsed(),
			maxHp = _entity.Equipment.MaxHealth,
			hp = _entity.Equipment.CurrentHealth,
			ability = _entity.SpecialAbility == null ? "" : _entity.SpecialAbility.data.name
		};
		s_units[_entity.ID] = unit;
		_entity.Equipment.onHealthChangeDamage += OnDamage;
		_entity.Equipment.onHeal += amount => unit.healed += amount;
	}

	private static void OnDamage ( EntityEquipmentPlugin.TakeDamageCallback _info )
	{
		if (_info.entityTargeted == null || !s_units.TryGetValue(_info.entityTargeted.ID, out UnitResult target))
			return;

		int tick = TurnManager.Instance.CurrentAbsoluteTick;
		if (s_result.firstDamageTick < 0)
			s_result.firstDamageTick = tick;
		s_result.lastDamageTick = tick;
		target.taken += _info.damage;
		target.absorbed += _info.absorbedDamage + _info.ablatedDamage;
		if (_info.damage > 0)
			target.hits++;
		if (target.firstHitTick < 0)
			target.firstHitTick = tick;
		bool isKill = target.deathTick < 0 && _info.entityTargeted.Equipment.CurrentHealth <= 0;
		if (isKill)
			target.deathTick = tick;

		Entity attacker = _info.entityAttacker;
		bool isDrone = attacker != null && attacker.IsInvocation && attacker.Invoker != null;
		if (isDrone)
			attacker = attacker.Invoker;
		if (attacker == null || !s_units.TryGetValue(attacker.ID, out UnitResult source))
		{
			s_result.unattributed += _info.damage;
			return;
		}

		if (source.owner == target.owner)
		{
			source.friendly += _info.damage;
			return;
		}

		source.dealt += _info.damage;
		if (isDrone)
			source.droneDealt += _info.damage;
		if (isKill)
			source.kills++;
	}

	private static void OnTick ()
	{
		TurnManager manager = TurnManager.Instance;
		if (manager == null || s_result == null)
			return;

		foreach (KeyValuePair<int, Queue<TurnManager.RecordedAction>> queued in manager.RecordedActions)
		{
			Entity owner = GameManager.Instance.GetEntityFromID(queued.Key);
			if (owner == null || owner.IsBotControlled || owner.Equipment.IsDead || owner.SpecialAbility == null || queued.Value == null)
				continue;
			foreach (TurnManager.RecordedAction recorded in queued.Value)
			{
				if (recorded.action.timeAtStart <= TurnManager.currentTick || recorded.action.lifetime != 0)
					continue;
				owner.AI.TryAttachSpecialAbility(recorded);
				break;
			}
		}

		if (s_tickStart >= 0f)
			s_result.longestTick = Mathf.Max(s_result.longestTick, Time.time - s_tickStart);
		s_tickStart = Time.time;

		int tick = manager.AbsoluteTick(TurnManager.currentTick);
		foreach (Entity entity in AllEntities())
		{
			if (entity.Equipment.IsDead)
				continue;
			Track(entity);
			AEntityAction action = manager.GetActionInProgressOf(entity.ID);
			var at = entity.Displacement.Coordinates;
			s_lines.Append("P;").Append(tick).Append(';').Append(entity.ID).Append(';').Append(entity.OwnerID).Append(';').Append(entity.Data.name).Append(';')
				.Append(at.X).Append(';').Append(at.Y).Append(';').Append(at.Z).Append(';')
				.Append(action == null ? "" : action.Data.type.ToString()).Append(';').Append(action == null ? "" : action.Data.name).Append(';')
				.Append(entity.Displacement.TraveledTileCountThisTurn).Append(';').Append(string.Join(",", entity.Status)).Append(';').Append(entity.Equipment.CurrentHealth).Append('\n');

			SpecialAbilityState ability = entity.SpecialAbility;
			if (ability != null)
				s_lines.Append("A;").Append(tick).Append(';').Append(entity.ID).Append(';').Append(entity.OwnerID).Append(';').Append(entity.Data.name).Append(';').Append(ability.data.name).Append(';')
					.Append(ability.data.type.ToString()).Append(';').Append(ability.Points).Append(';').Append(ability.MaxPoints).Append(';').Append(ability.IsActiveAt(tick) ? 1 : 0).Append('\n');

			if (!s_units.TryGetValue(entity.ID, out UnitResult unit))
				continue;
			if (action != null && action != unit.lastAction)
				unit.launches[action.Data.name] = unit.launches.TryGetValue(action.Data.name, out int count) ? count + 1 : 1;
			unit.lastAction = action;
			bool isActive = ability != null && ability.IsActiveAt(tick);
			if (isActive && !unit.wasActive)
				unit.abilityUses++;
			unit.wasActive = isActive;
		}

		ReadCards(tick);
	}

	private static void ReadCards ( int _tick )
	{
		if (LogConsole.Instance == null)
			return;
		if (s_actionByName == null)
		{
			s_notDetectedLabel = LocalizationManager.Instance.Get(LocalizationKey.log_card_not_detected);
			s_actionByName = new();
			foreach (EntityActionData data in GameAssets.current.game.entityActionsData.Values)
				s_actionByName[data.GetLocalizedName()] = data.name + "|" + data.type;
		}

		foreach (var pair in LogConsole.Instance.LogsDetails)
		{
			if (!s_seenCards.Add(pair.Key))
				continue;
			LogCard card = pair.Value.card;
			if (card == null || card.kind != LogCard.Kind.Action)
				continue;
			s_actionByName.TryGetValue(card.title, out string action);
			foreach (LogCard step in card.steps)
			{
				if (step.kind == LogCard.Kind.Note && step.title == s_notDetectedLabel)
					s_result.notDetected++;
				if (step.kind != LogCard.Kind.HitRoll)
					continue;
				bool isHit = step.verdictTone == LogCard.Tone.Up;
				s_result.rolls++;
				s_result.rollChance += step.chance;
				if (isHit)
					s_result.rollHits++;
				if (step.chance <= .001f)
					s_result.rollsAtZero++;
				if (step.chance >= .999f)
					s_result.rollsAtOne++;
				s_lines.Append("R;").Append(_tick).Append(';').Append(action ?? card.title).Append(';').Append(step.actor).Append(';').Append(step.target).Append(';')
					.Append(step.chance.ToString(CultureInfo.InvariantCulture)).Append(";;;;").Append(isHit ? 1 : 0).Append('\n');
			}
		}
	}

	private static EnnemiAIRole RoleOf ( Entity _entity )
	{
		return _entity.Equipment.Weapons.Count > 0 ? EnnemiAIRole.Aggressive : EnnemiAIRole.Support;
	}

	private static void PlanPlayerSide ( TurnManager _manager )
	{
		BotEnnemiPlayer bot = Object.FindFirstObjectByType<BotEnnemiPlayer>();
		GameManager game = GameManager.Instance;
		foreach (Entity entity in game.PlayersEntityAnchor[1].Entities)
			if (!entity.Equipment.IsDead)
				entity.Data.aiRole = RoleOf(entity);

		List<Entity> units = game.PlayersEntityAnchor[0].Entities.Where(entity => entity != null && !entity.Equipment.IsDead).ToList();
		foreach (Entity entity in units)
		{
			entity.Data.aiRole = RoleOf(entity);
			entity.SetDefaultState(Entity.EntityState.Patroling);
			entity.AI.OrderAttacksByExpectedDamage();
		}

		game.CurrentMission.TryGetTeamStrategy(out MatchStrategy strategy);
		if (s_brain == null || _manager.RoundCount <= 1)
			s_brain = s_brain ?? new TeamBrain(0);
		List<Entity> fighters = units.Where(entity => entity.MatchRole == Entity.MatchRoleType.None).ToList();
		Dictionary<Entity, TeamBrain.Order> orders = s_brain.PlanRound(strategy, fighters);
		MethodInfo execute = typeof(BotEnnemiPlayer).GetMethod("ExecuteOrder", c_private);
		foreach (Entity unit in fighters)
		{
			orders.TryGetValue(unit, out TeamBrain.Order order);
			unit.AI.SetBotTactics(strategy, s_brain.FocusTarget);
			execute.Invoke(bot, new object[] { unit, order });
		}

		FieldInfo brainField = typeof(BotEnnemiPlayer).GetField("m_teamBrain", c_private);
		object botBrain = brainField.GetValue(bot);
		brainField.SetValue(bot, s_brain);
		MethodInfo planRole = typeof(BotEnnemiPlayer).GetMethod("PlanMatchRoleRound", c_private);
		foreach (Entity unit in units.Except(fighters))
		{
			unit.AI.SetLeash(null, -1);
			planRole.Invoke(bot, new object[] { unit });
		}
		brainField.SetValue(bot, botBrain);

		foreach (Entity unit in units)
			for (int i = _manager.RemainingActionToken[unit.ID]; i > 0; i--)
				_manager.AddAction(unit.ID, EntityActionEnumID.Wait, Entity.EntityState.Patroling, null);
	}

	private static string DescribeActions ( TurnManager _manager )
	{
		return string.Join(", ", AllEntities().Where(entity => !entity.Equipment.IsDead).Select(entity => (entity, _manager.GetActionInProgressOf(entity.ID)))
			.Where(pair => pair.Item2 != null).Select(pair => pair.entity.Data.name + "=" + pair.Item2.Data.name));
	}

	private static void OnLog ( string _message, string _stack, LogType _type )
	{
		bool isTween = _message.Contains("inside a tween callback");
		if (_type != LogType.Exception && _type != LogType.Error && !isTween)
			return;
		string first = _message.Split('\n')[0];
		string where = _type == LogType.Exception || isTween ? " @ " + (_stack ?? "").Split('\n')[0] : "";
		string key = (first.Length > 220 ? first.Substring(0, 220) : first) + (where.Length > 160 ? where.Substring(0, 160) : where);
		s_errors[key] = s_errors.TryGetValue(key, out int count) ? count + 1 : 1;
	}
}
