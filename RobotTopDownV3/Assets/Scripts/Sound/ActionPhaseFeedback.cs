using DG.Tweening;
using UnityEngine;

public sealed class ActionPhaseFeedback
{
	public const float ChargeLead = .25f;
	public const float ChargeStartScale = .25f;
	private const float c_chargeCollapse = .08f;

	private int m_chargeSound;
	private PoolElement m_chargeEffect;
	private Tween m_chargeTween;

	public static float ChargeDelay ( float _preparationSeconds, float _soundSeconds )
	{
		return Mathf.Max(0f, _preparationSeconds + ChargeLead - _soundSeconds);
	}

	public void OnTick ( AEntityAction _action )
	{
		EntityActionData data = _action.Data;
		Entity entity = _action.PerformingEntity;
		if (data == null || entity == null || !IsPerceived(entity))
			return;

		SoundManager manager = SoundManager.Instance;
		Vector3 position = entity.transform.position;
		if (_action.lifetime == 0 && manager != null)
			manager.PlayAt(data.onPreparationSFXID, position, data.FindSoundTweak(data.onPreparationSFXID));

		if (_action.lifetime == 0 && _action.preparationDuration > 0)
		{
			float preparation = _action.preparationDuration * GameConfig.current.game.actionDuration;
			if (manager != null)
			{
				ActionSoundTweak chargeTweak = data.FindSoundTweak(data.onChargeSFXID);
				m_chargeSound = manager.PlayOwned(data.onChargeSFXID, position, ChargeDelay(preparation, manager.LengthOf(data.onChargeSFXID, chargeTweak)), chargeTweak);
			}

			StartChargeEffect(_action, data.onPreparationVFXPool, preparation + ChargeLead);
		}

		if (manager != null && _action.cooldownDuration > 0 && _action.lifetime == _action.preparationDuration + _action.actualDuration)
			manager.PlayAt(data.onCooldownSFXID, position, data.FindSoundTweak(data.onCooldownSFXID));
	}

	public void Stop ()
	{
		if (m_chargeSound != 0 && SoundManager.Instance != null)
			SoundManager.Instance.Stop(m_chargeSound);

		m_chargeSound = 0;
		StopChargeEffect();
	}

	private void StartChargeEffect ( AEntityAction _action, PoolData _pool, float _duration )
	{
		Transform launchPoint = LaunchPointOf(_action);
		if (_pool == null || launchPoint == null)
			return;

		StopChargeEffect();
		m_chargeEffect = _pool.Get(launchPoint.position, launchPoint.rotation);
		Transform effect = m_chargeEffect.transform;
		effect.SetParent(launchPoint, true);
		Vector3 full = effect.localScale;
		effect.localScale = full * ChargeStartScale;
		m_chargeTween = DOTween.Sequence()
			.Append(effect.DOScale(full, _duration).SetEase(Ease.InQuad))
			.Append(effect.DOScale(Vector3.zero, c_chargeCollapse).SetEase(Ease.InBack))
			.OnComplete(ReleaseChargeEffect);
	}

	private void StopChargeEffect ()
	{
		if (m_chargeTween != null && m_chargeTween.IsActive())
			m_chargeTween.Kill();

		ReleaseChargeEffect();
	}

	private void ReleaseChargeEffect ()
	{
		m_chargeTween = null;
		PoolElement effect = m_chargeEffect;
		m_chargeEffect = null;
		if (effect != null && effect.gameObject.activeSelf)
			effect.Discard();
	}

	private static Transform LaunchPointOf ( AEntityAction _action )
	{
		EntityEquipmentPlugin equipment = _action.PerformingEntity.Equipment;
		if (string.IsNullOrEmpty(_action.linkedEquipmentId) || equipment == null)
			return null;

		if (equipment.Weapons.TryGetValue(_action.linkedEquipmentId, out Weapon weapon) && weapon != null)
			return weapon.LaunchPoint;

		return equipment.Tools.TryGetValue(_action.linkedEquipmentId, out ToolEquipment tool) && tool != null ? tool.LaunchPoint : null;
	}

	private static bool IsPerceived ( Entity _entity )
	{
		return _entity.IsVisible || GameManager.Instance != null && _entity.IsAlliedTo(GameManager.Instance.PlayerID);
	}
}
