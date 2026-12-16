using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class NewGameForm : MonoBehaviour
{
	public Action<string, bool> onConfirmed;

	[SerializeField] private TMP_InputField m_nameInput;
	[SerializeField] private Toggle m_tutorialsToggle;
	[SerializeField] private GameObject m_noTutorialsWarning;
	[SerializeField] private BaseButton m_startBtn;

	private string PlayerName => m_nameInput.text.Trim();

	private void Awake ()
	{
		m_nameInput.onValueChanged.AddListener(_ => RefreshStartButton());
		m_nameInput.onSubmit.AddListener(_ => Confirm());
		m_tutorialsToggle.onValueChanged.AddListener(OnTutorialsToggled);
		m_startBtn.onClick += Confirm;
	}

	private void OnDestroy ()
	{
		m_startBtn.onClick -= Confirm;
	}

	private void OnEnable ()
	{
		m_nameInput.SetTextWithoutNotify("");
		m_tutorialsToggle.SetIsOnWithoutNotify(true);
		m_noTutorialsWarning.SetActive(false);
		RefreshStartButton();
		m_nameInput.Select();
		m_nameInput.ActivateInputField();
	}

	private void OnTutorialsToggled ( bool _isOn )
	{
		m_noTutorialsWarning.SetActive(!_isOn);
		SoundManager.PlayUISafe(SfxId.None, _config => _isOn ? _config.toggleOn : _config.toggleOff);
	}

	private void RefreshStartButton ()
	{
		m_startBtn.SetInteractability(PlayerName.Length > 0);
	}

	private void Confirm ()
	{
		if (PlayerName.Length > 0)
			onConfirmed?.Invoke(PlayerName, m_tutorialsToggle.isOn);
	}
}
