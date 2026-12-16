using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;

public class OnlinePlayerInstance : NetworkBehaviour
{
	public static OnlinePlayerInstance Self => GameManager.Instance.Lobby.OwnedPlayerInstance;

	public int connectionIndex; //host = 0 , other = 1

    public PlayerSettingsInfo infos;

	public class PlayerSettingsInfo : INetworkSerializable
	{
		EntitySavedData[] entities;
		
		public void NetworkSerialize<T> ( BufferSerializer<T> serializer ) where T : IReaderWriter
		{
			serializer.SerializeValue(ref entities);
		}
	}


	#region server connection

	public override void OnNetworkSpawn ()
	{
		DontDestroyOnLoad(gameObject);
		connectionIndex = (IsOwner == IsHost) ? 0 : 1;

		//OnNetworkSpawn runs for every player object on every peer, so only the owned one says who we are.
		if (IsOwner)
			GameManager.Instance.PlayerID = connectionIndex;

		GameManager.Instance.Lobby.AddPlayerInstance(this, IsOwner);
	}

	//[ClientRpc(RequireOwnership = false)]
	[Rpc(SendTo.ClientsAndHost)]
	public void SendPlayerInfosClientRPC(int _connectionIndex, PlayerSettingsInfo _infos )
	{
		GameManager.Instance.Lobby.Players[_connectionIndex].infos = _infos;
		LogConsole.AddLog("Player infos sent", LogConsole.LogEventType.PreGame);
	}


	//[ServerRpc(RequireOwnership = false)]
	[Rpc(SendTo.Server)]
	public void EndInputPhaseServerRPC ( TurnManager.RecordedEntityActionsContainer[] _entitiesRecordedActions, RpcParams _rpcParams = default )
    {
        ulong senderClientId = _rpcParams.Receive.SenderClientId;

        if (Self.OwnerClientId != senderClientId)
            TurnManager.Instance.ReceivePlan(_entitiesRecordedActions);

        NetworkTaskOrchestrator.Instance.NotifyClientEndedTaskFromServer("InputPhase", senderClientId);
    }

	#endregion
}
