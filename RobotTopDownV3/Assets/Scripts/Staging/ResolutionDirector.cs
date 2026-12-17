using System.Collections.Generic;
using System.Linq;
using Sirenix.OdinInspector;
using UnityEngine;

public class ResolutionDirector : MonoBehaviour
{
	[SerializeField] private CloseUpWindow m_window;
	[SerializeField] private float m_holdDuration = 1.75f;

	[Title("Destruction")]
	[SerializeField] private float m_killHoldDuration = 1.25f;
	[SerializeField] private float m_killTimeout = 3f;
	[SerializeField, Range(.05f, 1f)] private float m_slowMotionScale = .2f;
	[SerializeField] private float m_slowMotionDuration = .65f;
	[SerializeField] private float m_slowMotionRelease = .2f;

	[Title("Shake")]
	[SerializeField] private float m_shakePerDamage = .005f;
	[SerializeField] private float m_maxHitShake = .12f;
	[SerializeField] private float m_killShake = .16f;

	[Title("Choice of the strike to show")]
	[SerializeField] private float m_killWeight = 200f;
	[SerializeField] private float m_allyVictimWeight = 6f;
	[SerializeField] private float m_allyActorWeight = 4f;
	[SerializeField] private float m_samePairWeight = 6f;

	public static bool IsShowingKill { get; private set; }

	private ForecastStrike m_shown;
	private bool m_isKillPending;
	private float m_hideTime;
	private float m_slowMotionEnd = -1f;

	private void Awake ()
	{
		TurnManager.onNewRoundStart += OnTickStart;
		TurnManager.onStartInputPhase += OnResolutionOver;
		TurnManager.onEndLevel += OnResolutionOver;
		EntityEquipmentPlugin.onAnyEntityDeath += OnAnyEntityDeath;
		EntityEquipmentPlugin.onAnyEntityDamaged += OnAnyEntityDamaged;
	}

	private void OnDestroy ()
	{
		TurnManager.onNewRoundStart -= OnTickStart;
		TurnManager.onStartInputPhase -= OnResolutionOver;
		TurnManager.onEndLevel -= OnResolutionOver;
		EntityEquipmentPlugin.onAnyEntityDeath -= OnAnyEntityDeath;
		EntityEquipmentPlugin.onAnyEntityDamaged -= OnAnyEntityDamaged;
		IsShowingKill = false;
	}

	private void Update ()
	{
		if (m_shown.victim != null && Time.unscaledTime >= m_hideTime)
			Hide();

		if (m_slowMotionEnd >= 0f)
			RefreshSlowMotion();

		IsShowingKill = m_shown.isKill || m_window.IsExpanded;
	}

	private void OnTickStart ()
	{
		List<ForecastStrike> strikes = TickForecast.ReadStrikes();
		strikes.RemoveAll(strike => !strike.victim.IsShownToLocalPlayer || (!strike.isKill && !strike.actor.IsShownToLocalPlayer));
		if (strikes.Count == 0)
			return;

		ForecastStrike best = strikes.OrderByDescending(GetWeight).First();
		if (m_shown.isKill && !best.isKill && Time.unscaledTime < m_hideTime)
			return;

		m_shown = best;
		m_isKillPending = m_shown.isKill;
		m_hideTime = Time.unscaledTime + (m_shown.isKill ? m_killTimeout : m_holdDuration);
		m_window.Show(m_shown);
		m_window.SetExpanded(m_shown.isKill);
	}

	private float GetWeight ( ForecastStrike _strike )
	{
		int playerID = GameManager.Instance.PlayerID;
		float weight = _strike.damage;
		if (_strike.isKill)
			weight += m_killWeight;
		if (_strike.victim.IsAlliedTo(playerID))
			weight += m_allyVictimWeight;
		if (_strike.actor.IsAlliedTo(playerID))
			weight += m_allyActorWeight;
		if (_strike.actor == m_shown.actor && _strike.victim == m_shown.victim)
			weight += m_samePairWeight;
		return weight;
	}

	private void OnAnyEntityDamaged ( EntityEquipmentPlugin.TakeDamageCallback _hit )
	{
		if (_hit.entityTargeted == m_shown.victim)
			m_window.Shake(Mathf.Min(m_maxHitShake, _hit.damage * m_shakePerDamage));
	}

	private void OnAnyEntityDeath ( Entity _entity )
	{
		if (!_entity.IsShownToLocalPlayer || _entity.IsInvocation)
			return;

		m_slowMotionEnd = Time.unscaledTime + m_slowMotionDuration + m_slowMotionRelease;
		if (!m_isKillPending || _entity != m_shown.victim)
			return;

		m_isKillPending = false;
		m_hideTime = Time.unscaledTime + m_killHoldDuration;
		m_window.Shake(m_killShake);
	}

	private void OnResolutionOver ()
	{
		if (!m_shown.isKill || m_isKillPending)
			Hide();
	}

	private void Hide ()
	{
		m_shown = default;
		m_isKillPending = false;
		m_window.Hide();
	}

	private void RefreshSlowMotion ()
	{
		float remaining = m_slowMotionEnd - Time.unscaledTime;
		SetTimeScale(Mathf.Lerp(1f, m_slowMotionScale, remaining / m_slowMotionRelease));
		if (remaining <= 0f)
			m_slowMotionEnd = -1f;
	}

	private static void SetTimeScale ( float _timeScale )
	{
		if (Time.timeScale > 0f)
			Time.timeScale = _timeScale;
	}
}
