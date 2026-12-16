using System;
using UnityEngine;
using Unity.Netcode;
using DG.Tweening;

public class MoveThenAttackAction : AttackAction
{
	private const float c_dashTimeShare = .45f;
	public int positionAfterMovementID = -1;

	private Tween m_movementTween;

	private bool HasDash => positionAfterMovementID != -1;
	private int DashLength => HasDash ? GridManager.Instance.Tiles[supposedPositionAtActionStartID].coordinates.DistanceTo(GridManager.Instance.Tiles[positionAfterMovementID].coordinates) : 0;

	public override void NetworkSerialize<T> ( BufferSerializer<T> serializer )
	{
		base.NetworkSerialize(serializer);
		serializer.SerializeValue(ref positionAfterMovementID);
	}

	private static Tile GetDashStopTile ( Tile _target, Tile _from )
	{
		return _target.Neighbors[GridManager.Instance.GetClosestOrientation(_target, _from)];
	}

	public override Tile GetPlannedStrikeTile ( Tile _from, Tile _target )
	{
		Tile stopTile = _target != _from ? GetDashStopTile(_target, _from) : null;
		return stopTile != null ? stopTile : _from;
	}

	public override void RegisterInteraction ( Tile _tile )
	{
		positionAfterMovementID = GetDashStopTile(_tile, GridManager.Instance.Tiles[supposedPositionAtActionStartID]).coordinates.ID;

		positionAtActionEndID = positionAfterMovementID;

		base.RegisterInteraction(_tile);
	}

	public override void SetResolvedTargets ( int[] _targetTileIDs, int[] _targetedEntityIDs )
	{
		base.SetResolvedTargets(_targetTileIDs, _targetedEntityIDs);

		if (_targetTileIDs == null || _targetTileIDs.Length == 0)
			return;

		Tile stopTile = GetDashStopTile(GridManager.Instance.Tiles[_targetTileIDs[0]], GridManager.Instance.Tiles[supposedPositionAtActionStartID]);
		if (stopTile == null)
			return;

		positionAfterMovementID = stopTile.coordinates.ID;
		positionAtActionEndID = positionAfterMovementID;
	}

	public override void Prepare ( Entity.EntityState _state )
	{
		base.Prepare(_state);

		if (HasDash)
			PerformingEntity.Displacement.Coordinates.GetTile().SetEntity(null, _isThisTurn: true);
	}

	public override void ReplayPreparation ()
	{
		if (!HasDash)
			return;

		PerformingEntity.Displacement.Coordinates.GetTile().SetEntity(null, _isThisTurn: true);
		GridManager.Instance.Tiles[positionAfterMovementID].SetEntity(PerformingEntity, _isThisTurn: false);
	}

	public override Tile GetAttackOriginTile ()
	{
		return HasDash ? GridManager.Instance.Tiles[positionAfterMovementID] : base.GetAttackOriginTile();
	}

	public override void CancelAction ()
	{
		base.CancelAction();

		RestorePerformerOnItsTile();
		ReleaseBookedTile();

		if (m_isPerforming)
		{
			PerformingEntity.Displacement.CancelMovement(m_movementTween);
			DetachMovementTrail();

			EndTick();
		}
	}

	public void ReleaseBookedTile ()
	{
		if (!HasDash || positionAfterMovementID == PerformingEntity.Displacement.Coordinates.ID)
			return;

		if (GridManager.Instance.Tiles[positionAfterMovementID].TryGetEntity(false, out Entity bookedEntity) && bookedEntity.ID == performingEntityID)
			GridManager.Instance.Tiles[positionAfterMovementID].SetEntity(null, _isThisTurn: false);
	}

	private void DropDash ()
	{
		ReleaseBookedTile();
		positionAfterMovementID = -1;
		positionAtActionEndID = supposedPositionAtActionStartID;
	}

	public override bool DoesLeaveTileThisTick ( int _tileID )
	{
		return HasDash && positionAfterMovementID != _tileID;
	}

	public override bool ConflictCheckAlone ( bool _isCheck = true )
	{
		return CheckConflict(null, _isCheck).isFirstActionConflicted;
	}

