using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class RepareUnitDisplay : GestureDisplay
{
	public static System.Action<RepareUnitDisplay> onDisplayHovered;

	[Header("Row (inventory)")]
	[SerializeField] private UnitRepairRow m_row;

	[Header("Compact (slot, drag)")]
	[SerializeField] private GameObject m_compactRoot;
	[SerializeField] private Image m_compactOutline;
	[SerializeField] private Image m_compactIcon;
	[SerializeField] private TextMeshProUGUI m_compactNameTMP;
	[SerializeField] private GameObject m_compactDamagedGO;
	[SerializeField] private Vector2 m_compactSize = new(100f, 100f);

	private EntitySavedData m_savedData;
	public EntitySavedData SavedData => m_savedData;

	public override object Content => m_savedData;
	public override bool IsPlaceholder => m_savedData == null;

	public void Init ( EntitySavedData _unitSavedData )
	{
		m_savedData = _unitSavedData;
		Refresh();
		ApplyLayout();
	}

	private void Refresh ()
	{
		UnitRepairInfo info = new(m_savedData);
		m_row.Init(info);
		m_compactIcon.sprite = m_savedData.FrameData != null ? m_savedData.FrameData.icon : null;
		m_compactNameTMP.text = m_savedData.name;
		m_compactDamagedGO.SetActive(info.parts.Count > 0);
	}

	private void OnTransformParentChanged ()
	{
		ApplyLayout();
	}

	private void ApplyLayout ()
	{
		bool isCompact = GetComponentInParent<RepareUnitDisplayGrid>(true) == null;
		m_row.gameObject.SetActive(!isCompact);
		m_compactRoot.SetActive(isCompact);
		m_compactOutline.enabled = GetComponentInParent<RepareUnitSlot>(true) == null;
		if (isCompact)
			((RectTransform)transform).sizeDelta = m_compactSize;
	}

	protected override void OnHoverChanged ( bool _isHovered )
	{
		if (_isHovered)
			onDisplayHovered?.Invoke(this);
	}
}
