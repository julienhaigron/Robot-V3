using System;
using Steamworks;
using UnityEngine;

public class SteamLobbyService : ALobbyService
{
	private const int c_maxPlayers = 2;
	private const string c_gameKey = "game";
	private const string c_gameValue = "RobotTopDown";
	private const string c_versionKey = "version";
	private const string c_searchKey = "search";
	private const string c_nameKey = "name";

	public event Action<Lobby> onInviteAccepted;

	private readonly SteamTransport m_transport;
	private readonly Callback<GameLobbyJoinRequested_t> m_joinRequested;
	private readonly CallResult<LobbyMatchList_t> m_listResult = new();
	private readonly CallResult<LobbyCreated_t> m_createResult = new();
	private readonly CallResult<LobbyEnter_t> m_enterResult = new();
	private CSteamID m_room = CSteamID.Nil;
	private string m_roomName;
	private bool m_isOpeningRoom;

	public override bool IsAvailable => SteamService.IsReady;
	public override bool CanSearch => IsAvailable;
	public override bool CanInvite => State == LobbyState.Waiting && m_room.IsValid();

	public SteamLobbyService ( SteamTransport _transport ) : base(_transport)
	{
		m_transport = _transport;
		m_joinRequested = Callback<GameLobbyJoinRequested_t>.Create(_request => onInviteAccepted?.Invoke(new Lobby(string.Empty, _request.m_steamIDLobby)));
	}

	public override void Dispose ()
	{
		m_joinRequested.Dispose();
		m_listResult.Dispose();
		m_createResult.Dispose();
		m_enterResult.Dispose();
	}

	public override void RefreshLobbies ()
	{
		if (!IsAvailable || IsOpponentInRoom())
			return;

		SteamMatchmaking.AddRequestLobbyListStringFilter(c_gameKey, c_gameValue, ELobbyComparison.k_ELobbyComparisonEqual);
		SteamMatchmaking.AddRequestLobbyListStringFilter(c_versionKey, Application.version, ELobbyComparison.k_ELobbyComparisonEqual);
		SteamMatchmaking.AddRequestLobbyListStringFilter(c_searchKey, GetSearchValue(), ELobbyComparison.k_ELobbyComparisonEqual);
		SteamMatchmaking.AddRequestLobbyListFilterSlotsAvailable(1);
		SteamMatchmaking.AddRequestLobbyListDistanceFilter(ELobbyDistanceFilter.k_ELobbyDistanceFilterWorldwide);
		m_listResult.Set(SteamMatchmaking.RequestLobbyList(), OnLobbiesReceived);
	}

	public override void StopBrowsing ()
	{
		m_listResult.Cancel();
		m_lobbies.Clear();
	}

	public override void LockRoom ()
	{
		if (m_room.IsValid())
			SteamMatchmaking.SetLobbyJoinable(m_room, false);
	}

	public override void Invite ()
	{
		if (CanInvite)
			SteamFriends.ActivateGameOverlayInviteDialog(m_room);
	}

	public override void OnConnectionLost ()
	{
		if (State == LobbyState.Searching)
			CloseRoom();
		else
			base.OnConnectionLost();
	}

	protected override void OpenRoom ( string _name )
	{
		m_roomName = _name;
		m_isOpeningRoom = true;
		m_createResult.Set(SteamMatchmaking.CreateLobby(ELobbyType.k_ELobbyTypePublic, c_maxPlayers), OnRoomCreated);
	}

	protected override void EnterRoom ( Lobby _lobby )
	{
		CloseRoom();
		m_enterResult.Set(SteamMatchmaking.JoinLobby((CSteamID)_lobby.address), OnRoomEntered);
	}

	protected override void CloseRoom ()
	{
		m_createResult.Cancel();
		m_enterResult.Cancel();
		m_isOpeningRoom = false;
		if (m_room.IsValid() && SteamService.IsReady)
			SteamMatchmaking.LeaveLobby(m_room);

		m_room = CSteamID.Nil;
	}

	private string GetSearchValue ()
	{
		return State == LobbyState.Searching ? "1" : "0";
	}

	private bool IsOpponentInRoom ()
	{
		return m_room.IsValid() && SteamMatchmaking.GetNumLobbyMembers(m_room) >= c_maxPlayers;
	}

	private void OnLobbiesReceived ( LobbyMatchList_t _result, bool _hasFailed )
	{
		if (_hasFailed || State is LobbyState.Connecting or LobbyState.Waiting)
			return;

		m_lobbies.Clear();
		for (int i = 0; i < _result.m_nLobbiesMatching; i++)
		{
			CSteamID id = SteamMatchmaking.GetLobbyByIndex(i);
			if (id != m_room)
				m_lobbies.Add(new Lobby(SteamMatchmaking.GetLobbyData(id, c_nameKey), id));
		}

		if (State == LobbyState.Searching)
			EnterBestSearchRoom();
		else
			NotifyLobbiesChanged();
	}

	private void EnterBestSearchRoom ()
	{
		if (m_isOpeningRoom || m_enterResult.IsActive() || IsOpponentInRoom())
			return;

		Lobby best = null;
		foreach (Lobby lobby in m_lobbies)
		{
			ulong id = ((CSteamID)lobby.address).m_SteamID;
			bool isOlderThanRoom = !m_room.IsValid() || id < m_room.m_SteamID;
			if (isOlderThanRoom && (best == null || id < ((CSteamID)best.address).m_SteamID))
				best = lobby;
		}

		if (best != null)
			EnterRoom(best);
		else if (!m_room.IsValid())
			OpenRoom(SteamFriends.GetPersonaName());
	}

	private void OnRoomCreated ( LobbyCreated_t _result, bool _hasFailed )
	{
		m_isOpeningRoom = false;
		if (_hasFailed || _result.m_eResult != EResult.k_EResultOK)
		{
			Debug.LogWarning("Steam lobby not created: " + (_hasFailed ? "no answer from Steam" : _result.m_eResult.ToString()));
			Fail();
			return;
		}

		m_room = new CSteamID(_result.m_ulSteamIDLobby);
		StartNetwork(true);
		SteamMatchmaking.SetLobbyData(m_room, c_nameKey, m_roomName);
		SteamMatchmaking.SetLobbyData(m_room, c_versionKey, Application.version);
		SteamMatchmaking.SetLobbyData(m_room, c_searchKey, GetSearchValue());
		SteamMatchmaking.SetLobbyData(m_room, c_gameKey, c_gameValue);
		NotifyStateChanged();
	}

	private void OnRoomEntered ( LobbyEnter_t _result, bool _hasFailed )
	{
		CSteamID room = new(_result.m_ulSteamIDLobby);
		CSteamID host = _hasFailed ? CSteamID.Nil : SteamMatchmaking.GetLobbyOwner(room);
		if (_hasFailed || _result.m_EChatRoomEnterResponse != (uint)EChatRoomEnterResponse.k_EChatRoomEnterResponseSuccess)
		{
			OnConnectionLost();
			return;
		}

		m_room = room;
		if (host == SteamUser.GetSteamID())
		{
			OnConnectionLost();
			return;
		}

		m_transport.HostID = host;
		StartNetwork(false);
	}
}
