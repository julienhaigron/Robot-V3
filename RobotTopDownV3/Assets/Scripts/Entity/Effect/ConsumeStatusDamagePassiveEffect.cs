using UnityEngine;

[CreateAssetMenu(fileName = "ConsumeStatusDamage", menuName = "ScriptableObject/PassiveEffect/ConsumeStatusDamage")]
public class ConsumeStatusDamagePassiveEffect : AEntityPassiveEffect
{
	public EntityStatusEnumID consumedStatus = EntityStatusEnumID.Burn1;
	[Min(0)] public int damage = 10;
	public PoolData detonationVFXPool;

	public bool CanConsumeOn ( Entity _performingEntity, Entity _targetEntity )
	{
		return _targetEntity != null && !_targetEntity.Equipment.IsDead && !_targetEntity.IsAlliedTo(_performingEntity.OwnerID) && _targetEntity.Status.Contains(consumedStatus);
	}

	public int GetDamageOn ( Entity _targetEntity )
	{
		return _targetEntity.Equipment.GetDamageAfterResistances(Mathf.RoundToInt(damage * _targetEntity.GetStatusDamageFactor(consumedStatus)));
	}

	public override void ApplyEffect ( Entity _performingEntity, Entity _targetEntity, PassiveEffectContainer _effectContainer )
	{
		if (!CanConsumeOn(_performingEntity, _targetEntity))
			return;

		int damageDealt = GetDamageOn(_targetEntity);
		_targetEntity.RemoveStatus(consumedStatus);
		_targetEntity.Equipment.TakeDamage(new EntityEquipmentPlugin.TakeDamageCallback() { damage = damageDealt, entityAttacker = _performingEntity, entityTargeted = _targetEntity });
		PlayDetonationVFX(_targetEntity);
		base.ApplyEffect(_performingEntity, _targetEntity, _effectContainer);
	}

	private void PlayDetonationVFX ( Entity _targetEntity )
	{
		if (!_targetEntity.IsAlliedTo(GameManager.Instance.PlayerID) && !_targetEntity.IsVisible)
			return;

		Vector3 position = _targetEntity.Skin != null && _targetEntity.Skin.Center != null ? _targetEntity.Skin.Center.position : _targetEntity.transform.position;
		Weapon.PlayOrientedVFX(detonationVFXPool, position, Vector3.up, name);
	}
}
