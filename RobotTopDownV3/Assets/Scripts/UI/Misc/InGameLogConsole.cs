using UnityEngine;
using System.Collections.Generic;
using TMPro;
using UnityEngine.UI;
using DG.Tweening;

public class InGameLogConsole : MonoBehaviour
{
	public enum LogFilter { All, Mine, Enemies, Important }

	[System.Serializable]
	private struct FilterTab
	{
		public LogFilter filter;
		public BaseButton button;
		public TextMeshProUGUI label;
		public GameObject underline;
	}

	[SerializeField] private RectTransform m_consoleParent;
	//[SerializeField] private TextMeshProUGUI m_consoleTMP;
	[SerializeField] private ScrollRect m_scrollRect;
	[SerializeField] private BaseButton m_toggleDisplayConsoleBtn;
	[SerializeField] private float m_consoleExpandedXPos = 400f;
	[SerializeField] private float m_consoleCollapsedXPos = 80f;
	[SerializeField] private float m_duration = 0.3f;
	[SerializeField] private List<LogConsole.LogEventType> m_visibleEventType;
	
	[SerializeField] private PoolData m_logTmpPoolData;
	[SerializeField] private Transform m_content;
	[SerializeField] private int m_maxVisibleLogs = 150;
	[SerializeField] private FilterTab[] m_filterTabs;
	[SerializeField] private Color m_tabSelectedColor = Color.white;
	[SerializeField] private Color m_tabIdleColor = new(.5f, .52f, .62f, 1f);

	private LogFilter m_filter = LogFilter.All;

	private readonly Queue<LogPoolElement> m_visibleLogs = new();
	private readonly HashSet<LogConsole.LogEventType> m_highlightedEventTypes = new();

	private bool m_isConsoleExpanded = true;
	private Tween m_currentToggleConsoleBtnTween;
	public Tween CurrentToggleConsoleBtnTween => m_currentToggleConsoleBtnTween;

	private void Awake ()
	{
		TurnManager.onEndLevel += OnEndLevel;
		LogConsole.onLogAdded += OnLogAdded;
		m_toggleDisplayConsoleBtn.onClick += OnClickToggleDisplayConsoleBtn;
		foreach (FilterTab tab in m_filterTabs)
		{
			LogFilter filter = tab.filter;
			tab.button.onClick += () => SetFilter(filter);
		}
		RefreshTabs();
	}

	private void OnDestroy ()
	{
		TurnManager.onEndLevel -= OnEndLevel;
		m_toggleDisplayConsoleBtn.onClick -= OnClickToggleDisplayConsoleBtn;
		LogConsole.onLogAdded -= OnLogAdded;
	}

	/*private void OnLogAdded ( LogConsole.Log _newLog )
	{
		//todo : use this
		//LogPoolElement logElem = ObjectsPooling.GetElement(m_logTmpPoolData) as LogPoolElement;
		//logElem.Init("content");
		
		if (m_visibleEventType.Contains(_newLog.eventType))
			m_consoleTMP.text += _newLog.ToString();
	}*/
	public void Init ()
	{
		ClearVisibleLogs();
		m_highlightedEventTypes.Clear();
		LogConsole.Clear();
	}

	private void OnLogAdded ( LogConsole.Log _newLog )
	{
		if (!IsShown(_newLog))
			return;

		AddElement(_newLog);
		LayoutRebuilder.MarkLayoutForRebuild(m_content as RectTransform);
		m_scrollRect.verticalNormalizedPosition = 0f;
	}

	private bool IsShown ( LogConsole.Log _log )
	{
		if (_log.weight == LogConsole.LogWeight.Detail)
			return false;
		if (_log.eventType == LogConsole.LogEventType.Round)
			return true;
		if (_log.side == LogConsole.LogSide.Neutral && _log.weight != LogConsole.LogWeight.Important && !m_visibleEventType.Contains(_log.eventType))
			return false;

		return m_filter switch
		{
			LogFilter.Mine => _log.side == LogConsole.LogSide.Ally,
			LogFilter.Enemies => _log.side == LogConsole.LogSide.Enemy,
			LogFilter.Important => _log.weight == LogConsole.LogWeight.Important || _log.eventType == LogConsole.LogEventType.Death,
			_ => true
		};
	}

	public void SetFilter ( LogFilter _filter )
	{
		if (m_filter == _filter)
			return;

		m_filter = _filter;
		RefreshTabs();
		ClearVisibleLogs();
		List<LogConsole.Log> shown = LogConsole.Instance.AllLogs.FindAll(IsShown);
		for (int i = Mathf.Max(0, shown.Count - m_maxVisibleLogs); i < shown.Count; i++)
			AddElement(shown[i]);

		LayoutRebuilder.MarkLayoutForRebuild(m_content as RectTransform);
		m_scrollRect.verticalNormalizedPosition = 0f;
	}

	private void RefreshTabs ()
	{
		foreach (FilterTab tab in m_filterTabs)
		{
			bool isSelected = tab.filter == m_filter;
			tab.label.color = isSelected ? m_tabSelectedColor : m_tabIdleColor;
			if (tab.underline != null)
				tab.underline.SetActive(isSelected);
		}
	}

	private void AddElement ( LogConsole.Log _newLog )
	{
		LogPoolElement elem = ObjectsPooling.GetElement(m_logTmpPoolData) as LogPoolElement;
		elem.transform.SetParent(m_content, false);
		elem.transform.SetAsLastSibling();
		elem.Init(_newLog, m_highlightedEventTypes.Contains(_newLog.eventType));
		m_visibleLogs.Enqueue(elem);

		if (m_visibleLogs.Count > m_maxVisibleLogs)
		{
			LogPoolElement oldest = m_visibleLogs.Dequeue();
			oldest.Discard();
		}
	}

	public void SetEventTypeHighlighted ( LogConsole.LogEventType _eventType, bool _isHighlighted )
	{
		bool didChange = _isHighlighted ? m_highlightedEventTypes.Add(_eventType) : m_highlightedEventTypes.Remove(_eventType);
		if (!didChange)
			return;

		foreach (LogPoolElement elem in m_visibleLogs)
		{
			if (elem.EventType == _eventType)
				elem.SetHighlighted(_isHighlighted);
		}

		LayoutRebuilder.MarkLayoutForRebuild(m_content as RectTransform);
	}

	private void OnEndLevel ()
	{
		ClearVisibleLogs();
	}

	private void ClearVisibleLogs ()
	{
		while (m_visibleLogs.Count > 0)
			m_visibleLogs.Dequeue().Discard();
	}

	public void SetConsoleVisibility ( bool _isVisible )
	{
		if (m_isConsoleExpanded == _isVisible)
			return;

		m_isConsoleExpanded = _isVisible;
		m_toggleDisplayConsoleBtn.SetVisible(!m_isConsoleExpanded || PlayerController.Instance.SelectedEntity != null, true);
		float targetXPos = m_isConsoleExpanded ? m_consoleExpandedXPos : m_consoleCollapsedXPos;

		m_currentToggleConsoleBtnTween?.Kill();
		m_currentToggleConsoleBtnTween = m_consoleParent.DOAnchorPos(new Vector2(targetXPos, m_consoleParent.anchoredPosition.y), m_duration)
			.SetEase(Ease.OutCubic);
	}

	private void OnClickToggleDisplayConsoleBtn ()
	{
		SetConsoleVisibility(!m_isConsoleExpanded);
	}
}
