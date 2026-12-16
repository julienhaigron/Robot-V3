using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.InputSystem;
using static TutorialContext;
using ActionType = EntityActionData.ActionType;
using State = Entity.EntityState;

public static class TutorialLessons
{
	private const string ThermalMembrane = "NeurInt_Start_Thermic";
	private const string RadarMembrane = "NeurInt_Start_Radar";
	private const string LightArmour = "Arm_Start_Blud";
	private const string BrokenOccultor = "Occ_Broken";
	private static readonly string[] s_wayBack = { "topCanvasReturnBtn" };
	private static readonly string[] s_squadPortraits = { "squadPortraits" };
	private static readonly string[] s_station = { "stationSlots", "stationList" };

	public static List<TutorialLesson> Build ( TutorialWatch _watch ) => new()
	{
		new TutorialLesson("orders", () => IsMission(MissionDataEnumID.Day0Tuto)).About(LocalizationKey.compendium_rule_rounds)
			.Say(TutorialSpeaker.Ida, "welcome").Say(TutorialSpeaker.Vox, "opening")
			.Then("camera", _watch.HasCameraMoved, goal => goal.With(GetCameraKeys).OnBoard())
			.Then("select", () => PlayerController.Instance.SelectedEntity != null, goal => goal.Frame(s_squadPortraits))
			.Then("walk", () => HasPlanned(ActionType.Movement), goal => goal.Frame(() => GetActionButtons(ActionType.Movement)).OnBoard())
			.Then("queue", () => HasFullQueue, goal => goal.With(() => new object[] { Rules.actionTokenPerRound }).Frame("actionQueue").OrAcknowledged())
			.Then("everyone", () => HasEveryoneAnOrder, goal => goal.Frame(s_squadPortraits).OnBoard())
			.Then("launch", () => IsResolving, goal => goal.Frame("endPhaseBtn")),

		new TutorialLesson("fight", () => IsMission(MissionDataEnumID.Day0Tuto)).About(LocalizationKey.compendium_rule_hit)
			.Then("attack", () => HasPlanned(ActionType.DistanceAttack, ActionType.MeleeAttack), goal => goal.Frame(() => GetActionButtons(ActionType.DistanceAttack, ActionType.MeleeAttack)).OnBoard())
			.Then("flank", () => _watch.didFlank, goal => goal.With(GetFlankBonuses).OnBoard().GivenUpAfter(3))
			.Then("log", () => _watch.didReadLog, goal => goal.Frame("logs").GivenUpAfter(2))
			.Then("finish", () => false, goal => goal.OnBoard()),

		new TutorialLesson("report", () => UIManager.Instance.activePopup is ReturnToHubPopup && Save.IsTutorialPhase && Save.dayCount == 0)
			.Then("close", () => false),

		new TutorialLesson("hangar", () => IsTutorialDay(0))
			.Say(TutorialSpeaker.Ida, "welcome")
			.Then("open", () => Panel is HangarPanel, goal => goal.Frame("hangarBtn"))
			.Then("squad", () => Save.squadUnitsIndex.Count >= 3, goal => goal.Frame(() => GetWay("hangarBtn", "squadUnit2Select")))
			.Then("match", () => IsMatchLaunched, goal => goal.Frame(GetWayToMatch)),

		new TutorialLesson("arena", () => IsMission(MissionDataEnumID.Day1Tuto)).About(LocalizationKey.compendium_rule_interception)
			.Say(TutorialSpeaker.Vox, "opening")
			.Then("shelter", () => IsAnyoneHeadingTo(IsSheltered), goal => goal.With(() => new object[] { Percent(Rules.coverBonusPerGroundType[TileGroundType.Cover]) }).OnBoard().GivenUpAfter(2))
			.Then("facing", () => HasPlanned(order => order.freeAction is RotateEntityAction { isFacingOrder: true }), goal => goal.OnBoard().GivenUpAfter(2))
			.Then("push", () => HasPlanned(order => order.type == EntityActionEnumID.Push_Plasma), goal => goal.OnBoard().GivenUpAfter(3))
			.Then("win", () => false, goal => goal.OnBoard()),

		new TutorialLesson("membranes", () => IsTutorialDay(1)).About(LocalizationKey.compendium_rule_detection)
			.Then("open", () => Panel is EntityConfigPanel, goal => goal.Frame(() => GetWay("hangarBtn", "squadUnit0")))
			.Then("thermal", () => IsFitted(ThermalMembrane), goal => goal.Frame(() => GetWay("hangarBtn", "squadUnit0", "inventory", "neuronalMembraneSlot")))
			.Then("radar", () => IsFitted(RadarMembrane), goal => goal.Frame(() => IsInWorkshopOf(unit => HasComponent(unit, ThermalMembrane)) ? s_wayBack : GetWay("hangarBtn", "squadUnit2", "inventory", "neuronalMembraneSlot")))
			.Then("match", () => IsMatchLaunched, goal => goal.Frame(GetWayToMatch)),

		new TutorialLesson("dark", () => IsMission(MissionDataEnumID.Day2Tuto)).About(LocalizationKey.compendium_rule_stealth)
			.Say(TutorialSpeaker.Vox, "opening")
			.Then("layers", () => FogOfWarRenderer.Instance.AreVisionLayersShown, goal => goal.Frame("visionLayersBtn"))
			.Then("aggression", () => HasState(State.Patroling), goal => goal.Frame(() => OfSelected("stateButtons")).GivenUpAfter(2))
			.Then("detect", () => IsAnyEnemyDetected, goal => goal.OnBoard())
			.Then("win", () => false, goal => goal.OnBoard()),

		new TutorialLesson("recycling", () => IsTutorialDay(2))
			.Then("open", () => Panel is RecyclePanel, goal => goal.Frame(() => GetWay("recycleBtn")))
			.Then("broken", () => !IsOwned(BrokenOccultor), goal => goal.Frame(() => GetWay("recycleBtn")))
			.Then("armour", () => IsFitted(LightArmour), goal => goal.Frame(() => GetWay("hangarBtn", "squadUnit0", "inventory", "frameSlot")))
			.Then("match", () => IsMatchLaunched, goal => goal.Frame(GetWayToMatch)),

		new TutorialLesson("visitor", () => IsMission(MissionDataEnumID.Day3Tuto)).About(LocalizationKey.compendium_rule_statuses)
			.Say(TutorialSpeaker.Vox, "opening").Say(TutorialSpeaker.Zenith, "threat")
			.Then("flee", () => HasState(State.Fleeing), goal => goal.Frame(() => OfSelected("stateButtons")).GivenUpAfter(1))
			.Then("hold", () => false, goal => goal.With(() => new object[] { GameManager.Instance.CurrentMission.roundLimit }).OnBoard()),

		new TutorialLesson("repair", () => IsTutorialDay(3))
			.Then("open", () => Panel is RepairStationPanel, goal => goal.Frame(() => GetWay("repareBtn")))
			.Then("units", () => Save.allBuiltUnits.All(unit => unit.IsUnitValid()), goal => goal.Frame(() => GetWay("repareBtn")))
			.Then("build", () => Save.allBuiltUnits.Count >= 4, goal => goal.Frame(GetWayToCreation))
			.Then("squad", () => Save.squadUnitsIndex.Count >= 4, goal => goal.Frame(() => GetWay("hangarBtn", "squadUnits")))
			.Then("match", () => IsMatchLaunched, goal => goal.Frame(GetWayToMatch)),

		new TutorialLesson("zone", () => IsMission(MissionDataEnumID.Day4Tuto)).About(LocalizationKey.compendium_rule_goals)
			.Say(TutorialSpeaker.Vox, "opening")
			.Then("enter", () => IsAnyoneHeadingTo(tile => tile.GroundType == TileGroundType.Zone), goal => goal.With(() => new object[] { Rules.zonePointsToWin }).OnBoard())
			.Then("ability", () => HasPlanned(order => order.freeAction is SpecialAbilityAction), goal => goal.Frame(() => PlayerController.Instance.SelectedEntity is { SpecialAbility: not null } ? new[] { "modActionBtns" } : s_squadPortraits).OnBoard().GivenUpAfter(4))
			.Then("win", () => false, goal => goal.OnBoard()),

		new TutorialLesson("league", () => IsInHub && Save.hasTutorials && Save.cycleCount == 0 && Save.dayCount == Rules.rankingFirstDay)
			.Then("ladder", () => Panel is ClassementPanel, goal => goal.Frame(() => GetWay("missionSection")))
			.Then("challenge", () => false, goal => goal.OrAcknowledged())
			.Then("shop", () => Panel is ShopPanel, goal => goal.Frame(() => GetWay("shopPaladinBtn")))
			.Then("free", () => IsMatchLaunched, goal => goal.OrAcknowledged()),
	};

