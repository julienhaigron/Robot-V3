using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

public abstract class ALobbyService : IDisposable
{
	public class Lobby
	{
		public readonly string name;
		public readonly object address;

		public Lobby ( string _name, object _address )
		{
			name = _name;
			address = _address;
		}
	}

	public enum LobbyState { Browsing, Connecting, Waiting, Searching }

	public event Action onLobbiesChanged;
	public event Action onStateChanged;

	protected readonly List<Lobby> m_lobbies = new();
	public IReadOnlyList<Lobby> Lobbies => m_lobbies;

	private readonly NetworkTransport m_transport;
	private Coroutine m_networkCR;

	public LobbyState State { get; private set; }
	public bool HasFailed { get; private set; }
	public virtual bool IsAvailable => true;
	public virtual bool CanSearch => false;
	public virtual bool CanInvite => false;

	protected ALobbyService ( NetworkTransport _transport )
	{
		m_transport = _transport;
	}

	public void Host ( string _name )
	{
		SetState(LobbyState.Waiting);
		OpenRoom(_name);
	}

	public void Join ( Lobby _lobby )
	{
		SetState(LobbyState.Connecting);
		EnterRoom(_lobby);
	}

	public void Search ()
	{
		SetState(LobbyState.Searching);
		RefreshLobbies();
	}

	public void Leave ()
	{
		CloseRoom();
		StopNetwork();
		SetState(LobbyState.Browsing);
	}

	public virtual void OnConnectionLost ()
	{
		if (State != LobbyState.Browsing)
			Fail();
	}

	public abstract void RefreshLobbies ();
	public virtual void StopBrowsing () { }
	public virtual void LockRoom () { }
	public virtual void Invite () { }
	public virtual void Dispose () { }

	protected abstract void OpenRoom ( string _name );
	protected abstract void EnterRoom ( Lobby _lobby );
	protected abstract void CloseRoom ();

	protected void Fail ()
	{
		Leave();
		HasFailed = true;
		onStateChanged?.Invoke();
	}

	protected void NotifyStateChanged ()
	{
		onStateChanged?.Invoke();
	}

	protected void NotifyLobbiesChanged ()
	{
		onLobbiesChanged?.Invoke();
	}

	protected void StartNetwork ( bool _isHost )
	{
		StopStartingNetwork();
		m_networkCR = NetworkManager.Singleton.StartCoroutine(StartNetworkCR(_isHost));
	}

	private void SetState ( LobbyState _state )
	{
		State = _state;
		HasFailed = false;
		onStateChanged?.Invoke();
	}

	private void StopNetwork ()
	{
		StopStartingNetwork();
		if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
			NetworkManager.Singleton.Shutdown();
	}

	private void StopStartingNetwork ()
	{
		if (m_networkCR != null && NetworkManager.Singleton != null)
			NetworkManager.Singleton.StopCoroutine(m_networkCR);

		m_networkCR = null;
	}

	private IEnumerator StartNetworkCR ( bool _isHost )
	{
		NetworkManager network = NetworkManager.Singleton;
		if (network.IsListening)
			network.Shutdown();
		while (network.IsListening || network.ShutdownInProgress)
			yield return null;

		network.NetworkConfig.NetworkTransport = m_transport;
		if (!(_isHost ? network.StartHost() : network.StartClient()))
			Fail();
	}
}
