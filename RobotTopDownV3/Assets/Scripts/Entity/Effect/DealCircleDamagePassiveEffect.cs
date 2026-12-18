using UnityEngine;

[CreateAssetMenu(fileName = "DealsCircleDamage", menuName = "ScriptableObject/PassiveEffect/DealsCircleDamage")]
public class DealCircleDamagePassiveEffect : AEntityPassiveEffect
{
	public int damage;

	public override void ApplyEffect ( Entity _entity, Entity _targetEntity, PassiveEffectContainer _effectContainer )
	{
		_targetEntity.Equipment.TakeDamage(new EntityEquipmentPlugin.TakeDamageCallback()
		{
			damage = _targetEntity.Equipment.GetDamageAfterResistances(damage),
			entityAttacker = _entity,
			entityTargeted = _targetEntity
		});

		base.ApplyEffect(_entity, _targetEntity, _effectContainer);
	}
}
