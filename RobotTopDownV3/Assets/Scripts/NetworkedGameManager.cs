using UnityEngine;
using System.Collections;
using Steamworks;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

public class NetworkedGameManager : SingletonPersistant<NetworkedGameManager>
{
    [SerializeField] private NetworkedTurnSystem m_networkedTurnSystem;
    public NetworkedTurnSystem NetworkedTurnSystem => m_networkedTurnSystem;

    [SerializeField] private LobbyManager m_lobbyManager;
    public LobbyManager LobbyManager => m_lobbyManager;

    [SerializeField] private LobbyDiscoveryService m_lobbyService;

    [SerializeField] private SteamService m_steamService;

    public ALobbyService LanLobby { get; private set; }
    public ALobbyService SteamLobby { get; private set; }
    public ALobbyService CurrentLobby { get; set; }

    private Coroutine m_reconnectionCR;

    public override void Awake ()
    {
        base.Awake();
        if (Instance == this)
            return;

        foreach (NetworkManager network in FindObjectsByType<NetworkManager>(FindObjectsSortMode.None))
            if (network != NetworkManager.Singleton)
                Destroy(network.gameObject);
    }

    private void Start ()
    {
        NetworkManager network = NetworkManager.Singleton;
        network.NetworkConfig.ProtocolVersion = (ushort)Animator.StringToHash(Application.version);
        network.ConnectionApprovalCallback = m_lobbyManager.ApproveConnection;
        network.OnClientDisconnectCallback += OnClientDisconnected;
        network.OnClientStopped += OnClientStopped;

        SteamLobbyService steamLobby = new(network.GetComponent<SteamTransport>());
        steamLobby.onInviteAccepted += OnInviteAccepted;
        SteamLobby = steamLobby;
        LanLobby = new LanLobbyService(network.GetComponent<UnityTransport>(), m_lobbyService);
    }

    private void OnDestroy ()
    {
        LanLobby?.Dispose();
        SteamLobby?.Dispose();

        if (Instance != this || NetworkManager.Singleton == null)
            return;

        NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
        NetworkManager.Singleton.OnClientStopped -= OnClientStopped;
    }

    public ALobbyService GetPreferredLobby ()
    {
        m_steamService.TryConnect();
        return SteamLobby.IsAvailable ? SteamLobby : LanLobby;
    }

    public static string GetPlayerName ()
    {
        if (SteamService.IsReady)
            return SteamFriends.GetPersonaName();

        return GameDatas.current.hasAnySave ? GameDatas.current.currentPlayerSave.saveName : LocalizationManager.Instance.Get(LocalizationKey.multiplayer_anonymous);
    }

    public void LeaveSession ()
    {
        Time.timeScale = 1f;
        m_lobbyManager.EndMatch();
        CurrentLobby?.Leave();
        CurrentLobby = null;
        GameManager.Instance.CurrentGameMode = GameManager.GameMode.Offline;
    }

    private void OnInviteAccepted ( ALobbyService.Lobby _lobby )
    {
        AUIPanel panel = UIManager.Instance.currentPanel;
        if (m_lobbyManager.IsMatchStarted || panel is not (StartMenuPanel or LobbySelectionPanel))
        {
            Debug.LogWarning("Steam invite ignored: it can only be accepted from the start menu.");
            return;
        }

        UIManager.Instance.OpenPanel<LobbySelectionPanel>().JoinFromInvite(_lobby);
    }

    private void OnClientStopped ( bool _wasHost )
    {
        if (_wasHost)
            return;

        if (!m_lobbyManager.IsMatchStarted)
            CurrentLobby?.OnConnectionLost();
        else if (!m_lobbyManager.IsMatchPlaying)
            EndUnplayedMatch(EndLevelPopup.GameResult.Loose);
    }

    public void EndUnplayedMatch ( EndLevelPopup.GameResult _result )
    {
        StartCoroutine(EndUnplayedMatchCR(_result));
    }

    private static IEnumerator EndUnplayedMatchCR ( EndLevelPopup.GameResult _result )
    {
        while (LoadingManager.Instance.IsLoading)
            yield return null;

        GameManager.Instance.EndGame(_result);
    }

    /// <summary>
    /// This lives on a plain MonoBehaviour on purpose: LobbyManager is a NetworkBehaviour and is despawned
    /// during the client's own disconnection, so it cannot be trusted to still be alive to react to it.
    /// Freezing here mid tick is what lets the resume finish that tick and answer the server barrier
    /// naturally, instead of having to replay anything.
    /// </summary>
    private void OnClientDisconnected ( ulong _clientId )
    {
        if (NetworkManager.Singleton == null || NetworkManager.Singleton.IsServer || m_reconnectionCR != null)
            return;

        if (!m_lobbyManager.IsMatchPlaying)
            return;

        Time.timeScale = 0f;
        UIManager.Instance.OpenPopup<OnlineMatchPopup>()
            .ShowLocalDisconnection(GameConfig.current.online.disconnectionWaitDuration);

        m_reconnectionCR = StartCoroutine(TryReconnectCR());
    }

    private IEnumerator TryReconnectCR ()
    {
        float interval = Mathf.Max(.5f, GameConfig.current.online.reconnectionAttemptInterval);
        //One interval longer than the server window, so the server always gets to decide first and we
        //never give up on a reconnection it would still have accepted.
        float remainingTime = GameConfig.current.online.disconnectionWaitDuration + interval;

        while (remainingTime > 0f)
        {
            yield return new WaitForSecondsRealtime(interval);
            remainingTime -= interval;

            if (NetworkManager.Singleton == null)
                break;

            //The server resumes everyone through its own RPC once it sees us back.
            if (NetworkManager.Singleton.IsConnectedClient)
            {
                m_reconnectionCR = null;
                yield break;
            }

            if (!NetworkManager.Singleton.IsListening)
                NetworkManager.Singleton.StartClient();
        }

        m_reconnectionCR = null;
        GiveUp();
    }

    private void GiveUp ()
    {
        Time.timeScale = 1f;
        UIManager.Instance.ClosePopup<OnlineMatchPopup>(_instant: true);

        if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
            NetworkManager.Singleton.Shutdown();

        TurnManager.Instance.EndLevel(EndLevelPopup.GameResult.Loose);
    }
}
