using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class CompendiumActionView : MonoBehaviour
{
	[SerializeField] private TextMeshProUGUI m_headerTMP;
	[SerializeField] private CompendiumActionDiagram m_diagram;
	[SerializeField] private TextMeshProUGUI m_detailsTMP;

	public void Bind ( EntityActionData _action, HashSet<string> _explained )
	{
		m_headerTMP.text = Compendium.ActionHeader(_action);
		m_diagram.Show(_action);
		string details = Compendium.ActionDetails(_action, _explained);
		m_detailsTMP.gameObject.SetActive(!string.IsNullOrEmpty(details));
		m_detailsTMP.text = details;
	}
}
