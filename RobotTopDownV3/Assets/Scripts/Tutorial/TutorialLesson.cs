using System;
using System.Collections.Generic;

public enum TutorialSpeaker { Ida, Vox, Zenith, Tip }

public sealed class TutorialLesson
{
	public readonly struct Line
	{
		public readonly TutorialSpeaker speaker;
		public readonly string key;

		public Line ( TutorialSpeaker _speaker, string _key )
		{
			speaker = _speaker;
			key = _key;
		}
	}

	public readonly string id;
	public readonly Func<bool> isOpen;
	public readonly List<TutorialGoal> goals = new();
	private readonly Queue<Line> m_lines = new();

	public LocalizationKey? Rule { get; private set; }
	public Line? CurrentLine => m_lines.Count > 0 ? m_lines.Peek() : null;
	public TutorialGoal CurrentGoal => goals.Find(goal => !goal.IsDone);

	public TutorialLesson ( string _id, Func<bool> _isOpen )
	{
		id = _id;
		isOpen = _isOpen;
	}

	public TutorialLesson Say ( TutorialSpeaker _speaker, string _line )
	{
		m_lines.Enqueue(new Line(_speaker, "tuto/" + id + "_" + _line));
		return this;
	}

	public TutorialLesson About ( LocalizationKey _rule )
	{
		Rule = _rule;
		return this;
	}

	public TutorialLesson Then ( string _goal, Func<bool> _isReached, Action<TutorialGoal> _setup = null )
	{
		TutorialGoal goal = new("tuto/" + id + "_" + _goal, _isReached);
		_setup?.Invoke(goal);
		goals.Add(goal);
		return this;
	}

	public void NextLine ()
	{
		m_lines.Dequeue();
	}

	public bool Refresh ( int _round )
	{
		bool didChange = false;
		foreach (TutorialGoal goal in goals)
			didChange |= goal.TryReach();

		return didChange | (m_lines.Count == 0 && CurrentGoal is { } current && current.TryGiveUp(_round));
	}
}
