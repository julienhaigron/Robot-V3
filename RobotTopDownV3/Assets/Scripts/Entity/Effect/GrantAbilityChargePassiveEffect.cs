using UnityEngine;

[CreateAssetMenu(fileName = "GrantAbilityCharge", menuName = "ScriptableObject/PassiveEffect/GrantAbilityCharge")]
public class GrantAbilityChargePassiveEffect : AEntityPassiveEffect
{
	[Min(1)] public int charges = 1;

	public bool CanGrantTo ( Entity _targetEntity )
	{
		return _targetEntity != null && !_targetEntity.Equipment.IsDead && _targetEntity.SpecialAbility != null && !_targetEntity.SpecialAbility.IsFull;
	}

	public override void ApplyEffect ( Entity _performingEntity, Entity _targetEntity, PassiveEffectContainer _effectContainer )
	{
		if (CanGrantTo(_targetEntity))
			_targetEntity.SpecialAbility.GrantCharges(charges);

		base.ApplyEffect(_performingEntity, _targetEntity, _effectContainer);
	}
}
