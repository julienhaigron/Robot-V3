using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Steamworks;
using Unity.Netcode;
using UnityEngine;

public class SteamTransport : NetworkTransport
{
	private const int c_virtualPort = 0;
	private const int c_messagesPerRead = 16;

	private readonly struct TransportEvent
	{
		public readonly NetworkEvent type;
		public readonly ulong clientID;
		public readonly ArraySegment<byte> payload;

		public TransportEvent ( NetworkEvent _type, ulong _clientID, ArraySegment<byte> _payload = default )
		{
			type = _type;
			clientID = _clientID;
			payload = _payload;
		}
	}

	private readonly Dictionary<ulong, HSteamNetConnection> m_connections = new();
	private readonly Queue<TransportEvent> m_events = new();
	private readonly IntPtr[] m_messages = new IntPtr[c_messagesPerRead];
	private readonly SteamNetworkingConfigValue_t[] m_options = Array.Empty<SteamNetworkingConfigValue_t>();
	private Callback<SteamNetConnectionStatusChangedCallback_t> m_onStatusChanged;
	private HSteamListenSocket m_listenSocket = HSteamListenSocket.Invalid;

	public CSteamID HostID { get; set; }
	public override ulong ServerClientId => 0;
	public override bool IsSupported => SteamService.IsReady;
	private bool IsHosting => m_listenSocket != HSteamListenSocket.Invalid;

	public override void Initialize ( NetworkManager _networkManager = null )
	{
		m_events.Clear();
	}

	public override bool StartServer ()
	{
		if (!SteamService.IsReady)
			return false;

		ListenToStatus();
		m_listenSocket = SteamNetworkingSockets.CreateListenSocketP2P(c_virtualPort, m_options.Length, m_options);
		return IsHosting;
	}

	public override bool StartClient ()
	{
		if (!SteamService.IsReady || !HostID.IsValid())
			return false;

		ListenToStatus();
		SteamNetworkingIdentity host = new();
		host.SetSteamID(HostID);
		HSteamNetConnection connection = SteamNetworkingSockets.ConnectP2P(ref host, c_virtualPort, m_options.Length, m_options);
		if (connection == HSteamNetConnection.Invalid)
			return false;

		m_connections[ServerClientId] = connection;
		return true;
	}

	public override void Send ( ulong _clientID, ArraySegment<byte> _payload, NetworkDelivery _delivery )
	{
		if (!SteamService.IsReady || !m_connections.TryGetValue(_clientID, out HSteamNetConnection connection))
			return;

		GCHandle handle = GCHandle.Alloc(_payload.Array, GCHandleType.Pinned);
		EResult result = SteamNetworkingSockets.SendMessageToConnection(connection
			, Marshal.UnsafeAddrOfPinnedArrayElement(_payload.Array, _payload.Offset), (uint)_payload.Count, GetSendFlags(_delivery), out _);
		handle.Free();

		if (result != EResult.k_EResultOK && result != EResult.k_EResultNoConnection)
			Debug.LogWarning("Steam message of " + _payload.Count + " bytes not sent: " + result);
	}

	private static int GetSendFlags ( NetworkDelivery _delivery )
	{
		return _delivery is NetworkDelivery.Unreliable or NetworkDelivery.UnreliableSequenced
			? Constants.k_nSteamNetworkingSend_UnreliableNoNagle : Constants.k_nSteamNetworkingSend_ReliableNoNagle;
	}

	public override NetworkEvent PollEvent ( out ulong _clientID, out ArraySegment<byte> _payload, out float _receiveTime )
	{
		_receiveTime = Time.realtimeSinceStartup;

		if (m_events.Count == 0 && SteamService.IsReady)
			foreach (KeyValuePair<ulong, HSteamNetConnection> connection in m_connections)
				ReadMessages(connection.Key, connection.Value);

		if (!m_events.TryDequeue(out TransportEvent transportEvent))
		{
			_clientID = 0;
			_payload = default;
			return NetworkEvent.Nothing;
		}

		_clientID = transportEvent.clientID;
		_payload = transportEvent.payload;
		return transportEvent.type;
	}

