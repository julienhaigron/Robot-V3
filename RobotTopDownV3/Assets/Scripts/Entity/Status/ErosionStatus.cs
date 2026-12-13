using UnityEngine;

[CreateAssetMenu(fileName = "Erosion", menuName = "ScriptableObject/Status/Erosion")]
public class ErosionStatus : AEntityStatus
{
	public float resistanceReduction = .1f;

	public override void OnBoostedHit ( AttackAction _action, Entity _attacker, Entity _target, int _damage, bool _isFirstHitOnTarget )
	{
		if (!_isFirstHitOnTarget)
			return;

		_target.AddAdditionaryStatBonus(new EntityEquipmentData.StatBonusBuff()
		{
			statBonus = new EntityEquipmentData.SecondaryStat() { type = EntityEquipmentData.SecondaryStat.StatType.GeneralDamageResistance, value = -resistanceReduction },
			duration = TurnManager.Instance.RemainingTicksInRound
		});
	}
}
