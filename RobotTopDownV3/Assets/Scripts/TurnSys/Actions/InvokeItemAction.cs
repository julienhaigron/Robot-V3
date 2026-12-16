using Unity.Netcode;
using UnityEngine;

public class InvokeItemAction : SpecialAction
{
	public int itemID = -1;

	protected override bool DoesOwnItsCompletion => true;

	public override void NetworkSerialize<T> ( BufferSerializer<T> serializer )
	{
		base.NetworkSerialize(serializer);
		serializer.SerializeValue(ref itemID);
	}

	public override bool TileInteractPredicate ( Tile _tile )
	{
		return Data.invocatedItem.InvokeItemPredicate(PerformingEntity.Equipment.Tools[linkedEquipmentId], Data) && !_tile.HasItemFromNow()
			&& Data.invocatedItem.CanBePlacedOn(_tile) && base.TileInteractPredicate(_tile);
	}

	public void PlaceItemOn ( Tile _tile )
	{
		PlanItemOn(_tile);
		targetTileIDs = new int[] { _tile.coordinates.ID };
	}

	public override void OnPlanReceived ()
	{
		RestorePlannedItems();
	}

	public override void ReplayPreparation ()
	{
		if (!isActionCanceled)
			RestorePlannedItems();
	}

	private void RestorePlannedItems ()
	{
		int lastItemID = itemID;
		foreach (int tileID in targetTileIDs ?? System.Array.Empty<int>())
		{
			Tile tile = GridManager.Instance.Tiles[tileID];
			if (GetOwnPlannedItemOn(tile) == null)
				PlanItemOn(tile, tileID == targetTileIDs[^1] ? lastItemID : -1);
		}

		itemID = lastItemID;
	}

	private void PlanItemOn ( Tile _tile, int _itemID = -1 )
	{
		Item invokedItem = GameManager.Instance.PreSpawnItem(Data.invocatedItem, PerformingEntity, PerformingEntity.Equipment.Tools[linkedEquipmentId], _tile.coordinates, _itemID);
		_tile.SetPlannedItemAt(invokedItem, TimeAtStartPerform);
		itemID = invokedItem.ID;
	}

	public override void OnTargetTilesRewritten ( int[] _previousTileIDs )
	{
		foreach (int tileID in _previousTileIDs ?? System.Array.Empty<int>())
		{
			if (System.Array.IndexOf(targetTileIDs, tileID) < 0)
				WithdrawPlannedItemOn(GridManager.Instance.Tiles[tileID]);
		}

		foreach (int tileID in targetTileIDs)
		{
			Tile tile = GridManager.Instance.Tiles[tileID];
			if (GetOwnPlannedItemOn(tile) == null)
				PlanItemOn(tile);
		}
	}

	public override void CancelAction ()
	{
		WithdrawPlannedItems();
		base.CancelAction();
	}

	protected override void YieldClaimedTiles ()
	{
		base.YieldClaimedTiles();
		WithdrawPlannedItems();
	}

	protected override void EndAction ()
	{
		WithdrawPlannedItems();
		base.EndAction();
	}

	private void WithdrawPlannedItems ()
	{
		foreach (int tileID in targetTileIDs ?? System.Array.Empty<int>())
			WithdrawPlannedItemOn(GridManager.Instance.Tiles[tileID]);
	}

	private void WithdrawPlannedItemOn ( Tile _tile )
	{
		Item item = GetOwnPlannedItemOn(_tile);
		if (item != null)
			item.Kill();
	}

	private Item GetOwnPlannedItemOn ( Tile _tile )
	{
		return _tile.TryGetPlannedItemAt(TimeAtStartPerform, out Item item) && !item.IsPlaced
			&& item.Invocator != null && item.Invocator.ID == performingEntityID ? item : null;
	}

	protected override void Perform ( Entity.EntityState _state )
	{
		if (isActionCanceled || PerformingEntity.Equipment.IsDead)
		{
			CancelAction();
			EndTick();
			return;
		}

		foreach (int tileID in targetTileIDs)
		{
			Tile targetTile = GridManager.Instance.Tiles[tileID];
			Item item = GetOwnPlannedItemOn(targetTile);
			if (item == null)
			{
				Debug.LogError(Data.name + " of entity " + performingEntityID + " found no planned item of its own on tile " + tileID + ".");
				continue;
			}

			targetTile.SetItem(item, true);
			item.SetPlaced();

			if (PerformingEntity.IsAlliedTo(GameManager.Instance.PlayerID) || PerformingEntity.IsVisible)
				Weapon.PlayOrientedVFX(Data.onPerformVFXPool, targetTile.transform.position, Vector3.zero, Data.name);
		}

		base.Perform(_state);
		DG.Tweening.DOVirtual.DelayedCall(TickTimeLeft, EndTick);
	}

	public override void Display ( TurnManager.RecordedAction _recordedAction )
	{
		ShowPlannedItems();
	}

	public override void GhostDisplay ( Entity.EntityState _state )
	{
		ShowPlannedItems();
	}

	private void ShowPlannedItems ()
	{
		foreach (int tileID in targetTileIDs ?? System.Array.Empty<int>())
			PlayerController.Instance.AddGhostItemAt(Data.invocatedItem, GridManager.Instance.Tiles[tileID], 0, itemID);
	}
}
