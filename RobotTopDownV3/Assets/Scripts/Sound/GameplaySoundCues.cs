using UnityEngine;

public class GameplaySoundCues : MonoBehaviour
{
	[SerializeField] private SfxId m_planningStart = SfxId.None;
	[SerializeField] private SfxId m_executionStart = SfxId.None;
	[SerializeField] private SfxId m_tick = SfxId.None;
	[SerializeField] private SfxId m_victory = SfxId.None;
	[SerializeField] private SfxId m_defeat = SfxId.None;
	[SerializeField] private SfxId m_arenaAmbience = SfxId.None;

	private int m_ambienceLoop;

	private void OnEnable ()
	{
		TurnManager.onStartInputPhase += OnPlanningStart;
		TurnManager.onEndInputPhase += OnExecutionStart;
		TurnManager.onNewRoundStart += OnTick;
		TurnManager.onLevelResult += OnLevelResult;
		TurnManager.onEndLevel += StopAmbience;
	}

	private void OnDisable ()
	{
		TurnManager.onStartInputPhase -= OnPlanningStart;
		TurnManager.onEndInputPhase -= OnExecutionStart;
		TurnManager.onNewRoundStart -= OnTick;
		TurnManager.onLevelResult -= OnLevelResult;
		TurnManager.onEndLevel -= StopAmbience;
		StopAmbience();
	}

	private void OnPlanningStart ()
	{
		Play(m_planningStart);
		if (m_ambienceLoop == 0 && SoundManager.Instance != null)
			m_ambienceLoop = SoundManager.Instance.StartLoop(m_arenaAmbience);
	}

	private void OnExecutionStart ()
	{
		Play(m_executionStart);
	}

	private void OnTick ()
	{
		Play(m_tick);
	}

	private void OnLevelResult ( EndLevelPopup.GameResult _result )
	{
		StopAmbience();
		Play(_result == EndLevelPopup.GameResult.Win ? m_victory : _result == EndLevelPopup.GameResult.Loose ? m_defeat : SfxId.None);
	}

	private void StopAmbience ()
	{
		if (m_ambienceLoop != 0 && SoundManager.Instance != null)
			SoundManager.Instance.StopLoop(m_ambienceLoop);
		m_ambienceLoop = 0;
	}

	private static void Play ( SfxId _id )
	{
		if (_id != SfxId.None && SoundManager.Instance != null)
			SoundManager.Instance.Play(_id);
	}
}
