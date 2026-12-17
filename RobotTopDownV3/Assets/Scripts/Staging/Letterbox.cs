using UnityEngine;

public class Letterbox : MonoBehaviour
{
	[SerializeField] private RectTransform m_top;
	[SerializeField] private RectTransform m_bottom;
	[SerializeField] private float m_height = 96f;

	public void SetAmount ( float _amount )
	{
		gameObject.SetActive(_amount > 0f);
		m_top.sizeDelta = new Vector2(m_top.sizeDelta.x, m_height * _amount);
		m_bottom.sizeDelta = new Vector2(m_bottom.sizeDelta.x, m_height * _amount);
	}
}
