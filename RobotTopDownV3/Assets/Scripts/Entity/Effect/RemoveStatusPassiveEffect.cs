using UnityEngine;

[CreateAssetMenu(fileName = "RemoveStatus", menuName = "ScriptableObject/PassiveEffect/RemoveStatus")]
public class RemoveStatusPassiveEffect : AEntityPassiveEffect
{
	public EntityStatusEnumID[] statusesRemoved;

	public override void ApplyEffect ( Entity _entity, Entity _targetEntity, PassiveEffectContainer _effectContainer )
	{
		foreach (EntityStatusEnumID statusID in statusesRemoved)
		{
			if (_targetEntity.Status.Contains(statusID))
				_targetEntity.RemoveStatus(statusID);
		}

		base.ApplyEffect(_entity, _targetEntity, _effectContainer);
	}

	public override void ApplyEffect ( Tile _tile, Entity _performingEntity )
	{
		foreach (EntityStatusEnumID statusID in statusesRemoved)
		{
			if (_tile.Status.Contains(statusID))
				_tile.RemoveStatus(statusID);
		}
	}
}