	private static GameConfig.GameSettings Rules => GameConfig.current.game;

	private static string Percent ( float _ratio )
	{
		return _ratio.ToPercentText();
	}

	private static object[] GetFlankBonuses ()
	{
		return new[] { Tile.TileDirectionType.ForwardSide, Tile.TileDirectionType.BackSide, Tile.TileDirectionType.Back }.Select(side => (object)Percent(Rules.entityFlankRatio[side])).ToArray();
	}

	private static string[] GetActionButtons ( params ActionType[] _types )
	{
		return OfSelected(((InGamePanel)Panel).EntityActionList.GetHighlightZoneIDsOfType(_types));
	}

	private static string[] OfSelected ( params string[] _zones )
	{
		return PlayerController.Instance.SelectedEntity == null ? s_squadPortraits : _zones;
	}

	private static string[] GetWay ( string _building, string _inHangar = null, params string[] _inWorkshop )
	{
		return Panel switch
		{
			SoloHubPanel => new[] { _building },
			HangarPanel when _inHangar != null => new[] { _inHangar },
			EntityConfigPanel when _inWorkshop.Length > 0 => _inWorkshop,
			RecyclePanel when _building == "recycleBtn" => s_station,
			RepairStationPanel when _building == "repareBtn" => s_station,
			_ => s_wayBack
		};
	}

