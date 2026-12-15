using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class UnitRepairRow : MonoBehaviour
{
	[SerializeField] private Image m_icon;
	[SerializeField] private TextMeshProUGUI m_nameTMP;
	[SerializeField] private Image m_factionIcon;
	[SerializeField] private GameObject m_outOfServiceGO;
	[SerializeField] private Image[] m_damagedIcons;
	[SerializeField] private TextMeshProUGUI m_moreDamagedTMP;
	[SerializeField] private TextMeshProUGUI m_necessaryPriceTMP;
	[SerializeField] private TextMeshProUGUI m_fullPriceTMP;
	[SerializeField] private Color m_damagedIconColor = new(.91f, .27f, .24f);

	public void Init ( UnitRepairInfo _info )
	{
		m_icon.sprite = _info.unit.FrameData != null ? _info.unit.FrameData.icon : null;
		m_nameTMP.text = _info.unit.name;
		m_factionIcon.sprite = GameAssets.current.ui.corporationsIcons[_info.unit.GetDominentFaction(out _)];
		m_outOfServiceGO.SetActive(_info.IsOutOfService);

		for (int i = 0; i < m_damagedIcons.Length; i++)
		{
			bool isShown = i < _info.parts.Count;
			m_damagedIcons[i].gameObject.SetActive(isShown);
			if (isShown)
			{
				m_damagedIcons[i].sprite = GameAssets.current.ui.componentIcons[_info.parts[i].Type];
				m_damagedIcons[i].color = m_damagedIconColor;
			}
		}

		int hiddenCount = _info.parts.Count - m_damagedIcons.Length;
		m_moreDamagedTMP.gameObject.SetActive(hiddenCount > 0);
		m_moreDamagedTMP.text = "+" + hiddenCount;

		m_necessaryPriceTMP.text = _info.necessaryPriceText;
		m_fullPriceTMP.text = _info.fullPriceText;
	}
}
