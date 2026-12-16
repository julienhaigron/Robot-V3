using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public class LogPoolElement : PoolElement, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
	public static System.Action onAnyDetailsShown;

	[SerializeField] private TextMeshProUGUI m_text;
	[SerializeField] private LayoutElement m_layoutElement;
	[SerializeField] private GameObject m_detailMarker;
	[SerializeField] private GameObject m_hover;
	[SerializeField] private Image m_hoverBar;

	private LogConsole.LogDetails m_details;

	public void Init ( LogConsole.Log _log )
	{
		m_details = _log.details;
		m_text.SetText(_log.Format(false));
		m_detailMarker.SetActive(m_details != null);
		m_hoverBar.color = GameConfig.current.meta.colorsPerType[_log.eventType];
		m_hover.SetActive(false);
		RefreshPreferredHeight();
	}

	public void OnPointerEnter ( PointerEventData _eventData )
	{
		if (m_details == null)
			return;

		m_hover.SetActive(true);
		ToolTipManager.Instance.ShowLog(m_details, gameObject);
		onAnyDetailsShown?.Invoke();
	}

	public void OnPointerExit ( PointerEventData _eventData )
	{
		Unhover();
	}

	public void OnPointerClick ( PointerEventData _eventData )
	{
		if (m_details != null && _eventData.button == PointerEventData.InputButton.Left)
			ToolTipManager.Instance.TogglePin(m_details);
	}

	private void OnDisable ()
	{
		Unhover();
	}

	private void Unhover ()
	{
		m_hover.SetActive(false);
		ToolTipManager tooltips = ToolTipManager.Instance;
		if (tooltips != null)
			tooltips.HideLog(gameObject);
	}

	private void RefreshPreferredHeight ()
	{
		m_text.ForceMeshUpdate();
		m_layoutElement.preferredHeight = m_text.GetPreferredValues().y + 8f;
	}
}
