using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Sirenix.OdinInspector;

public class BuildingBtn : MonoBehaviour
{
	[SerializeField] private BaseButton m_openPanelBtn;
	[SerializeField] private TextMeshProUGUI m_levelTMP;

	private HubManager.Building m_building;

	public void Init ( HubManager.Building _building )
	{
		m_building = _building;
		m_openPanelBtn.onClick += OnClickOpenPanel;
	}

	public void SetLevel ( int _upgradeLevel )
	{
		m_levelTMP.text = _upgradeLevel.ToString();
	}

	private void OnClickOpenPanel ()
	{
		HubManager.OpenBuildingPanel(m_building);
	}

	public void RefreshInteractability ()
	{
		m_openPanelBtn.SetInteractability(HubManager.IsBuildingOpen(m_building));
	}

}
