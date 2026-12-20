using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

public class MoveToTargetAction : AMovementAction
{
	public int targetEntiyID;
	public int targetTileID;
	public MoveActionMode mode;

	public int finalTargetTileID = -1; //-1 means its canceled
	public enum MoveActionMode { Coordinate, Entity }

	protected override bool HasPath => base.HasPath && finalTargetTileID != -1;
	private int MaxMovementDistance => IsAffordable ? TurnManager.Instance.RemainingActionToken[performingEntityID] * Data.movementSpeed : 0;

	public override void NetworkSerialize<T> ( BufferSerializer<T> serializer )
	{
		base.NetworkSerialize(serializer);
		serializer.SerializeValue(ref targetEntiyID);
		serializer.SerializeValue(ref targetTileID);
		serializer.SerializeValue(ref mode);
		serializer.SerializeValue(ref finalTargetTileID);
	}

	public override void Init ( EntityActionData _data, string _linkedEquipmentID, int _performingEntityID, int _positionAtActionStartID, int _timeAtStart )
	{
		base.Init(_data, _linkedEquipmentID, _performingEntityID, _positionAtActionStartID, _timeAtStart);

		switch (mode)
		{
			case MoveActionMode.Coordinate:
				finalTargetTileID = targetTileID;
				break;
			case MoveActionMode.Entity:
				finalTargetTileID = GameManager.Instance.GetEntityFromID(targetEntiyID).Displacement.Coordinates.ID;
				break;
		}
	}

	public override void Prepare ( Entity.EntityState _state )
	{
		if (HasPath)
			PerformingEntity.Displacement.Coordinates.GetTile().SetEntity(null, _isThisTurn: true);
	}

	protected override IEnumerator PerformCR ()
	{
		int movementAmount = targetTileIDs.Length;
		float stepDuration = TickTimeLeft / movementAmount;

		for (int i = 0; i < movementAmount; i++)
		{
			if (GridManager.Instance.Tiles[targetTileIDs[i]].IsObstacle(true) && !GridManager.CanPhaseThrough(PerformingEntity))
			{
				ReleaseBookedTiles();
				PerformingEntity.Displacement.RegisterOnCurrentTile();
				break;
			}

			m_movementTween = PerformingEntity.Displacement.MoveToTile(targetTileIDs[i], null, true, stepDuration);

			if (m_movementTween == null)
				break;

			yield return new WaitForSeconds(stepDuration);
		}

		EndTick();
	}

	public override void OnSelectActionTileInteractPredicatePrewarm ()
	{
		base.OnSelectActionTileInteractPredicatePrewarm();
		ComputeWalkingReach();
	}

	private void ComputeWalkingReach ()
	{
		GridManager.Instance.BFS(GridManager.Instance.Tiles[TurnManager.Instance.GetPlannedMoveStart(this)], MaxMovementDistance, null, true, _movingEntity: PerformingEntity);
	}

	public override bool TileInteractPredicate ( Tile _tile )
	{
		int distance = _tile.Distance;
		return distance >= 1 && distance <= MaxMovementDistance && CanEndOn(_tile);
	}

	public override int GetPreviewEndTime ( Tile _hoveredTile )
	{
		ComputeWalkingReach();
		return GameConfig.current.game.actionTokenPerRound - TurnManager.Instance.RemainingActionToken[performingEntityID] + _hoveredTile.Distance;
	}

	public override void RegisterInteraction ( Tile _tile )
	{
		Tile from = GridManager.Instance.Tiles[TurnManager.Instance.GetPlannedMoveStart(this)];
		List<Tile> path = GridManager.Instance.GetPath(from, _tile, true, _movingEntity: PerformingEntity, _canTraverseAllies: true);

		if (path == null)
			return;

		path.Reverse();
		for (int i = 0; i < path.Count - 1;)
		{
			MoveToTargetAction action = new MoveToTargetAction();

			if (mode == MoveActionMode.Coordinate)
				action.targetTileID = _tile.coordinates.ID;
			else if (mode == MoveActionMode.Entity)
				action.targetEntiyID = _tile.GetEntity(true).ID;
			action.mode = mode;

			int stepEnd = GetStepEnd(path, i, Data.movementSpeed, true);

			List<int> tileIDList = new();
			for (int j = i + 1; j <= stepEnd; j++)
				tileIDList.Add(path[j].coordinates.ID);
			action.targetTileIDs = tileIDList.ToArray();
			action.Init(Data, linkedEquipmentId, performingEntityID, path[i].coordinates.ID, TurnManager.Instance.GetNextActionStartTime(performingEntityID));

			if (_tile.TryGetPlannedItemAt(timeAtStart + i, out Item _item))
				_item.Data.OnRegisterInteraction(action, _item);

			TurnManager.Instance.RegisterAction(performingEntityID, action, TurnManager.Instance.GetDefaultStateOf(performingEntityID));
			i = stepEnd;

			if (TurnManager.Instance.RemainingActionToken[performingEntityID] < Data.tokenDuration)
				break;
		}

		TurnManager.Instance.RefreshActionDisplay(performingEntityID, true);
	}

