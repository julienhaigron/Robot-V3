using UnityEngine;

[CreateAssetMenu(fileName = "CoverItemData", menuName = "ScriptableObject/Item/CoverItemData")]
public class CoverItemData : AItemData
{
	[Range(0f, 1f)] public float coverBonus = .2f;

	public override AItemLinkedData GetNewLinkedData ()
	{
		return new CoverItemLinkedData();
	}

	public override object[] GetDescriptionValues ()
	{
		return new object[] { coverBonus.ToPercentText(), maxHealth };
	}

	public override void OnWalkThrough ( Entity _walkingEntity, AItemLinkedData _linkedData, Item _usedItem, bool _isFromTeleportation )
	{
	}

	public override bool InteractPredicate ( Entity _interactingEntity, AItemLinkedData _linkedData, Item _usedItem )
	{
		return false;
	}
}

[System.Serializable]
public class CoverItemLinkedData : AItemLinkedData
{
}
