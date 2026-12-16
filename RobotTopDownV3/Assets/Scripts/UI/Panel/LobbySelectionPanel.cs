using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public class LobbySelectionPanel : AUIPanel
{
	[SerializeField] private BaseButton m_steamBtn;
	[SerializeField] private BaseButton m_lanBtn;
	[SerializeField] private BaseButton m_searchBtn;
	[SerializeField] private BaseButton m_createLobbyBtn;
	[SerializeField] private BaseButton m_returnBtn;

	[Header("List")]
	[SerializeField] private GameObject m_listRoot;
	[SerializeField] private Transform m_lobbyListContainer;
	[SerializeField] private TextMeshProUGUI m_listMessageTMP;

	[Header("Room")]
	[SerializeField] private GameObject m_roomRoot;
	[SerializeField] private TextMeshProUGUI m_roomStatusTMP;
	[SerializeField] private BaseButton m_inviteBtn;
	[SerializeField] private BaseButton m_cancelBtn;

	private readonly List<LobbyDisplay> m_displays = new();
	private ALobbyService m_lobby;
	private Coroutine m_refreshCR;
	private ALobbyService.Lobby m_pendingInvite;

	private void Awake ()
	{
		m_steamBtn.onClick += OnClickSteam;
		m_lanBtn.onClick += OnClickLan;
		m_searchBtn.onClick += OnClickSearch;
		m_createLobbyBtn.onClick += OnClickCreateLobby;
		m_returnBtn.onClick += OnClickReturn;
		m_inviteBtn.onClick += OnClickInvite;
		m_cancelBtn.onClick += OnClickCancel;
	}

	private void OnDestroy ()
	{
		m_steamBtn.onClick -= OnClickSteam;
		m_lanBtn.onClick -= OnClickLan;
		m_searchBtn.onClick -= OnClickSearch;
		m_createLobbyBtn.onClick -= OnClickCreateLobby;
		m_returnBtn.onClick -= OnClickReturn;
		m_inviteBtn.onClick -= OnClickInvite;
		m_cancelBtn.onClick -= OnClickCancel;
		SelectLobby(null);
	}

	protected override void OnShowStarted ()
	{
		base.OnShowStarted();
		GameManager.Instance.CurrentGameMode = GameManager.GameMode.Online;
		LocalizationManager.onLanguageChanged += RefreshState;
		SelectLobby(NetworkedGameManager.Instance.GetPreferredLobby());
		m_refreshCR = StartCoroutine(RefreshCR());

		if (m_pendingInvite != null)
			JoinFromInvite(m_pendingInvite);
	}

	protected override void OnHideStarted ()
	{
		base.OnHideStarted();
		LocalizationManager.onLanguageChanged -= RefreshState;
		if (m_refreshCR != null)
			StopCoroutine(m_refreshCR);

		m_refreshCR = null;
		SelectLobby(null);
	}

	public void JoinFromInvite ( ALobbyService.Lobby _lobby )
	{
		m_pendingInvite = m_isVisible ? null : _lobby;
		if (!m_isVisible)
			return;

		m_lobby.Leave();
		SelectLobby(NetworkedGameManager.Instance.SteamLobby);
		m_lobby.Join(_lobby);
	}

	private void SelectLobby ( ALobbyService _lobby )
	{
		if (m_lobby == _lobby)
			return;

		if (m_lobby != null)
		{
			m_lobby.onLobbiesChanged -= RefreshList;
			m_lobby.onStateChanged -= RefreshState;
			m_lobby.StopBrowsing();
		}

		m_lobby = _lobby;
		if (_lobby == null)
			return;

		NetworkedGameManager.Instance.CurrentLobby = _lobby;
		_lobby.onLobbiesChanged += RefreshList;
		_lobby.onStateChanged += RefreshState;
		_lobby.RefreshLobbies();
		RefreshState();
	}

	private IEnumerator RefreshCR ()
	{
		WaitForSecondsRealtime interval = new(GameConfig.current.online.lobbyRefreshInterval);
		while (true)
		{
			yield return interval;
			if (m_lobby.State is ALobbyService.LobbyState.Browsing or ALobbyService.LobbyState.Searching)
				m_lobby.RefreshLobbies();
		}
	}

	private void RefreshState ()
	{
		bool isBrowsing = m_lobby.State == ALobbyService.LobbyState.Browsing;
		bool isSteam = m_lobby == NetworkedGameManager.Instance.SteamLobby;

		m_steamBtn.SetInteractability(isBrowsing && !isSteam);
		m_lanBtn.SetInteractability(isBrowsing && isSteam);
		m_searchBtn.SetInteractability(isBrowsing && m_lobby.CanSearch);
		m_createLobbyBtn.SetInteractability(isBrowsing && m_lobby.IsAvailable);

		m_listRoot.SetActive(isBrowsing);
		m_roomRoot.SetActive(!isBrowsing);
		m_inviteBtn.gameObject.SetActive(m_lobby.CanInvite);

		if (isBrowsing)
			RefreshList();
		else
			m_roomStatusTMP.text = LocalizationManager.Instance.Get(m_lobby.State switch
			{
				ALobbyService.LobbyState.Searching => LocalizationKey.multiplayer_searching,
				ALobbyService.LobbyState.Waiting => LocalizationKey.multiplayer_waiting_opponent,
				_ => LocalizationKey.multiplayer_connecting,
			});
	}

	private void RefreshList ()
	{
		IReadOnlyList<ALobbyService.Lobby> lobbies = m_lobby.Lobbies;
		for (int i = 0; i < lobbies.Count; i++)
		{
			if (m_displays.Count <= i)
				m_displays.Add(Instantiate(GameAssets.current.ui.baseLobbyDisplay, m_lobbyListContainer));

			ALobbyService.Lobby lobby = lobbies[i];
			m_displays[i].gameObject.SetActive(true);
			m_displays[i].Setup(lobby.name, () => m_lobby.Join(lobby));
		}

		for (int i = lobbies.Count; i < m_displays.Count; i++)
			m_displays[i].gameObject.SetActive(false);

		bool hasMessage = lobbies.Count == 0 || m_lobby.HasFailed;
		m_listMessageTMP.gameObject.SetActive(hasMessage);
		m_lobbyListContainer.gameObject.SetActive(!hasMessage);
		if (hasMessage)
			m_listMessageTMP.text = LocalizationManager.Instance.Get(!m_lobby.IsAvailable ? LocalizationKey.multiplayer_steam_offline
				: m_lobby.HasFailed ? LocalizationKey.multiplayer_failed : LocalizationKey.lobby_none_found);
	}

	private void OnClickSteam ()
	{
		NetworkedGameManager.Instance.GetPreferredLobby();
		SelectLobby(NetworkedGameManager.Instance.SteamLobby);
	}

	private void OnClickLan ()
	{
		SelectLobby(NetworkedGameManager.Instance.LanLobby);
	}

	private void OnClickSearch ()
	{
		m_lobby.Search();
	}

	private void OnClickCreateLobby ()
	{
		m_lobby.Host(string.Format(LocalizationManager.Instance.Get(LocalizationKey.multiplayer_lobby_name), NetworkedGameManager.GetPlayerName()));
	}

	private void OnClickInvite ()
	{
		m_lobby.Invite();
	}

	private void OnClickCancel ()
	{
		m_lobby.Leave();
		m_lobby.RefreshLobbies();
	}

	private void OnClickReturn ()
	{
		NetworkedGameManager.Instance.LeaveSession();
		UIManager.Instance.OpenPanel<StartMenuPanel>();
	}
}
