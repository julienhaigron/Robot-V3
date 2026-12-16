using System;
using Steamworks;
using UnityEngine;

public class SteamService : MonoBehaviour
{
	public static bool IsReady { get; private set; }

	private bool m_isOwner;

	private void Awake ()
	{
		TryConnect();
	}

	private void Update ()
	{
		if (m_isOwner)
			SteamAPI.RunCallbacks();
	}

	private void OnDestroy ()
	{
		if (!m_isOwner)
			return;

		IsReady = false;
		SteamAPI.Shutdown();
	}

	public void TryConnect ()
	{
		if (IsReady)
			return;

		if (Application.isEditor || Debug.isDebugBuild)
			Environment.SetEnvironmentVariable("SteamAppId", GameConfig.current.online.steamAppID.ToString());

		try
		{
			if (SteamAPI.InitEx(out string error) != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
			{
				Debug.Log("Steam is unavailable, only the local network can be used: " + error);
				return;
			}
		}
		catch (DllNotFoundException exception)
		{
			Debug.LogError("The Steam library is missing: " + exception.Message);
			return;
		}

		IsReady = true;
		m_isOwner = true;
		SteamNetworkingUtils.InitRelayNetworkAccess();
	}
}
