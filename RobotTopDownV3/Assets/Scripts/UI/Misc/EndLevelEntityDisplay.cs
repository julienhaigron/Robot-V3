using UnityEngine;
using TMPro;
using System.Collections.Generic;

public class EndLevelEntityDisplay : MonoBehaviour
{
	[SerializeField] private TextMeshProUGUI m_nameTMP;
	[SerializeField] private DamagedSlotDisplay[] m_componentDisplays;

	public void Init ( EntitySavedData _data, List<GameDatas.PlayerSave.Component> _damagedComponent )
	{
		m_nameTMP.text = _data.name;

		for(int i = 0; i < m_componentDisplays.Length; i++)
		{
			if (_damagedComponent.Count <= i)
				m_componentDisplays[i].Hide();
			else
				m_componentDisplays[i].Init(_damagedComponent[i].GetData<EntityEquipmentData>(), true, false);
		}

	}

	public void Show ()
	{
		gameObject.SetActive(true);
	}

	public void Hide ()
	{
		gameObject.SetActive(false);
	}
}
