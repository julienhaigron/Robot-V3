using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using Unity.Netcode.Community.Discovery;
using Unity.Netcode.Transports.UTP;
using UnityEngine;

public class LanLobbyService : ALobbyService
{
	private const ushort c_firstPort = 7770;
	private const int c_portRange = 10;
	private const float c_lobbyLifetime = 12f;

	private readonly UnityTransport m_transport;
	private readonly LobbyDiscoveryService m_discovery;
	private readonly Dictionary<object, float> m_lastSeenTimes = new();

	public LanLobbyService ( UnityTransport _transport, LobbyDiscoveryService _discovery ) : base(_transport)
	{
		m_transport = _transport;
		m_discovery = _discovery;
		m_discovery.onLobbyDiscovered += OnLobbyDiscovered;
	}

	public override void Dispose ()
	{
		m_discovery.onLobbyDiscovered -= OnLobbyDiscovered;
	}

	public override void RefreshLobbies ()
	{
		if (!m_discovery.IsClient)
			m_discovery.StartClient();

		if (m_lobbies.RemoveAll(lobby => Time.unscaledTime - m_lastSeenTimes[lobby.address] > c_lobbyLifetime) > 0)
			NotifyLobbiesChanged();

		m_discovery.ClientBroadcast(new DiscoveryBroadcastData());
	}

	public override void StopBrowsing ()
	{
		m_discovery.StopDiscovery();
		m_lobbies.Clear();
	}

	public override void LockRoom ()
	{
		m_discovery.StopDiscovery();
	}

	protected override void OpenRoom ( string _name )
	{
		ushort port = FindFreePort();
		m_transport.SetConnectionData(IPAddress.Loopback.ToString(), port, IPAddress.Any.ToString());
		StartNetwork(true);
		m_discovery.StartServer(_name, port);
	}

	protected override void EnterRoom ( Lobby _lobby )
	{
		IPEndPoint host = (IPEndPoint)_lobby.address;
		m_discovery.StopDiscovery();
		m_transport.SetConnectionData(host.Address.ToString(), (ushort)host.Port);
		StartNetwork(false);
	}

	protected override void CloseRoom ()
	{
		m_discovery.StopDiscovery();
	}

	private void OnLobbyDiscovered ( IPEndPoint _sender, DiscoveryResponseData _response )
	{
		IPEndPoint address = new(_sender.Address, _response.Port);
		m_lastSeenTimes[address] = Time.unscaledTime;
		if (m_lobbies.Exists(lobby => lobby.address.Equals(address) && lobby.name == _response.ServerName))
			return;

		m_lobbies.RemoveAll(lobby => lobby.address.Equals(address));
		m_lobbies.Add(new Lobby(_response.ServerName, address));
		NotifyLobbiesChanged();
	}

	private static ushort FindFreePort ()
	{
		for (ushort port = c_firstPort; port < c_firstPort + c_portRange; port++)
		{
			try
			{
				using UdpClient client = new(port);
				return port;
			}
			catch (SocketException)
			{
			}
		}

		return c_firstPort;
	}
}
