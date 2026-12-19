using System;
using TMPro;
using UnityEngine;

public class CompendiumGroupView : MonoBehaviour
{
	[SerializeField] private BaseButton m_button;
	[SerializeField] private RectTransform m_arrow;
	[SerializeField] private TextMeshProUGUI m_nameTMP;
	[SerializeField] private TextMeshProUGUI m_countTMP;

	public event Action<CompendiumGroupView> onClicked;

	public int Key { get; private set; }

	private void Awake ()
	{
		m_button.onClick += () => onClicked?.Invoke(this);
	}

	public void Bind ( int _key, string _title, int _discovered, int _total, bool _isOpen )
	{
		Key = _key;
		m_nameTMP.text = _title;
		m_countTMP.text = _discovered + " / " + _total;
		m_arrow.localEulerAngles = new Vector3(0f, 0f, _isOpen ? -90f : 0f);
	}
}
