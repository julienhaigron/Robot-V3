using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class LogConsole : SingletonPersistant<LogConsole>
{
	public enum LogSide { Neutral, Ally, Enemy }
	public enum LogWeight { Detail, Normal, Important }

	[Header("Palette")]
	[SerializeField] private Color m_textColor = new(.8f, .83f, .9f, 1f);
	[SerializeField] private Color m_allyColor = new(.43f, .76f, 1f, 1f);
	[SerializeField] private Color m_enemyColor = new(1f, .5f, .44f, 1f);
	[SerializeField] private Color m_actionColor = new(1f, .89f, .62f, 1f);
	[SerializeField] private Color m_valueColor = Color.white;
	[SerializeField] private Color m_mutedColor = new(.5f, .52f, .62f, 1f);

	public static System.Action<Log> onLogAdded;
	public static System.Action onCleared;

	private List<Log> m_allLogs = new();
	public List<Log> AllLogs => m_allLogs;

	private Dictionary<LogEventType, List<Log>> m_logs = new();
	public Dictionary<LogEventType, List<Log>> Logs => m_logs;

	private Dictionary<string, LogDetails> m_logsDetails = new();
	public Dictionary<string, LogDetails> LogsDetails => m_logsDetails;

	private readonly HashSet<LogCard.Kind> m_loggedCardKinds = new();
	public bool HasLoggedCard ( LogCard.Kind _kind ) => m_loggedCardKinds.Contains(_kind);

	private int m_counter = 0;
	public int Counter
	{
		get
		{
			return m_counter;
		}
		set
		{
			m_counter = value;
		}
	}

	public enum LogEventType { PreGame, InputPhase, AICheck, ActionResolution, ActionConflict, DebugSys, AttackRoll, Damage, Status, UseWeapon, UseTool, Death, Round }

	public class LogDetails
	{
		public readonly string ID;
		public readonly LogCard card;

		public LogDetails ( LogCard _card )
		{
			ID = "log_" + Instance.Counter++;
			card = _card;
		}
	}

	public static void Clear ()
	{
		Instance.m_allLogs.Clear();
		Instance.m_logs.Clear();
		Instance.m_logsDetails.Clear();
		Instance.m_loggedCardKinds.Clear();
		onCleared?.Invoke();
	}

	public static LogSide SideOf ( Entity _entity )
	{
		return _entity == null || GameManager.Instance == null ? LogSide.Neutral
			: _entity.IsAlliedTo(GameManager.Instance.PlayerID) ? LogSide.Ally : LogSide.Enemy;
	}

	public static string Paint ( string _text, Color _color )
	{
		return "<color=#" + ColorUtility.ToHtmlStringRGB(_color) + ">" + _text + "</color>";
	}

	public static string Unit ( Entity _entity )
	{
		return _entity == null ? string.Empty : Paint(_entity.Data.name, SideOf(_entity) == LogSide.Ally ? Instance.m_allyColor : Instance.m_enemyColor);
	}

	public static string ActionName ( string _name )
	{
		return Paint(_name, Instance.m_actionColor);
	}

	public static string Value ( object _value )
	{
		return "<b>" + Paint(_value.ToString(), Instance.m_valueColor) + "</b>";
	}

	public static string Status ( AEntityStatus _status )
	{
		return _status == null ? string.Empty : Paint(_status.GetLocalizedName(), _status.color);
	}

	public static string Muted ( string _text )
	{
		return Paint(_text, Instance.m_mutedColor);
	}

	public static void AddLog ( string _message, LogEventType _eventType, LogDetails _details = null, Entity _actor = null, LogWeight _weight = LogWeight.Normal )
	{
		Log newLog = new Log(_message, _eventType, _details, SideOf(_actor), _weight);
		Instance.Counter++;

		if (!Instance.Logs.ContainsKey(_eventType))
			Instance.Logs.Add(_eventType, new());

		Instance.Logs[_eventType].Add(newLog);
		Instance.AllLogs.Add(newLog);
		if (_details != null)
		{
			if (Instance.LogsDetails.ContainsKey(_details.ID))
				Instance.LogsDetails[_details.ID] = _details;
			else
				Instance.LogsDetails.Add(_details.ID, _details);

			Instance.m_loggedCardKinds.Add(_details.card.kind);
			foreach (LogCard step in _details.card.steps)
				Instance.m_loggedCardKinds.Add(step.kind);
		}

		onLogAdded?.Invoke(newLog);
	}

	[System.Serializable]
	public class Log
	{
		public string message;
		public LogEventType eventType;
		public System.DateTime recordTime;
		public LogDetails details;
		public LogSide side;
		public LogWeight weight;

		public Log(string _message, LogEventType _eventType, LogDetails _details = null, LogSide _side = LogSide.Neutral, LogWeight _weight = LogWeight.Normal )
		{
			message = _message;
			eventType = _eventType;
			recordTime = System.DateTime.Now;
			details = _details;
			side = _side;
			weight = _weight;
		}

		public override string ToString ()
		{
			return Format(true);
		}

		public string Format ( bool _isDebug )
		{
			if (!_isDebug)
				return eventType == LogEventType.Round ? "<align=center>" + Muted(message) + "</align>" : Paint(message, Instance.m_textColor);

			string colored = Paint(message, GameConfig.current.meta.colorsPerType[eventType]);
			if (eventType == LogEventType.Round)
				return "<align=center>" + colored + "</align>\n";
			return details == null ? "- " + eventType + ": " + colored + "\n" : "- <link=" + details.ID + ">" + colored + "</link>\n";
		}
	}

}
