using UnityEngine;

[CreateAssetMenu(fileName = "Heal", menuName = "ScriptableObject/PassiveEffect/Heal")]
public class HealPassiveEffect : AEntityPassiveEffect
{
	public int healAmount;

	public override void ApplyEffect ( Entity _entity, Entity _targetEntity, PassiveEffectContainer _effectContainer )
	{
		_targetEntity.Equipment.Heal(healAmount);
		base.ApplyEffect(_entity, _targetEntity, _effectContainer);
	}
}
