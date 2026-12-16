using UnityEngine;

[CreateAssetMenu(fileName = "Riposte", menuName = "ScriptableObject/Status/Riposte")]
public class RiposteStatus : AEntityStatus
{
	public override AttackAction PrepareReaction ( AttackAction _attack, Entity _holder )
	{
		Entity attacker = _attack.PerformingEntity;
		if (_attack.isRiposte || _attack.Data.type != EntityActionData.ActionType.MeleeAttack || attacker == _holder || attacker.IsAlliedTo(_holder.OwnerID))
			return null;

		return _holder.Equipment.PrepareRiposte(attacker, _attack.GetExchangeTileOf(_holder), _attack.GetAttackOriginTile());
	}
}
