using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

public class DamagedSlotDisplay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private Image m_icon;

    private EntityEquipmentData m_component;

	public void Init ( EntityEquipmentData _component, bool _isDamaged, bool _hasSubDamaged )
	{
        m_component = _component;
        m_icon.sprite = _component.icon;
        m_icon.color = _isDamaged ? Color.red : _hasSubDamaged ? Color.yellow : Color.white;
        gameObject.SetActive(true);
    }

    public void Hide ()
	{
        m_component = null;
        gameObject.SetActive(false);
	}

    public void OnPointerEnter ( PointerEventData _eventData )
    {
        ToolTipManager.Instance.ShowComponent(m_component, gameObject);
    }

    public void OnPointerExit ( PointerEventData _eventData )
    {
        if (ToolTipManager.Instance.IsShownFor(gameObject))
            ToolTipManager.Instance.Hide();
    }
}
