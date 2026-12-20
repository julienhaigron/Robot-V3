using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SponsorSquadUnitRow : MonoBehaviour
{
	[SerializeField] private Image m_icon;
	[SerializeField] private Image m_factionIcon;
	[SerializeField] private TextMeshProUGUI m_nameTMP;
	[SerializeField] private TextMeshProUGUI m_energyTMP;

	public void Init ( UnitPreset _unit, string _name )
	{
		gameObject.SetActive(_unit != null);
		if (_unit == null)
			return;

		m_icon.sprite = _unit.icon != null ? _unit.icon : _unit.frame.icon;
		m_factionIcon.sprite = GameAssets.current.ui.corporationsIcons[_unit.frame.faction];
		m_nameTMP.text = _name;
		m_energyTMP.text = _unit.GetEnergyCost().ToString();
	}
}
