using System;
using System.Collections.Generic;

public class EndTurnRecapPopup : AConfirmPopup
{
	private Action m_onConfirm;
	private Action m_onCancel;

	public void Init ( string _recap, Action _onConfirm, Action _onCancel )
	{
		m_descriptionTMP.text = _recap;
		m_onConfirm = _onConfirm;
		m_onCancel = _onCancel;
		m_confirmBtn.SetVisible(_onConfirm != null, true);
	}

	public static bool TryBuildRecap ( out string _recap, out Entity _missingTargetUnit )
	{
		LocalizationManager localization = LocalizationManager.Instance;
		TurnManager turns = TurnManager.Instance;
		List<string> missingTargets = new();
		List<string> idleUnits = new();
		List<string> waitingUnits = new();
		_missingTargetUnit = null;

		foreach (Entity entity in GameManager.Instance.PlayersEntityAnchor[GameManager.Instance.PlayerID].Entities)
		{
			if (entity == null || entity.Equipment.IsDead)
				continue;

			if (turns.HasActionMissingTarget(entity.ID))
			{
				_missingTargetUnit ??= entity;
				missingTargets.Add(entity.Data.name);
			}

			int remainingTokens = turns.RemainingActionToken.TryGetValue(entity.ID, out int tokens) ? tokens : 0;
			if (remainingTokens <= 0 || entity.DefaultState != Entity.EntityState.NoAIChange)
				continue;

			bool hasOrders = turns.RecordedActions.TryGetValue(entity.ID, out Queue<TurnManager.RecordedAction> queue) && queue != null && queue.Count > 0;
			if (hasOrders)
				waitingUnits.Add(entity.Data.name + " (" + remainingTokens + ")");
			else
				idleUnits.Add(entity.Data.name);
		}

		List<string> lines = new();
		if (missingTargets.Count > 0)
		{
			lines.Add(string.Format(localization.Get(LocalizationKey.end_turn_missing_target), string.Join(", ", missingTargets)));
			lines.Add(localization.Get(LocalizationKey.end_turn_missing_target_block));
		}
		if (idleUnits.Count > 0)
			lines.Add(string.Format(localization.Get(LocalizationKey.end_turn_no_orders), string.Join(", ", idleUnits)));
		if (waitingUnits.Count > 0)
			lines.Add(string.Format(localization.Get(LocalizationKey.end_turn_empty_ticks), string.Join(", ", waitingUnits)));

		_recap = string.Join("\n", lines);
		return missingTargets.Count > 0 || idleUnits.Count > 0;
	}

	protected override void OnClickConfirm ()
	{
		Action onConfirm = m_onConfirm;
		Clear();
		Close(_instant: true);
		onConfirm?.Invoke();
	}

	protected override void OnClickCancel ()
	{
		Action onCancel = m_onCancel;
		Clear();
		base.OnClickCancel();
		onCancel?.Invoke();
	}

	private void Clear ()
	{
		m_onConfirm = null;
		m_onCancel = null;
	}
}
