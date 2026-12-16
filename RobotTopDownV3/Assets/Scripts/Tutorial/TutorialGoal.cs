using System;

public sealed class TutorialGoal
{
	public readonly string key;
	private readonly Func<bool> m_isReached;
	private Func<string[]> m_getZones = Array.Empty<string>;
	private Func<object[]> m_getArguments = Array.Empty<object>;
	private int m_roundBudget;
	private int m_firstRound = -1;

	public string[] Zones => m_getZones();
	public string Sentence => string.Format(LocalizationManager.Instance.Get(key), m_getArguments());
	public string Label => LocalizationManager.Instance.Get(key + "_goal");
	public bool IsOnBoard { get; private set; }
	public bool CanBeAcknowledged { get; private set; }
	public bool IsDone { get; private set; }

	public TutorialGoal ( string _key, Func<bool> _isReached )
	{
		key = _key;
		m_isReached = _isReached;
	}

	public TutorialGoal Frame ( params string[] _zones )
	{
		return Frame(() => _zones);
	}

	public TutorialGoal Frame ( Func<string[]> _getZones )
	{
		m_getZones = _getZones;
		return this;
	}

	public TutorialGoal With ( Func<object[]> _getArguments )
	{
		m_getArguments = _getArguments;
		return this;
	}

	public TutorialGoal OnBoard ()
	{
		IsOnBoard = true;
		return this;
	}

	public TutorialGoal OrAcknowledged ()
	{
		CanBeAcknowledged = true;
		return this;
	}

	public TutorialGoal GivenUpAfter ( int _rounds )
	{
		m_roundBudget = _rounds;
		return this;
	}

	public void Finish ()
	{
		IsDone = true;
	}

	public bool TryReach ()
	{
		if (IsDone || !m_isReached())
			return false;

		Finish();
		return true;
	}

	public bool TryGiveUp ( int _round )
	{
		if (m_firstRound < 0)
			m_firstRound = _round;
		if (m_roundBudget <= 0 || _round - m_firstRound < m_roundBudget)
			return false;

		Finish();
		return true;
	}
}
