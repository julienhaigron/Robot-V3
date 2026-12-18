using UnityEngine;

[CreateAssetMenu(fileName = "BurnEffect", menuName = "ScriptableObject/Status/BurnStatus")]
public class BurnStatus : AEntityStatus
{
    public int damageAmount = 1;

	public override void ApplyStatusEffect ( int _remainingDuration, Entity _entity )
	{
		base.ApplyStatusEffect(_remainingDuration, _entity);

		_entity.Equipment.TakeDamage(new EntityEquipmentPlugin.TakeDamageCallback() { damage = GetTickDamage(_entity), entityTargeted = _entity });
	}

	public override string GetTickEffectText ( int _remainingDuration, Entity _entity )
	{
		return string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_exchange_damage), GetTickDamage(_entity));
	}

	private int GetTickDamage ( Entity _entity )
	{
		return _entity.Equipment.GetDamageAfterResistances(Mathf.RoundToInt(damageAmount * _entity.GetStatusDamageFactor(enumID)));
	}

	public override void PerformStatusEffectAtBeginingOfRound ( Tile _tile )
	{
		base.PerformStatusEffectAtBeginingOfRound(_tile);
		if (_tile.GetEntity(true) != null)
			_tile.GetEntity(true).AddStatus(enumID, _tile.GetRemainingStatusDuration(enumID), _tile.GetStatusSource(enumID));
	}
}
