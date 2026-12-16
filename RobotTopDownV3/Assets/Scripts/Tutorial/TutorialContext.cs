using System;
using System.Collections.Generic;
using System.Linq;

public static class TutorialContext
{
	public static GameDatas.PlayerSave Save => GameDatas.current.currentPlayerSave;
	public static TurnManager Turn => TurnManager.Instance;
	public static AUIPanel Panel => UIManager.Instance.currentPanel;
	private static GameManager Game => GameManager.Instance;

	public static bool IsMatchPlayed => Panel is InGamePanel && Game.CurrentMission != null;
	public static bool IsPlanning => IsMatchPlayed && Turn.currentPhase == TurnManager.TurnPhase.Recording;
	public static bool IsResolving => IsMatchPlayed && Turn.currentPhase is TurnManager.TurnPhase.Calculating or TurnManager.TurnPhase.Playing;
	public static bool IsInHub => Panel != null && Panel is not InGamePanel && UIManager.Instance.activePopup == null;
	public static bool IsMatchLaunched => LoadingManager.Instance.IsLoading || IsMatchPlayed;

	public static IEnumerable<Entity> Squad => AliveOf(Game.PlayerID);
	public static IEnumerable<Entity> Enemies => AliveOf(1 - Game.PlayerID);

	private static IEnumerable<Entity> AliveOf ( int _playerID )
	{
		return Game.PlayersEntityAnchor[_playerID].Entities.Where(entity => entity != null && !entity.Equipment.IsDead);
	}

	public static bool IsMission ( MissionDataEnumID _mission )
	{
		return IsMatchPlayed && Game.CurrentMission.enumID == _mission;
	}

	public static bool IsMissionType ( MissionData.MissionType _type )
	{
		return IsMatchPlayed && Game.CurrentMission.type == _type;
	}

	public static bool IsTutorialDay ( int _day )
	{
		return IsInHub && Save.IsTutorialPhase && Save.dayCount == _day;
	}

	private static IEnumerable<TurnManager.RecordedAction> OrdersOf ( Entity _entity )
	{
		return Turn.RecordedActions.TryGetValue(_entity.ID, out Queue<TurnManager.RecordedAction> queue) && queue != null ? queue : Enumerable.Empty<TurnManager.RecordedAction>();
	}

	public static bool HasPlanned ( Func<TurnManager.RecordedAction, bool> _predicate )
	{
		return IsPlanning && Squad.Any(entity => OrdersOf(entity).Any(_predicate));
	}

	public static bool HasPlanned ( params EntityActionData.ActionType[] _types )
	{
		return HasPlanned(order => Array.IndexOf(_types, order.action.Data.type) >= 0 && order.action.Data.codeType != EntityActionData.ActionCodeType.Wait);
	}

	public static bool HasEveryoneAnOrder => IsPlanning && Squad.All(entity => OrdersOf(entity).Any());
	public static bool HasFullQueue => IsPlanning && Squad.Any(entity => Turn.RemainingActionToken.TryGetValue(entity.ID, out int left) && left <= 0);

	public static bool HasState ( Entity.EntityState _state )
	{
		return IsPlanning && Squad.Any(entity => entity.DefaultState == _state || OrdersOf(entity).Any(order => order.entityState == _state));
	}

	private static Tile DestinationOf ( Entity _entity )
	{
		return GridManager.Instance.Tiles[Turn.GetLastRegisteredPositionOfEntity(_entity.ID)];
	}

	public static bool IsAnyoneHeadingTo ( Func<Tile, bool> _predicate )
	{
		return IsPlanning && Squad.Any(entity => OrdersOf(entity).Any() && _predicate(DestinationOf(entity)));
	}

	public static bool IsSheltered ( Tile _tile )
	{
		return _tile.Neighbors.Any(neighbor => neighbor != null && neighbor.GroundType is TileGroundType.Wall or TileGroundType.Cover);
	}

	public static bool IsAnyEnemyDetected => Enemies.Any(enemy => GridManager.Instance.IsDetectedBy(Game.PlayerID, enemy));

	public static bool IsAnyEnemySeenByRadarOnly => Enemies.Any(enemy => GridManager.Instance.TryGetDetectionOf(Game.PlayerID, enemy, out NeuronalMembraneEquipmentData.VisionTypes vision)
		&& vision == NeuronalMembraneEquipmentData.VisionTypes.Radar);

	public static bool IsAnyoneUnderEnemyStatus => Squad.Any(entity => entity.Status.Any(status => entity.GetStatusSource(status) is { } source && !source.IsAlliedTo(Game.PlayerID)));

	public static bool IsAnyAbilityCharged => Squad.Any(entity => entity.SpecialAbility is { Charges: > 0 });

	public static bool IsAimingBlind => IsPlanning && Turn.CurrentActionSelected is AttackAction attack && attack.Data.NeedsDetectedTarget && !IsAnyEnemyDetected;

	public static bool IsFitted ( string _componentName )
	{
		return Save.allBuiltUnits.Any(unit => HasComponent(unit, _componentName));
	}

	public static bool IsInWorkshopOf ( Func<EntitySavedData, bool> _predicate )
	{
		return Panel is EntityConfigPanel { CurrentUnit: not null } workshop && _predicate(workshop.CurrentUnit);
	}

	public static bool HasComponent ( EntitySavedData _unit, string _componentName )
	{
		return _unit.GetAllEquipments().Any(component => component.dataID == _componentName);
	}

	public static bool IsOwned ( string _componentName )
	{
		return IsFitted(_componentName) || Save.equipmentInventory.Any(component => component.dataID == _componentName);
	}
}
