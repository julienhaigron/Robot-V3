using System.Collections.Generic;
using System.Linq;
using static TutorialContext;
using MissionType = MissionData.MissionType;

public static class TutorialTips
{
	public static List<TutorialTip> Build ( TutorialWatch _watch ) => new()
	{
		GoalTip(MissionType.DefenseDeZone),
		GoalTip(MissionType.ControleDePoint),
		GoalTip(MissionType.Construction),
		GoalTip(MissionType.Sabotage),
		GoalTip(MissionType.Assassinat),
		MatchTip("destroyed", () => _watch.didLoseUnit),
		MatchTip("status", () => IsAnyoneUnderEnemyStatus, LocalizationKey.compendium_rule_statuses),
		MatchTip("friendly_fire", () => _watch.didHitAlly, LocalizationKey.compendium_rule_area),
		MatchTip("reactor", () => IsAnyAbilityCharged, LocalizationKey.compendium_rule_reactors),
		MatchTip("undetected", () => IsAimingBlind, LocalizationKey.compendium_rule_detection),
		MatchTip("radar", () => IsAnyEnemySeenByRadarOnly, LocalizationKey.compendium_rule_detection, () => Rules.radarShotPenalty),
		MatchTip("interception", () => _watch.didIntercept, LocalizationKey.compendium_rule_interception),
		MatchTip("cover", () => _watch.didMeetCover, LocalizationKey.compendium_rule_hit, () => Rules.coverBonusPerGroundType.Values.Max()),
		MatchTip("flank", () => _watch.didMissFromFront, LocalizationKey.compendium_rule_hit),

		HubTip("unfit", () => Save.GetSquadEntitiesData().Any(unit => !unit.IsUnitValid())),
		HubTip("energy", () => !Save.IsSquadEnergyValid),
		HubTip("event", () => Save.dayEvent.IsActive),
		HubTip("challenger", () => Save.CanChallenge && Save.Ladder.Opponent.IsChallenger),
		HubTip("blueprint", () => Save.ownedBlueprints.Count > 0),
		HubTip("inventory", () => Save.IsInventoryFull),
	};

	private static GameConfig.GameSettings Rules => GameConfig.current.game;

	private static TutorialTip MatchTip ( string _id, System.Func<bool> _isTriggered, LocalizationKey? _rule = null, System.Func<float> _getRatio = null )
	{
		return new TutorialTip(_id, () => IsPlanning && _isTriggered(), _rule, null, _getRatio);
	}

	private static TutorialTip HubTip ( string _id, System.Func<bool> _isTriggered )
	{
		return new TutorialTip(_id, () => IsInHub && _isTriggered(), null);
	}

	private static TutorialTip GoalTip ( MissionType _type )
	{
		return new TutorialTip("goal_" + _type, () => IsPlanning && IsMissionType(_type), LocalizationKey.compendium_rule_goals, _type);
	}
}
