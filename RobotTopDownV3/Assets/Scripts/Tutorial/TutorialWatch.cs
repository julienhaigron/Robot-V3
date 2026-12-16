using UnityEngine;

public sealed class TutorialWatch
{
	public bool didFlank;
	public bool didMissFromFront;
	public bool didMeetCover;
	public bool didIntercept;
	public bool didHitAlly;
	public bool didLoseUnit;
	public bool didReadLog;

	private Vector3? m_cameraPosition;
	private Quaternion m_cameraRotation;

	public void Listen ()
	{
		LogConsole.onLogAdded += OnLogAdded;
		LogPoolElement.onAnyDetailsShown += OnLogRead;
		EntityEquipmentPlugin.onAnyEntityDamaged += OnEntityDamaged;
		EntityEquipmentPlugin.onAnyEntityDeath += OnEntityDeath;
		LogConsole.onCleared += Reset;
	}

	public void Stop ()
	{
		LogConsole.onLogAdded -= OnLogAdded;
		LogPoolElement.onAnyDetailsShown -= OnLogRead;
		EntityEquipmentPlugin.onAnyEntityDamaged -= OnEntityDamaged;
		EntityEquipmentPlugin.onAnyEntityDeath -= OnEntityDeath;
		LogConsole.onCleared -= Reset;
	}

	private void Reset ()
	{
		didFlank = didMissFromFront = didMeetCover = didIntercept = didHitAlly = didLoseUnit = didReadLog = false;
		m_cameraPosition = null;
	}

	public bool HasCameraMoved ()
	{
		if (!TutorialContext.IsPlanning)
			return false;

		Transform camera = CameraManager.Instance.CameraParent.transform;
		if (m_cameraPosition == null)
		{
			m_cameraPosition = camera.position;
			m_cameraRotation = camera.rotation;
			return false;
		}

		return Vector3.Distance(camera.position, m_cameraPosition.Value) > 1f || Quaternion.Angle(camera.rotation, m_cameraRotation) > 10f;
	}

	private void OnLogRead ()
	{
		didReadLog = true;
	}

	private void OnLogAdded ( LogConsole.Log _log )
	{
		if (_log.side != LogConsole.LogSide.Ally || _log.details == null)
			return;

		foreach (LogCard step in _log.details.card.steps)
		{
			if (step.attackSide == null)
				continue;

			bool isFront = step.attackSide == Tile.TileDirectionType.Front;
			bool hasMissed = step.verdictTone == LogCard.Tone.Down;
			didFlank |= !isFront;
			didMissFromFront |= isFront && hasMissed;
			didMeetCover |= hasMissed && step.hasCover;
			didIntercept |= step.isInterception;
		}
	}

	private void OnEntityDamaged ( EntityEquipmentPlugin.TakeDamageCallback _damageInfo )
	{
		Entity attacker = _damageInfo.entityAttacker, target = _damageInfo.entityTargeted;
		didHitAlly |= attacker != null && target != null && attacker != target && IsMine(attacker) && IsMine(target);
	}

	private void OnEntityDeath ( Entity _entity )
	{
		didLoseUnit |= _entity != null && IsMine(_entity) && !_entity.IsInvocation && !_entity.IsIllusion;
	}

	private static bool IsMine ( Entity _entity )
	{
		return _entity.IsAlliedTo(GameManager.Instance.PlayerID);
	}
}
