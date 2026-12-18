using System;
using System.Collections.Generic;
using UnityEngine;

public class Condition
{
	public enum ConditionType 
	{ 
		Noone, 
		DidNotMoveThisTurn, 
		DidNotAttackThisTurn, 
		IsTargetMarked, 
		NoEnnemy8CellDistance, 
		Ennemy2Cell3Distance, 
		Traveled6Tiles, 
		IsInPreaparation, 
		IsInCooldown, 
		Cells12FromStart,
		DidNotUseThisGame,
		IsDroneDocked,
		IsTargetStunned,
		IsTargetRooted,
		IsTargetBurning,
		IsTargetControlled
	}

	private static readonly Dictionary<ConditionType, EntityStatusEnumID[]> s_targetStatuses = new()
	{
		{ ConditionType.IsTargetMarked, new[] { EntityStatusEnumID.Marked } },
		{ ConditionType.IsTargetStunned, new[] { EntityStatusEnumID.Stun } },
		{ ConditionType.IsTargetRooted, new[] { EntityStatusEnumID.Rooted } },
		{ ConditionType.IsTargetBurning, new[] { EntityStatusEnumID.Burn1 } },
		{ ConditionType.IsTargetControlled, new[] { EntityStatusEnumID.Stun, EntityStatusEnumID.Rooted } }
	};

	public static IEnumerable<ConditionType> TargetStateConditions => s_targetStatuses.Keys;

	public static bool IsTargetState ( ConditionType _conditionType )
	{
		return s_targetStatuses.ContainsKey(_conditionType);
	}

	public static bool ReadsTargetStatus ( ConditionType _conditionType, EntityStatusEnumID _statusID )
	{
		return s_targetStatuses.TryGetValue(_conditionType, out EntityStatusEnumID[] statuses) && Array.IndexOf(statuses, _statusID) >= 0;
	}

	private static bool IsTargetIn ( ConditionType _conditionType, Entity _targetEntity )
	{
		if (_targetEntity == null)
			return false;

		foreach (EntityStatusEnumID statusID in s_targetStatuses[_conditionType])
		{
			if (_targetEntity.Status.Contains(statusID))
				return true;
		}

		return false;
	}

	public static bool UseConditionPredicate ( AEntityAction _action, Entity _entity, Entity _targetEntity, ConditionType _conditionType )
	{
		if (_action == null || _entity == null)
			return _conditionType == ConditionType.Noone;

		bool isLive = TurnManager.Instance.currentPhase != TurnManager.TurnPhase.Recording;

		switch (_conditionType)
		{
			default:
			case ConditionType.Noone:
				return true;
			case ConditionType.DidNotMoveThisTurn:
				bool recordedCheck = TurnManager.Instance.TrackedEventsPerEntity[_entity.ID].firstTimeEntityMoved == -1
					|| TurnManager.Instance.TrackedEventsPerEntity[_entity.ID].firstTimeEntityMoved >= _action.timeAtStart;
				bool liveCheck = !_entity.Displacement.DidMoveThisTurn;
				return isLive ? liveCheck : recordedCheck;
			case ConditionType.DidNotAttackThisTurn:
				bool recordedCheck2 = TurnManager.Instance.TrackedEventsPerEntity[_entity.ID].firstTimeEntityAttacked == -1
					|| TurnManager.Instance.TrackedEventsPerEntity[_entity.ID].firstTimeEntityAttacked >= _action.timeAtStart;
				bool liveCheck2 = !_entity.Equipment.DidAttackThisTurn;
				return isLive ? liveCheck2 : recordedCheck2;
			case ConditionType.IsTargetMarked:
			case ConditionType.IsTargetStunned:
			case ConditionType.IsTargetRooted:
			case ConditionType.IsTargetBurning:
			case ConditionType.IsTargetControlled:
				return IsTargetIn(_conditionType, _targetEntity);
			case ConditionType.NoEnnemy8CellDistance:
				return !IsEnemyWithin(_entity, GetPositionOf(_action, _entity, isLive), 1, 8);
			case ConditionType.Ennemy2Cell3Distance:
				return IsEnemyWithin(_entity, GetPositionOf(_action, _entity, isLive), 2, 3);
			case ConditionType.Traveled6Tiles:
				bool recordCheck3 = TurnManager.Instance.TrackedEventsPerEntity[_entity.ID].traveledTileCountThisTurn >= 6;
				bool liveCheck3 = _entity.Displacement.TraveledTileCountThisTurn >= 6;
				return isLive ? liveCheck3 : recordCheck3;
			case ConditionType.IsInPreaparation:
				return _action.lifetime < _action.preparationDuration;
			case ConditionType.IsInCooldown:
				return _action.lifetime >= _action.preparationDuration + _action.actualDuration;
			case ConditionType.Cells12FromStart:
				bool recordCheck4 = _entity.Displacement.TraveledTileTotalCount + TurnManager.Instance.TrackedEventsPerEntity[_entity.ID].traveledTileCountThisTurn >= 12;
				bool liveCheck4 = _entity.Displacement.TraveledTileTotalCount >= 12;
				return isLive ? liveCheck4 : recordCheck4;
			case ConditionType.IsDroneDocked:
				return _entity.Equipment.Weapons.TryGetValue(_action.linkedEquipmentId ?? string.Empty, out Weapon weapon) && weapon is DroneWeapon drone && drone.IsDockedAt(_action);
			case ConditionType.DidNotUseThisGame:
				bool liveCheck5 = !TurnManager.Instance.DidUseActionThisGame(_entity.ID, _action.enumID);
				bool recordCheck5 = liveCheck5 && !TurnManager.Instance.TrackedEventsPerEntity[_entity.ID].usedActionThisTurn.Contains(_action.enumID);
				return isLive ? liveCheck5 : recordCheck5;
		}
	}

	public static bool IsCheckedAtResolution ( ConditionType _conditionType )
	{
		return _conditionType == ConditionType.IsDroneDocked;
	}

	private static TileCoordinates GetPositionOf ( AEntityAction _action, Entity _entity, bool _isLive )
	{
		return _isLive ? _entity.Displacement.Coordinates : GridManager.Instance.Tiles[_action.supposedPositionAtActionStartID].coordinates;
	}

	private static bool IsEnemyWithin ( Entity _entity, TileCoordinates _from, int _minDistance, int _maxDistance )
	{
		foreach (EntityAnchor anchor in GameManager.Instance.PlayersEntityAnchor)
		{
			foreach (Entity other in anchor.Entities)
			{
				if (other.Equipment.IsDead || other.IsAlliedTo(_entity.OwnerID))
					continue;

				int distance = _from.DistanceTo(other.Displacement.Coordinates);
				if (distance >= _minDistance && distance <= _maxDistance)
					return true;
			}
		}

		return false;
	}
}