	private void ReadMessages ( ulong _clientID, HSteamNetConnection _connection )
	{
		int count;
		while ((count = SteamNetworkingSockets.ReceiveMessagesOnConnection(_connection, m_messages, c_messagesPerRead)) > 0)
		{
			for (int i = 0; i < count; i++)
			{
				SteamNetworkingMessage_t message = Marshal.PtrToStructure<SteamNetworkingMessage_t>(m_messages[i]);
				byte[] payload = new byte[message.m_cbSize];
				Marshal.Copy(message.m_pData, payload, 0, payload.Length);
				SteamNetworkingMessage_t.Release(m_messages[i]);
				m_events.Enqueue(new TransportEvent(NetworkEvent.Data, _clientID, new ArraySegment<byte>(payload)));
			}
		}
	}

	private void ListenToStatus ()
	{
		m_onStatusChanged ??= Callback<SteamNetConnectionStatusChangedCallback_t>.Create(OnStatusChanged);
	}

	private void OnStatusChanged ( SteamNetConnectionStatusChangedCallback_t _status )
	{
		HSteamNetConnection connection = _status.m_hConn;
		bool isOurs = IsHosting ? _status.m_info.m_hListenSocket == m_listenSocket
			: m_connections.TryGetValue(ServerClientId, out HSteamNetConnection server) && server == connection;
		if (!isOurs)
			return;

		ulong clientID = IsHosting ? connection.m_HSteamNetConnection : ServerClientId;
		switch (_status.m_info.m_eState)
		{
			case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connecting:
				if (IsHosting && SteamNetworkingSockets.AcceptConnection(connection) != EResult.k_EResultOK)
					SteamNetworkingSockets.CloseConnection(connection, 0, null, false);
				break;
			case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected:
				m_connections[clientID] = connection;
				m_events.Enqueue(new TransportEvent(NetworkEvent.Connect, clientID));
				break;
			case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer:
			case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally:
				if (m_connections.Remove(clientID))
				{
					ReadMessages(clientID, connection);
					m_events.Enqueue(new TransportEvent(NetworkEvent.Disconnect, clientID));
				}
				SteamNetworkingSockets.CloseConnection(connection, 0, null, false);
				break;
		}
	}

	public override void DisconnectRemoteClient ( ulong _clientID )
	{
		CloseConnection(_clientID);
	}

	public override void DisconnectLocalClient ()
	{
		CloseConnection(ServerClientId);
	}

	private void CloseConnection ( ulong _clientID )
	{
		if (m_connections.Remove(_clientID, out HSteamNetConnection connection) && SteamService.IsReady)
			SteamNetworkingSockets.CloseConnection(connection, 0, null, true);
	}

	public override ulong GetCurrentRtt ( ulong _clientID )
	{
		if (!SteamService.IsReady || !m_connections.TryGetValue(_clientID, out HSteamNetConnection connection))
			return 0;

		SteamNetConnectionRealTimeStatus_t status = default;
		SteamNetConnectionRealTimeLaneStatus_t lanes = default;
		SteamNetworkingSockets.GetConnectionRealTimeStatus(connection, ref status, 0, ref lanes);
		return (ulong)Mathf.Max(0, status.m_nPing);
	}

	public override void Shutdown ()
	{
		foreach (ulong clientID in new List<ulong>(m_connections.Keys))
			CloseConnection(clientID);

		if (IsHosting && SteamService.IsReady)
			SteamNetworkingSockets.CloseListenSocket(m_listenSocket);

		m_listenSocket = HSteamListenSocket.Invalid;
		m_onStatusChanged?.Dispose();
		m_onStatusChanged = null;
		m_events.Clear();
	}
}
