using UnityEngine;
using Sirenix.OdinInspector;
using System;

[CreateAssetMenu(fileName = "PortalData", menuName = "ScriptableObject/Item/Portal")]
public class PortalItemData : AItemData
{

	public override AItemLinkedData GetNewLinkedData ()
	{
        return new PortalItemLinkedData();
	}

	public override void OnInvokeItem ( ToolEquipment _invokingTool, Item _item )
	{
		base.OnInvokeItem(_invokingTool, _item);

        if (_item.LinkedData is not PortalItemLinkedData portalLinkedData)
            return;

        if (portalLinkedData.portalATile == null)
            portalLinkedData.portalATile = _item.CurrentPosition;
        else
            portalLinkedData.portalBTile = _item.CurrentPosition;

    }

	public override bool CanWalkThroughPredicate (AItemLinkedData _linkedData, Item _usedItem, bool _isThisTurn )
	{
        if (!canWalkThrough || _linkedData is not PortalItemLinkedData portalData)
            return false;

        return portalData.portalATile != null && portalData.portalBTile != null
            && (!_isThisTurn || _usedItem.CurrentPosition.GetEntity(true) == null);
    }

    public override void OnWalkThrough ( Entity _walkingEntityn, AItemLinkedData _linkedData, Item _usedItem, bool _isFromTeleportation )
	{
        if (_linkedData is not PortalItemLinkedData portalLinkedData)
        {
            return;
        }

        if (_isFromTeleportation)
		{
            //this avoids infinit loop
            return;
		}

        TurnManager.RecordedEvent teleportEvent = new("Portal teleport of " + _walkingEntityn.Data.name);
        TurnManager.Instance.AddGameEvent(teleportEvent);

        _walkingEntityn.Displacement.TeleportToTile(_usedItem.CurrentPosition == portalLinkedData.portalATile
            ? portalLinkedData.portalBTile.coordinates.ID : portalLinkedData.portalATile.coordinates.ID, teleportEvent.EndEvent);
    }

    public override bool InteractPredicate ( Entity _interactingEntity, AItemLinkedData _linkedData, Item _usedItem )
	{
        return false;
    }

    public override void Interract ( Entity _enteringEntity, AItemLinkedData _linkedData, Item _usedItem, Action _onEndUse )
    {

    }

	public override void OnRegisterInteraction ( AEntityAction _action, Item _itemOnTile )
	{
        if (_itemOnTile.CurrentPosition.coordinates.ID != _action.positionAtActionEndID || _itemOnTile.LinkedData is not PortalItemLinkedData portalData || portalData.portalATile == null || portalData.portalBTile == null)
            return;
        _action.positionAtActionEndID = _itemOnTile.CurrentPosition == portalData.portalATile ? portalData.portalBTile.coordinates.ID : portalData.portalATile.coordinates.ID;

        base.OnRegisterInteraction(_action, _itemOnTile);
	}

	public override void OnItemMoved ( Item _item, Tile _from, Tile _to )
	{
        if (_item.LinkedData is not PortalItemLinkedData portalData)
            return;

        if (portalData.portalATile == _from)
            portalData.portalATile = _to;
        else if (portalData.portalBTile == _from)
            portalData.portalBTile = _to;
	}

}

[Serializable]
public class PortalItemLinkedData : AItemLinkedData
{
    public Tile portalATile;
    public Tile portalBTile;

    public override void OnPlannedItemCanceled ( Item _item )
    {
        base.OnPlannedItemCanceled(_item);
        if (portalATile == _item.CurrentPosition)
            portalATile = null;
        else if (portalBTile == _item.CurrentPosition)
            portalBTile = null;
    }
}