	public override ActionConflictResultInfo CheckConflict ( AEntityAction _otherAction, bool _isCheck = true )
	{
		if (finalTargetTileID == -1 || targetTileIDs == null)
			return StayOnCurrentTile();

		bool doesSelfHaveConflict = false;
		bool doesOtherHaveConflict = false;

		if (IsDestinationOccupiedOnNextTurnAction())
		{
			if (!_isCheck)
				RefreshDestinatedTile();
			if (finalTargetTileID == -1)
				return StayOnCurrentTile();
			doesSelfHaveConflict = _isCheck;
		}
		else if (!IsFirstStepAdjacent())
		{
			doesSelfHaveConflict = true;
			RefreshDestinatedTile();
		}
		else if (_otherAction is MoveToTargetAction otherMove && (otherMove.TargetsAnyOf(targetTileIDs) || IsSwappingTilesWith(otherMove)) && otherMove.CanEnterTargets())
		{
			doesSelfHaveConflict = LosesTileContest(otherMove, DropPath);
			doesOtherHaveConflict = !doesSelfHaveConflict;
		}

		if (!doesSelfHaveConflict)
			BookTargetTiles();

		return new() { isFirstActionConflicted = doesSelfHaveConflict, isSecondActionConflicted = doesOtherHaveConflict };
	}

	public override bool CanEnterTargets ()
	{
		return base.CanEnterTargets() && IsFirstStepAdjacent();
	}

	private bool IsFirstStepAdjacent ()
	{
		Tile from = PerformingEntity.Displacement.Coordinates.GetTile();
		return from.coordinates.DistanceTo(GridManager.Instance.Tiles[targetTileIDs[0]].coordinates) == 1;
	}

	public static int GetStepEnd ( List<Tile> _path, int _from, int _movementSpeed, bool _isThisTurn )
	{
		int stepEnd = Mathf.Min(_from + _movementSpeed, _path.Count - 1);
		while (stepEnd < _path.Count - 1 && _path[stepEnd].IsObstacle(_isThisTurn))
			stepEnd++;

		return stepEnd;
	}

	private bool IsSwappingTilesWith ( MoveToTargetAction _otherAction )
	{
		return TargetsAnyOf(_otherAction.PerformingEntity.Displacement.Coordinates.ID) && _otherAction.TargetsAnyOf(PerformingEntity.Displacement.Coordinates.ID);
	}

	protected virtual void RefreshDestinatedTile ()
	{
		if (finalTargetTileID == -1)
			return;

		ReleaseBookedTiles();

		Tile from = PerformingEntity.Displacement.Coordinates.GetTile();
		List<Tile> pathToTile = GridManager.Instance.GetPath(from, GridManager.Instance.Tiles[finalTargetTileID],
			_isThisTurn: false, _movingEntity: PerformingEntity, _canTraverseAllies: false, _canEndOnOccupiedTile: false);

		if (pathToTile == null || pathToTile.Count < 2)
		{
			finalTargetTileID = -1;
			positionAtActionEndID = from.coordinates.ID;
			return;
		}

		pathToTile.Reverse();

		int stepCount = GetStepEnd(pathToTile, 0, Data.movementSpeed, false);
		targetTileIDs = new int[stepCount];
		for (int i = 0; i < stepCount; i++)
			targetTileIDs[i] = pathToTile[i + 1].coordinates.ID;
		positionAtActionEndID = targetTileIDs[^1];
	}

	public override void GhostDisplay ( Entity.EntityState _state )
	{
		if (positionAtActionEndID == -1)
			return;

		List<Tile> path = GetPreviewPath(GridManager.Instance.Tiles[positionAtActionEndID]);
		if (path != null)
			ActionDisplayOnTile.ShowGhost(this, path, Data.movementSpeed, _state);
	}

	private List<Tile> GetPreviewPath ( Tile _destination )
	{
		Tile from = GridManager.Instance.Tiles[TurnManager.Instance.GetPlannedMoveStart(this)];
		List<Tile> path = GridManager.Instance.GetPath(from, _destination, true, false, PerformingEntity, _canTraverseAllies: true);
		path?.Reverse();
		return path;
	}
}
