using UnityEngine;
using UnityEngine.EventSystems;

[RequireComponent(typeof(ActionButton))]
public class ActionBarDragHandle : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
{
	private ActionButton m_button;
	private UIEntityActionList m_list;

	private void Awake ()
	{
		m_button = GetComponent<ActionButton>();
		m_list = GetComponentInParent<UIEntityActionList>(true);
	}

	public void OnBeginDrag ( PointerEventData _eventData )
	{
		if (_eventData.button == PointerEventData.InputButton.Left)
			m_list.BeginReorder(m_button);
	}

	public void OnDrag ( PointerEventData _eventData )
	{
		m_list.Reorder(m_button, _eventData);
	}

	public void OnEndDrag ( PointerEventData _eventData )
	{
		m_list.EndReorder(m_button);
	}
}
