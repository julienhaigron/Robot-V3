using System.Collections.Generic;
using Unity.Netcode;

public class EscortAction : MoveToTargetAction
{
	public int escortedID = -1;

	private Entity Escorted => escortedID >= 0 ? GameManager.Instance.GetEntityFromID(escortedID) : null;
	private Entity LivingEscorted => Escorted is Entity escorted && !escorted.Equipment.IsDead ? escorted : null;

	public override void NetworkSerialize<T> ( BufferSerializer<T> serializer )
	{
		base.NetworkSerialize(serializer);
		serializer.SerializeValue(ref escortedID);
	}

	public override bool TileInteractPredicate ( Tile _tile )
	{
		Entity ally = _tile.GetEntity(true);
		return ally != null && ally.ID != performingEntityID && !ally.Equipment.IsDead && ally.IsAlliedTo(PerformingEntity.OwnerID);
	}

	public override int GetPreviewEndTime ( Tile _hoveredTile )
	{
		return TimeAtEnd;
	}

	public override void RegisterInteraction ( Tile _tile )
	{
		Entity ally = _tile.GetEntity(true);
		if (ally == null || TurnManager.Instance.RemainingActionToken[performingEntityID] < Data.GetTokenTotalCost(this, PerformingEntity, null))
			return;

		escortedID = ally.ID;
		Tile from = GridManager.Instance.Tiles[TurnManager.Instance.GetPlannedMoveStart(this)];
		PlanPath(from, GetEscortPath(from, ally, true));
		Init(Data, linkedEquipmentId, performingEntityID, from.coordinates.ID, timeAtStart);

		TurnManager.Instance.RegisterAction(performingEntityID, this, TurnManager.Instance.GetDefaultStateOf(performingEntityID));
		TurnManager.Instance.RefreshActionDisplay(performingEntityID, true);
	}

	public override void ConflictCheckPrewarm ()
	{
		base.ConflictCheckPrewarm();

		if (LivingEscorted != null)
			RefreshDestinatedTile();
	}

	protected override void RefreshDestinatedTile ()
	{
		if (finalTargetTileID != -1 && LivingEscorted is Entity escorted)
		{
			ReleaseBookedTiles();
			Tile from = PerformingEntity.Displacement.Coordinates.GetTile();
			targetTileID = finalTargetTileID = (GetEscortPath(from, escorted, false)?[0] ?? from).coordinates.ID;
		}

		base.RefreshDestinatedTile();
	}

	private void PlanPath ( Tile _from, List<Tile> _path )
	{
		if (_path == null)
		{
			targetTileIDs = null;
			targetTileID = finalTargetTileID = _from.coordinates.ID;
			return;
		}

		targetTileID = finalTargetTileID = _path[0].coordinates.ID;
		_path.Reverse();
		int stepEnd = GetStepEnd(_path, 0, Data.movementSpeed, true);
		targetTileIDs = new int[stepEnd];
		for (int i = 0; i < stepEnd; i++)
			targetTileIDs[i] = _path[i + 1].coordinates.ID;
	}

	private List<Tile> GetEscortPath ( Tile _from, Entity _ally, bool _isThisTurn )
	{
		Tile allyTile = GridManager.Instance.Tiles[_isThisTurn ? TurnManager.Instance.GetLastRegisteredPositionOfEntity(_ally.ID) : TurnManager.Instance.GetEntityPositionAtEndOfTick(_ally)];
		if (_from.coordinates.DistanceTo(allyTile.coordinates) == 1)
			return null;

		Entity performer = PerformingEntity;
		Tile allyDeparture = !_isThisTurn && _from == allyTile ? _ally.Displacement.Coordinates.GetTile() : null;
		List<Tile> best = null;
		foreach (Tile neighbor in allyTile.Neighbors)
		{
			if (neighbor == null || neighbor == allyDeparture || neighbor.IsObstacle(_isThisTurn) || IsHeldByAnother(neighbor, _isThisTurn, performer)
				|| (best != null && _from.coordinates.DistanceTo(neighbor.coordinates) + 1 >= best.Count))
				continue;

			List<Tile> path = GridManager.Instance.GetPath(_from, neighbor, _isThisTurn, _movingEntity: performer, _canTraverseAllies: _isThisTurn, _canEndOnOccupiedTile: false);
			if (path != null && (best == null || path.Count < best.Count))
				best = path;
		}

		return best;
	}

	private static bool IsHeldByAnother ( Tile _tile, bool _isThisTurn, Entity _performer )
	{
		Entity holder = _isThisTurn ? _tile.GetEntity(true) : _tile.GetBlockingEntityFor(_performer);
		return holder != null && holder != _performer;
	}

	protected override void Perform ( Entity.EntityState _state )
	{
		PerformingEntity.Escort(Escorted);
		base.Perform(_state);
	}
}
