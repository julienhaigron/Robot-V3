using System;
using System.Net;
using Unity.Netcode.Community.Discovery;

public class LobbyDiscoveryService : NetworkDiscovery<DiscoveryBroadcastData, DiscoveryResponseData>
{
	public Action<IPEndPoint, DiscoveryResponseData> onLobbyDiscovered;

	private string m_lobbyName;
	private ushort m_port;

	public void StartServer ( string _lobbyName, ushort _port )
	{
		m_lobbyName = _lobbyName;
		m_port = _port;
		StartServer();
	}

	protected override bool ProcessBroadcast ( IPEndPoint _sender, DiscoveryBroadcastData _broadcast, out DiscoveryResponseData _response )
	{
		_response = new DiscoveryResponseData() { ServerName = m_lobbyName, Port = m_port };
		return true;
	}

	protected override void ResponseReceived ( IPEndPoint _sender, DiscoveryResponseData _response )
	{
		onLobbyDiscovered?.Invoke(_sender, _response);
	}
}
