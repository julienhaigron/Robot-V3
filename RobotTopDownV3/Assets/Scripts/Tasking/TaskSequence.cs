using System;
using System.Collections.Generic;

public class TaskSequence
{
	public Action<TaskSequence> onCompleted;

	private readonly string m_id;
	public string ID => m_id;

	private readonly List<Task> m_tasks = new();
	public List<Task> Tasks => m_tasks;

	private Func<TaskManager.TaskContext, bool> m_skipPredicate;

	private SerializableDictionary<string, int> Progressions => GameDatas.current.currentPlayerSave.sequencesProgressions;
	private int CurrentTaskIndex => Progressions.TryGetValue(m_id, out int index) ? index : 0;
	private Task CurrentTask => m_tasks[CurrentTaskIndex];

	public bool IsCompleted => CurrentTaskIndex == -1;

	public TaskSequence ( string _id )
	{
		m_id = _id;
	}

	public void Append ( Task _newTask )
	{
		_newTask.onCompleted += OnTaskCompleted;
		m_tasks.Add(_newTask);
	}

	public void SetSkipPredicate ( Func<TaskManager.TaskContext, bool> _skipPredicate )
	{
		m_skipPredicate = _skipPredicate;
	}

	public void Update ( TaskManager.TaskContext _context )
	{
		if (ShouldSkip(_context))
			Complete();
		else if (CurrentTask.IsPerforming)
			CurrentTask.TrySkip(_context);
		else
			CurrentTask.TryStart(_context);
	}

	public bool ShouldSkip ( TaskManager.TaskContext _context )
	{
		return m_skipPredicate != null && m_skipPredicate(_context);
	}

	public void Stop ()
	{
		foreach (Task task in m_tasks)
			task.Stop();
	}

	public void MarkCompleted ()
	{
		Stop();
		foreach (Task task in m_tasks)
		{
			if (task is ManualTask manualTask)
				manualTask.Apply();
		}

		Progressions[m_id] = -1;
	}

	private void Complete ()
	{
		MarkCompleted();
		onCompleted?.Invoke(this);
	}

	private void OnTaskCompleted ( Task _task )
	{
		if (_task == m_tasks[^1])
			Complete();
		else
			Progressions[m_id] = CurrentTaskIndex + 1;
	}
}
