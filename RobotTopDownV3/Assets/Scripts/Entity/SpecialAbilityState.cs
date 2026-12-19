using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class SpecialAbilityState
{
	public readonly EntityActionData data;
	public readonly string componentID;
	public readonly int chargeMax;
	public readonly int ratio;
	public Action onChanged;

	private int m_points;
	private int m_lastEarnedTick = int.MinValue;
	private int m_windowStart = int.MinValue;
	private int m_windowEnd = int.MinValue;

	public SpecialAbilityState ( EntityActionData _data, string _componentID, int _chargeMax, int _ratio )
	{
		data = _data;
		componentID = _componentID;
		chargeMax = Mathf.Max(1, _chargeMax);
		ratio = Mathf.Max(1, _ratio);
	}

	public static int GetChargeMax ( EntityActionData _ability, ReactorEquipmentData _reactor )
	{
		return UsesReactorCharges(_ability, _reactor) ? _reactor.abilityCharges : _ability.abilityChargeMax;
	}

	public static int GetRatio ( EntityActionData _ability, ReactorEquipmentData _reactor )
	{
		return UsesReactorCharges(_ability, _reactor) ? _reactor.abilityRatio : _ability.abilityRatio;
	}

	private static bool UsesReactorCharges ( EntityActionData _ability, ReactorEquipmentData _reactor )
	{
		return _reactor != null && _reactor.HasAbilityCharges && _reactor.knownedActions != null && Array.IndexOf(_reactor.knownedActions, _ability.enumID) >= 0;
	}

	public int Points => m_points;
	public int MaxPoints => chargeMax * ratio;
	public int Charges => m_points / ratio;
	public bool IsFull => m_points >= MaxPoints;
	public int PointsTowardNextCharge => IsFull ? ratio : m_points % ratio;

	public int WindowLength => m_windowEnd - m_windowStart;

	public string GetEffectDurationText ( int _charges )
	{
		int ticks = data.GetAbilityWindowLength(_charges);
		return string.Format(LocalizationManager.Instance.Get(ticks > 1 ? LocalizationKey.tooltip_duration_ticks : LocalizationKey.tooltip_duration_tick), ticks);
	}

	public string GetSpendHint ( int _charges )
	{
		LocalizationManager localization = LocalizationManager.Instance;
		return _charges == 1 ? string.Format(localization.Get(LocalizationKey.ingame_ability_spend_hint_one), GetEffectDurationText(_charges))
			: string.Format(localization.Get(LocalizationKey.ingame_ability_spend_hint), _charges, GetEffectDurationText(_charges));
	}

	public bool IsActiveAt ( int _absoluteTick )
	{
		return _absoluteTick >= m_windowStart && _absoluteTick < m_windowEnd;
	}

	public int GetRemainingActiveTicks ( int _absoluteTick )
	{
		return IsActiveAt(_absoluteTick) ? m_windowEnd - _absoluteTick : 0;
	}

	public bool EarnsFrom ( EntityActionData _action )
	{
		return _action != null && !_action.isModAction && _action.codeType != EntityActionData.ActionCodeType.Wait && _action.type == data.type;
	}

	public void Earn ( EntityActionData _action, int _absoluteTick )
	{
		if (_absoluteTick == m_lastEarnedTick || IsFull || !EarnsFrom(_action) || IsActiveAt(_absoluteTick))
			return;

		m_lastEarnedTick = _absoluteTick;
		m_points++;
		onChanged?.Invoke();
	}

	public void GrantCharges ( int _charges )
	{
		m_points = Mathf.Min(MaxPoints, m_points + _charges * ratio);
		onChanged?.Invoke();
	}

	public void Activate ( int _charges, int _absoluteTick )
	{
		m_points = Mathf.Max(0, m_points - _charges * ratio);
		m_windowStart = _absoluteTick;
		m_windowEnd = _absoluteTick + data.GetAbilityWindowLength(_charges);
		onChanged?.Invoke();
	}

#if UNITY_EDITOR
	public void DebugFill ()
	{
		m_points = MaxPoints;
		onChanged?.Invoke();
	}
#endif

	public int PredictChargesAt ( IEnumerable<TurnManager.RecordedAction> _queue, int _tick, Func<int, int> _toAbsoluteTick )
	{
		int points = m_points;
		foreach (TurnManager.RecordedAction recordedAction in _queue ?? Array.Empty<TurnManager.RecordedAction>())
		{
			AEntityAction action = recordedAction.action;
			if (action.timeAtStart >= _tick)
				break;
			if (!EarnsFrom(action.Data))
				continue;

			int end = Mathf.Min(action.TimeAtEnd, _tick);
			for (int tick = action.timeAtStart; tick < end; tick++)
			{
				if (!IsActiveAt(_toAbsoluteTick(tick)))
					points = Mathf.Min(points + 1, MaxPoints);
			}
		}

		return points / ratio;
	}
}
