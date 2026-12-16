using System.Collections.Generic;

public class TaskManager : SingletonPersistant<TaskManager>
{
    private TaskContext m_context = null;
    public TaskContext Context => m_context;

    private readonly List<TaskSequence> m_activeSequences = new();
    private readonly List<TaskSequence> m_updatedSequences = new();

    public class TaskContext
    {
        public TurnManager Turn;
        public PlayerController Player;
        public UIManager UI;
        public DialogueManager Dialogue;
        public LogConsole Log;
        public GameManager Game;
    }

	private void Start ()
	{
        m_context = new()
        {
            Turn = TurnManager.Instance,
            Player = PlayerController.Instance,
            UI = UIManager.Instance,
            Dialogue = DialogueManager.Instance,
            Log = LogConsole.Instance,
            Game = GameManager.Instance
        };
    }

	private void Update ()
	{
        if (m_context == null || m_context.UI.IsSwitchingPanel)
            return;

		m_updatedSequences.Clear();
		m_updatedSequences.AddRange(m_activeSequences);
		foreach (TaskSequence sequence in m_updatedSequences)
		{
			if (sequence.IsCompleted)
				m_activeSequences.Remove(sequence);
			else
				sequence.Update(m_context);
		}
	}

	public void StartSequence ( TaskSequence _sequence )
	{
        if (!m_activeSequences.Contains(_sequence))
            m_activeSequences.Add(_sequence);
    }

    public void StopAllSequences ()
	{
        foreach (TaskSequence sequence in m_activeSequences)
            sequence.Stop();

        m_activeSequences.Clear();
    }
}
