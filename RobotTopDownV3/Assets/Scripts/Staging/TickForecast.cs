using System.Collections.Generic;
using UnityEngine;

public readonly struct ForecastStrike
{
	public readonly Entity actor;
	public readonly Entity victim;
	public readonly int damage;
	public readonly bool isKill;

	public ForecastStrike ( Entity _actor, Entity _victim, int _damage, bool _isKill )
	{
		actor = _actor;
		victim = _victim;
		damage = _damage;
		isKill = _isKill;
	}
}

public static class TickForecast
{
	public static List<ForecastStrike> ReadStrikes ()
	{
		List<ForecastStrike> strikes = new();
		Dictionary<Entity, int> takenDamage = new();
		foreach (Queue<TurnManager.RecordedAction> queue in TurnManager.Instance.ActionsToPlay.Values)
		{
			foreach (TurnManager.RecordedAction recordedAction in queue)
				AddStrikesOf(recordedAction, strikes, takenDamage);
		}

		return strikes;
	}

	private static void AddStrikesOf ( TurnManager.RecordedAction _recordedAction, List<ForecastStrike> _strikes, Dictionary<Entity, int> _takenDamage )
	{
		if (_recordedAction.action is not AttackAction attack || attack.attacksInfos == null || !attack.IsPerformingAtTick(TurnManager.currentTick)
			|| attack.PerformingEntity == null || attack.PerformingEntity.Equipment.IsDead)
			return;

		for (int index = 0; index < attack.attacksInfos.Length; index++)
		{
			AttackAction.SingleAttackInfo info = attack.attacksInfos[index];
			if (info == null)
				continue;

			foreach (AttackAction.AreaHit hit in info.areaHits)
				AddStrike(attack, info, hit.Victim, hit.damage, _strikes, _takenDamage);
			if (info.areaHits.Length == 0)
				AddStrike(attack, info, attack.GetTargetEntityAt(index), info.isAttackSuccessfull ? info.damage : 0, _strikes, _takenDamage);
		}

		if (attack.reactions == null)
			return;

		foreach (TurnManager.RecordedAction reaction in attack.reactions)
			AddStrikesOf(reaction, _strikes, _takenDamage);
	}

	private static void AddStrike ( AttackAction _attack, AttackAction.SingleAttackInfo _info, Entity _target, int _damage
		, List<ForecastStrike> _strikes, Dictionary<Entity, int> _takenDamage )
	{
		if (_target == null || _target.Equipment.IsDead)
			return;

		Entity victim = _target.Equipment.GetDamageTaker(_attack.PerformingEntity);
		int damage = _takenDamage.GetValueOrDefault(victim) + _damage;
		_takenDamage[victim] = damage;
		Tile origin = _info.ShotOrigin != null ? _info.ShotOrigin : _attack.PerformingEntity.Displacement.Coordinates.GetTile();
		int incomingSide = GridManager.Instance.GetIncomingSide(origin, victim.Displacement.Coordinates.GetTile());
		_strikes.Add(new ForecastStrike(_attack.PerformingEntity, victim, _damage, _damage > 0 && !victim.IsInvocation && victim.Equipment.WouldDieFrom(damage, incomingSide)));
	}
}
