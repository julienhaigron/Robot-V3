using UnityEngine;

[CreateAssetMenu(fileName = "Guarded", menuName = "ScriptableObject/Status/Guarded")]
public class GuardedStatus : AEntityStatus
{
	public override bool IsBroken ( Entity _holder )
	{
		return !TryGetGuardian(_holder, out _);
	}

	public override Entity GetDamageTaker ( Entity _holder, Entity _attacker )
	{
		return _attacker != null && _attacker != _holder && TryGetGuardian(_holder, out Entity guardian) ? guardian : _holder;
	}

	public override bool TryRedirectDamage ( Entity _holder, ref EntityEquipmentPlugin.TakeDamageCallback _damageInfo )
	{
		Entity guardian = GetDamageTaker(_holder, _damageInfo.entityAttacker);
		if (_damageInfo.isRedirected || guardian == _holder)
			return false;

		_damageInfo.isRedirected = true;
		_damageInfo.entityTargeted = guardian;
		_damageInfo.hitTile = guardian.Displacement.Coordinates.GetTile();
		LogConsole.AddLog(string.Format(LocalizationManager.Instance.Get(LocalizationKey.log_guard_intercept), LogConsole.Unit(guardian), LogConsole.Unit(_holder)), LogConsole.LogEventType.Status, null, guardian);
		return true;
	}

	private bool TryGetGuardian ( Entity _holder, out Entity _guardian )
	{
		_guardian = _holder.GetStatusSource(enumID);
		return _guardian != null && !_guardian.Equipment.IsDead && _guardian.IsAdjacentTo(_holder);
	}
}
