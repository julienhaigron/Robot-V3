using UnityEngine;
using UnityEngine.EventSystems;

public class ToolTipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [TextArea, SerializeField] string m_tooltipTitle;
    [TextArea, SerializeField] string m_tooltipDescription;

    private Sprite m_icon;
    private Color? m_accent;
    private EntityEquipmentData m_component;
    private EntityActionData m_action;
    private ReactorEquipmentData m_reactor;

    public void Init ( string _title, string _description, Sprite _icon = null, Color? _accent = null )
	{
        m_tooltipTitle = _title;
        m_tooltipDescription = _description;
        m_icon = _icon;
        m_accent = _accent;
        m_component = null;
        m_action = null;
    }

    public void InitComponent ( EntityEquipmentData _component )
    {
        m_component = _component;
        m_action = null;
    }

    public void InitAction ( EntityActionData _action, ReactorEquipmentData _reactor = null )
    {
        m_action = _action;
        m_reactor = _reactor;
        m_component = null;
    }

    public void OnPointerEnter ( PointerEventData eventData )
    {
        if (m_action != null)
            ToolTipManager.Instance.ShowAction(new ActionTooltipContent(m_action, null, null, m_reactor), gameObject);
        else if (m_component != null)
            ToolTipManager.Instance.ShowComponent(m_component, gameObject);
        else
            ToolTipManager.Instance.Show(m_tooltipTitle, m_tooltipDescription, gameObject, m_icon, m_accent);
    }

    public void OnPointerExit ( PointerEventData eventData )
    {
        ToolTipManager.Instance.Hide();
    }
}
