using System.Collections;
using UnityEngine;

public class JumpToTarget : AMovementAction
{
	private Tile m_takeOffTile;

	public override void Prepare ( Entity.EntityState _state )
	{
		if (IsDestinationOccupiedOnNextTurnAction())
			DropPath();

		if (targetTileIDs != null)
			PerformingEntity.Displacement.Coordinates.GetTile().SetEntity(null, _isThisTurn: true);
	}

	protected override IEnumerator PerformCR ()
	{
		float jumpDuration = TickTimeLeft;
		bool isVisible = PerformingEntity.IsAlliedTo(GameManager.Instance.PlayerID) || PerformingEntity.IsVisible;
		Tile departure = PerformingEntity.Displacement.Coordinates.GetTile();
		Tile landing = GridManager.Instance.Tiles[targetTileIDs[0]];
		if (isVisible)
			Weapon.PlayOrientedVFX(Data.onPerformVFXPool, departure.transform.position, Vector3.zero, Data);
		AttachMovementTrail();

		m_movementTween = PerformingEntity.Displacement.MoveToTile(landing.coordinates.ID, null, true, jumpDuration);
		if (m_movementTween != null)
			yield return new WaitForSeconds(jumpDuration);

		DetachMovementTrail();
		if (isVisible && m_movementTween != null)
			Weapon.PlayOrientedVFX(Data.onSingleAttackHitVFXPool, landing.transform.position, Vector3.zero, Data);

		EndTick();
	}

	public override void OnSelectActionTileInteractPredicatePrewarm ()
	{
		base.OnSelectActionTileInteractPredicatePrewarm();
		m_takeOffTile = IsAffordable ? GridManager.Instance.Tiles[TurnManager.Instance.GetPlannedMoveStart(this)] : null;
	}

	public override bool TileInteractPredicate ( Tile _tile )
	{
		return m_takeOffTile != null && IsLandingFrom(m_takeOffTile, _tile) && CanEndOn(_tile);
	}

	private bool IsLandingFrom ( Tile _takeOff, Tile _landing )
	{
		return IsJumpLanding(_takeOff, _landing, Data.minDistance, Data.maxDistance);
	}

	public static bool IsJumpLanding ( Tile _takeOff, Tile _landing, int _minDistance, int _maxDistance )
	{
		for (int i = 0; i < 6; i++)
		{
			Tile tile = _takeOff;
			for (int distance = 1; distance <= _maxDistance && tile != null; distance++)
			{
				tile = tile.GetNeighbor((HexDirection)i);
				if (distance >= _minDistance && tile == _landing)
					return true;
			}
		}

		return false;
	}

	public override void RegisterInteraction ( Tile _tile )
	{
		positionAtActionEndID = _tile.coordinates.ID;
		base.RegisterInteraction(_tile);
	}

	public override ActionConflictResultInfo CheckConflict ( AEntityAction _otherAction, bool _isCheck = true )
	{
		if (targetTileIDs == null || targetTileIDs.Length == 0)
			return StayOnCurrentTile();

		bool doesSelfHaveConflict = false;
		bool doesOtherHaveConflict = false;

		if (!CanEnterTargets())
		{
			if (!_isCheck)
			{
				DropPath();
				return StayOnCurrentTile();
			}
			doesSelfHaveConflict = true;
		}
		else if (_otherAction is AMovementAction otherMove && otherMove.TargetsAnyOf(targetTileIDs) && otherMove.CanEnterTargets())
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
		return base.CanEnterTargets() && IsLandingFrom(PerformingEntity.Displacement.Coordinates.GetTile(), GridManager.Instance.Tiles[targetTileIDs[0]]);
	}

	public override void GhostDisplay ( Entity.EntityState _state )
	{
		if (positionAtActionEndID == -1 || positionAtActionEndID == supposedPositionAtActionStartID || TurnManager.Instance.GetSelectedDisplayAction() == this)
			return;

		Tile[] tiles = GridManager.Instance.Tiles;
		ActionDisplayOnTile.ShowGhost(this, new[] { tiles[supposedPositionAtActionStartID], tiles[positionAtActionEndID] }, 1, _state);
	}
}
