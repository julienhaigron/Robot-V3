using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class CompendiumEntryView : MonoBehaviour
{
	[SerializeField] private BaseButton m_button;
	[SerializeField] private Image m_background;
	[SerializeField] private Image m_icon;
	[SerializeField] private TextMeshProUGUI m_nameTMP;
	[SerializeField] private Sprite m_fallbackIcon;
	[SerializeField] private Sprite m_lockedIcon;
	[SerializeField] private Color m_idleColor = new(1f, 1f, 1f, .03f);
	[SerializeField] private Color m_selectedColor = new(.35f, .78f, 1f, .2f);
	[SerializeField] private Color m_nameColor = new(.86f, .9f, .94f, 1f);
	[SerializeField] private Color m_lockedColor = new(.45f, .47f, .58f, 1f);

	public event Action<CompendiumEntryView> onClicked;

	public Compendium.Entry Entry { get; private set; }

	private void Awake ()
	{
		m_button.onClick += () => onClicked?.Invoke(this);
	}

	public void Bind ( Compendium.Entry _entry, bool _isSelected )
	{
		Entry = _entry;
		bool isKnown = _entry.IsDiscovered;
		Sprite icon = !isKnown ? m_lockedIcon : _entry.Icon != null ? _entry.Icon : m_fallbackIcon;
		m_icon.gameObject.SetActive(icon != null);
		m_icon.sprite = icon;
		m_icon.color = isKnown ? _entry.IconColor : m_lockedColor;
		m_nameTMP.text = isKnown ? _entry.Title : LocalizationManager.Instance.Get(LocalizationKey.compendium_locked_name);
		m_nameTMP.color = isKnown ? m_nameColor : m_lockedColor;
		SetSelected(_isSelected);
	}

	public void SetSelected ( bool _isSelected )
	{
		m_background.color = _isSelected ? m_selectedColor : m_idleColor;
	}
}
