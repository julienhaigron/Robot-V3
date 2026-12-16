using System;

public abstract class Task
{
	public Action<Task> onCompleted;

	public string Description { get; }
	public bool IsCompleted { get; private set; }
	public bool IsPerforming { get; private set; }

	private readonly Func<TaskManager.TaskContext, bool> m_startPredicate;
	private Func<TaskManager.TaskContext, bool> m_skipPredicate;

	protected Task ( string _description, Func<TaskManager.TaskContext, bool> _startPredicate )
	{
		Description = _description;
		m_startPredicate = _startPredicate;
	}

	public Task SetSkipPredicate ( Func<TaskManager.TaskContext, bool> _skipPredicate )
	{
		m_skipPredicate = _skipPredicate;
		return this;
	}

	public Task SetSkipPredicateWhilePerforming ( Func<TaskManager.TaskContext, bool> _skipPredicate )
	{
		return SetSkipPredicate(( _context ) => IsPerforming && _skipPredicate(_context));
	}

	public bool TrySkip ( TaskManager.TaskContext _context )
	{
		if (IsCompleted || m_skipPredicate == null || !m_skipPredicate(_context))
			return false;

		Complete();
		return true;
	}

	public bool TryStart ( TaskManager.TaskContext _context )
	{
		if (TrySkip(_context) || (m_startPredicate != null && !m_startPredicate(_context)))
			return false;

		IsPerforming = true;
		OnStart(_context);
		return true;
	}

	protected abstract void OnStart ( TaskManager.TaskContext _context );

	protected void Complete ()
	{
		if (IsCompleted)
			return;

		IsCompleted = true;
		Stop();
		onCompleted?.Invoke(this);
	}

	public void Stop ()
	{
		if (!IsPerforming)
			return;

		IsPerforming = false;
		OnStop();
	}

	protected virtual void OnStop ()
	{

	}
}