	private static string[] GetWayToCreation ()
	{
		if (Panel is EntityConfigPanel { IsNewUnit: false })
			return s_wayBack;

		return IsInWorkshopOf(unit => unit.IsUnitValid()) ? new[] { "confirmUnitBtn" }
			: GetWay("hangarBtn", "createUnitBtn", "inventory", "frameSlot", "brainSlot", "neuronalMembraneSlot", "reactorSlot");
	}

	private static string[] GetWayToMatch ()
	{
		return Panel switch
		{
			SoloHubPanel => new[] { "missionSection" },
			AMatchSetupPanel => new[] { "startMissionBtn" },
			_ => s_wayBack
		};
	}

	private static object[] GetCameraKeys ()
	{
		return new object[] { GetKeys("Move", "up", "left", "down", "right"), GetKeys("RotateCameraCCW") + " / " + GetKeys("RotateCameraCW") };
	}

	private static string GetKeys ( string _action, params string[] _parts )
	{
		InputAction action = PlayerController.Instance.InputActions.FindAction(_action);
		if (_parts.Length == 0)
			return action.GetBindingDisplayString(0);

		return string.Join(" ", _parts.Select(part => action.bindings.IndexOf(binding => string.Equals(binding.name, part, StringComparison.OrdinalIgnoreCase)))
			.Where(index => index >= 0).Select(index => action.GetBindingDisplayString(index)));
	}
}
