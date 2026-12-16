using UnityEngine;
using TMPro;
using Unity.Netcode;

public class OnlineMatchPopup : AUIPopup
{
	[Header("General")]
	[SerializeField] private TextMeshProUGUI m_titleTMP;
	[SerializeField] private TextMeshProUGUI m_descriptionTMP;
	[SerializeField] private BaseButton m_continueBtn;

	private int m_disconnectedPlayerIndex;
	private bool m_isLocalDisconnection;
	private float m_remainingTime;
	private bool m_isCountingDown;

	private void Awake ()
	{
		m_continueBtn.onClick += OnClickContinue;
	}

	private void OnDestroy ()
	{
		m_continueBtn.onClick -= OnClickContinue;
	}

	public void ShowDisconnection ( int _disconnectedPlayerIndex, float _waitDuration )
	{
		m_disconnectedPlayerIndex = _disconnectedPlayerIndex;
		m_isLocalDisconnection = false;

		StartCountdown(_waitDuration);
	}

	public void ShowLocalDisconnection ( float _waitDuration )
	{
		m_isLocalDisconnection = true;

		StartCountdown(_waitDuration);
	}

	public void ShowResult ( EndLevelPopup.GameResult _result )
	{
		m_isCountingDown = false;
		SetResultVisible(true);
		m_titleTMP.text = Get(_result == EndLevelPopup.GameResult.Win ? LocalizationKey.endlevel_victory
			: _result == EndLevelPopup.GameResult.Draw ? LocalizationKey.endlevel_draw : LocalizationKey.endlevel_defeat);

		NetworkManager network = NetworkManager.Singleton;
		m_descriptionTMP.text = !network.IsConnectedClient ? Get(LocalizationKey.disconnection_local)
			: network.IsServer && network.ConnectedClientsIds.Count < 2 ? Get(LocalizationKey.multiplayer_opponent_left) : string.Empty;
	}

	private void StartCountdown ( float _waitDuration )
	{
		m_remainingTime = _waitDuration;
		m_isCountingDown = true;
		SetResultVisible(false);

		RefreshText();
	}

	private void SetResultVisible ( bool _isVisible )
	{
		m_titleTMP.gameObject.SetActive(_isVisible);
		m_continueBtn.gameObject.SetActive(_isVisible);
	}

	//The pause runs on timeScale 0, so the countdown reads unscaled time.
	private void Update ()
	{
		if (!m_isCountingDown)
			return;

		m_remainingTime = Mathf.Max(0f, m_remainingTime - Time.unscaledDeltaTime);
		m_isCountingDown = m_remainingTime > 0f;

		RefreshText();
	}

	private void RefreshText ()
	{
		string cause = m_isLocalDisconnection
			? Get(LocalizationKey.disconnection_local)
			: string.Format(Get(LocalizationKey.disconnection_player), m_disconnectedPlayerIndex + 1);

		m_descriptionTMP.text = string.Format(Get(LocalizationKey.disconnection_waiting), cause, Mathf.CeilToInt(m_remainingTime));
	}

	private static string Get ( LocalizationKey _key )
	{
		return LocalizationManager.Instance.Get(_key);
	}

	private void OnClickContinue ()
	{
		Close();
		NetworkedGameManager.Instance.LeaveSession();
		GameManager.Instance.GoToStartScreen();
	}
}
