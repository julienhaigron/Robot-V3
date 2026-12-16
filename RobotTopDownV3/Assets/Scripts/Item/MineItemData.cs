using UnityEngine;
using Sirenix.OdinInspector;
using System;
using System.Collections.Generic;

[CreateAssetMenu(fileName = "MineData", menuName = "ScriptableObject/Item/Mine")]
public class MineItemData : AItemData
{
	[SerializeField] public int range = 1;
	[SerializeField] public int damage;
	[SerializeField] public AEntityStatus givenStatus;
	[SerializeField] public int givenStatusDuration = 1;
	[SerializeField] public PoolData explosionVFXPool;

	public override AItemLinkedData GetNewLinkedData ()
	{
		return new MineItemLinkedData();
	}

	public override object[] GetDescriptionValues ()
	{
		return new object[] { range, damage, givenStatus.GetLocalizedName(), givenStatus.GetDurationText(givenStatusDuration) };
	}

	public override void OnWalkThrough ( Entity _walkingEntity, AItemLinkedData _linkedData, Item _usedItem, bool _isFromTeleportation )
	{
		PlayVFX(explosionVFXPool, _usedItem);

		List<Entity> entities = GridManager.Instance.GetEntitiesInRange(_usedItem.CurrentPosition, range);

		foreach (Entity entity in entities)
		{
			entity.Equipment.TakeDamage(new EntityEquipmentPlugin.TakeDamageCallback()
			{
				critical = false,
				damage = entity.Equipment.GetDamageAfterResistances(damage),
				entityAttacker = null,
				entityTargeted = entity,
				hitNormal = Vector3.zero,
				hitPos = Vector3.zero
			});

			if (givenStatus != null && !entity.Equipment.IsDead)
				entity.AddStatus(givenStatus.enumID, givenStatusDuration, _usedItem.Invocator);
		}


		_usedItem.Kill();
	}

	public override bool InteractPredicate ( Entity _interactingEntity, AItemLinkedData _linkedData, Item _usedItem )
	{
		return false;
	}

	public override void Interract ( Entity _enteringEntity, AItemLinkedData _linkedData, Item _usedItem, Action _onEndUse )
	{

	}

	/*public override void OnRegisterInteraction ( AEntityAction _action, Item _itemOnTile )
	{
		if (_itemOnTile.CurrentPosition.coordinates.ID != _action.positionAtActionEndID || _itemOnTile.LinkedData is not PortalItemLinkedData portalData || portalData.portalATile == null || portalData.portalBTile == null)
			return;
		_action.positionAtActionEndID = _itemOnTile.CurrentPosition == portalData.portalATile ? portalData.portalBTile.coordinates.ID : portalData.portalATile.coordinates.ID;

		base.OnRegisterInteraction(_action, _itemOnTile);
	}*/

}

[Serializable]
public class MineItemLinkedData : AItemLinkedData
{

}