	public override ActionConflictResultInfo CheckConflict ( AEntityAction _otherAction, bool _isCheck = true )
	{
		Entity performer = PerformingEntity;
		if (!HasDash)
			return StayWithoutDash(performer);

		bool doesSelfHaveConflict = false;
		bool doesOtherHaveConflict = false;

		Tile destination = GridManager.Instance.Tiles[positionAfterMovementID];
		bool canReachDestination = CanReachDashStop(destination);
		if (canReachDestination && _otherAction is AMovementAction otherMove
			&& (otherMove.TargetsAnyOf(positionAfterMovementID) || otherMove is MoveToTargetAction walk && IsSwappingTilesWith(walk)) && otherMove.CanEnterTargets())
		{
			if (WinsTieBreak())
			{
				otherMove.DropPath();
				doesOtherHaveConflict = true;
			}
			else
			{
				doesSelfHaveConflict = true;
				DropDash();
			}
		}
		else if (!canReachDestination || IsDashStopBookedByAnother(destination))
		{
			if (!_isCheck)
			{
				DropDash();
				return StayWithoutDash(performer);
			}
			doesSelfHaveConflict = true;
		}

		if (!doesSelfHaveConflict)
			destination.SetEntity(performer, _isThisTurn: false);

		return new() { isFirstActionConflicted = doesSelfHaveConflict, isSecondActionConflicted = doesOtherHaveConflict };
	}

	private static ActionConflictResultInfo StayWithoutDash ( Entity _performer )
	{
		Tile currentTile = _performer.Displacement.Coordinates.GetTile();
		if (currentTile.GetEntity(false) == null)
			currentTile.SetEntity(_performer, _isThisTurn: false);
		return default;
	}

	public override bool EntersAnyOf ( int[] _tileIDs )
	{
		return DoesLeaveTileThisTick(PerformingEntity.Displacement.Coordinates.ID) && _tileIDs != null
			&& Array.IndexOf(_tileIDs, positionAfterMovementID) >= 0 && CanReachDashStop(GridManager.Instance.Tiles[positionAfterMovementID]);
	}

	private bool CanReachDashStop ( Tile _stop )
	{
		return _stop.CanBeEnteredNextTickBy(PerformingEntity, _stop) && !IsDashTooLong();
	}

	private bool IsDashStopBookedByAnother ( Tile _stop )
	{
		Entity booked = _stop.GetEntity(_isThisTurn: false);
		if (booked == null || booked == PerformingEntity)
			return false;

		bool isStaleBooking = booked.Displacement.Coordinates.ID != _stop.coordinates.ID
			&& TurnManager.Instance.GetActionPerformedAtTick(booked.ID) is AMovementAction bookedMove && !bookedMove.CanEnterTargets();
		return !isStaleBooking;
	}

	public override int GetOwnMovementLength ()
	{
		return DashLength;
	}

	private bool IsDashTooLong ()
	{
		return DashLength > Mathf.Min(Data.movementSpeed, Data.GetMaxRange(this, PerformingEntity, null) - 1);
	}

	protected override void Perform ( Entity.EntityState _state )
	{
		float dashDuration = TickTimeLeft * c_dashTimeShare;
		if (HasDash)
		{
			AttachMovementTrail();
			m_movementTween = PerformingEntity.Displacement.MoveToTile(positionAfterMovementID, () =>
			{
				DetachMovementTrail();
				base.Perform(_state);
			}, true, dashDuration);
		}
		else
			DOVirtual.DelayedCall(dashDuration, () => base.Perform(_state));
	}

	public override void Display ( TurnManager.RecordedAction _recordedAction )
	{
		ActionDisplayOnTile.ShowRecorded(_recordedAction, positionAfterMovementID);
	}

	public override void GhostDisplay ( Entity.EntityState _state )
	{
		if (!HasDash)
			return;

		Tile[] tiles = GridManager.Instance.Tiles;
		ActionDisplayOnTile.ShowGhost(this, tiles[TurnManager.Instance.GetLastRegisteredPositionOfEntity(performingEntityID)], tiles[positionAfterMovementID], _state);
	}

	private bool IsSwappingTilesWith ( MoveToTargetAction _otherAction )
	{
		return positionAfterMovementID == _otherAction.PerformingEntity.Displacement.Coordinates.ID
			&& _otherAction.TargetsAnyOf(PerformingEntity.Displacement.Coordinates.ID);
	}
}
