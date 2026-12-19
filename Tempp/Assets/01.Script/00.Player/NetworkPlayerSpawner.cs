using Fusion;
using Fusion.Sockets;
using System;
using UnityEngine;
using System.Collections.Generic;
using UnityEngine.InputSystem;


/// <summary>
/// 플레이어 소환 스크립트
/// </summary>
public class NetworkPlayerSpawner : MonoBehaviour, INetworkRunnerCallbacks
{
    [SerializeField] private NetworkObject _playerPrefab;

    private readonly Dictionary<PlayerRef, NetworkObject> _players = new();

    private bool _gameSceneReady;

    /// <summary>
    /// 플레이어 참가 시 호출
    /// </summary>
    public void OnPlayerJoined(NetworkRunner runner, PlayerRef player)
    {
        if (!runner.IsServer || !_gameSceneReady)
            return;

        SpawnPlayer(runner, player);
    }

    /// <summary>
    /// 플레이어 퇴장 시 호출
    /// </summary>
    public void OnPlayerLeft(NetworkRunner runner, PlayerRef player)
    {
        if (!runner.IsServer)
            return;

        if (_players.TryGetValue(player, out NetworkObject obj))
        {
            runner.Despawn(obj);
            _players.Remove(player);
        }
    }

    /// <summary>
    /// GameScene 로딩 완료
    /// </summary>
    public void OnSceneLoadDone(NetworkRunner runner)
    {
        _gameSceneReady = true;

        if (!runner.IsServer)
            return;

        foreach (PlayerRef player in runner.ActivePlayers)
        {
            SpawnPlayer(runner, player);
        }
    }

    /// <summary>
    /// 플레이어 생성
    /// </summary>
    private void SpawnPlayer(NetworkRunner runner, PlayerRef player)
    {
        if (_players.ContainsKey(player))
            return;

        if (_playerPrefab == null)
        {
            Debug.LogError("PlayerPrefab not found");
            return;
        }

        int index = _players.Count;

        Vector3 position = new Vector3(
            (index % 2) * 3f - 1.5f,
            0.5f,
            (index / 2) * 3f - 1.5f
        );

        if (runner.GetPhysicsScene().Raycast(position, Vector3.down, out RaycastHit ground, 1.5f,
            Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && ground.normal.y >= .71f)
        {
            position.y = ground.point.y;
        }

        PlayerRole role = GetSelectedRole(runner, player);
        NetworkObject obj = runner.Spawn(_playerPrefab, position, Quaternion.identity, player,
            onBeforeSpawned: (spawnRunner, spawnedObject) =>
            {
                NetworkPlayer networkPlayer = spawnedObject.GetComponent<NetworkPlayer>();
                networkPlayer.Role = role;    
            });
        
        runner.SetPlayerObject(player, obj);

        _players.Add(player, obj);
        
        Debug.Log($"Spawn Player : {player}, Role : {role}");
    }

    private PlayerRole GetSelectedRole(NetworkRunner runner, PlayerRef player)
    {
        // 호스트는 로컬 선택값을 사용하고, 참가자는 접속할 때 보낸 선택값을 사용한다.
        if (player == runner.LocalPlayer && TryGetComponent(out NetworkManager manager))
            return manager.SelectedRole;

        byte[] token = runner.GetPlayerConnectionToken(player);
        if (token != null && token.Length == 1)
        {
            PlayerRole role = (PlayerRole)token[0];
            if (role == PlayerRole.Thief || role == PlayerRole.Police)
                return role;
        }

        Debug.LogWarning($"No valid role selected for {player}. Using Thief.");
        return PlayerRole.Thief;
    }
    
    public void OnInput(NetworkRunner runner, NetworkInput input)
    {
        NetworkInputData data = new NetworkInputData();

        NetworkPlayer localPlayer = null;
        if (runner.TryGetPlayerObject(runner.LocalPlayer, out NetworkObject playerObject) &&
            playerObject.TryGetComponent(out localPlayer))
        {
            data.IsUIBlocked = localPlayer.IsBoxPanelOpen || localPlayer.IsLocalBoxPanelOpen;
        }

        Keyboard keyboard = Keyboard.current;

        if (keyboard == null)
        {
            input.Set(data);
            return;
        }

        // 패널이 떠 있어도 버튼 상태는 보내서, 닫을 때 누르고 있던 키가 재실행되지 않게 한다.
        data.Buttons.Set(InputButton.Interact, keyboard.fKey.isPressed);
        data.Buttons.Set(InputButton.Ability, keyboard.eKey.isPressed);
        data.Buttons.Set(InputButton.Crouch, keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed);

        if (data.IsUIBlocked)
        {
            input.Set(data);
            return;
        }

        InteractableBox targetBox = InteractableBox.FindClosest(localPlayer);
        if (targetBox != null)
            data.InteractionTarget = targetBox.Object.Id;

        Vector3 moveInput = Vector3.zero;

        if (keyboard.wKey.isPressed)
            moveInput += Vector3.forward;

        if (keyboard.sKey.isPressed)
            moveInput += Vector3.back;

        if (keyboard.aKey.isPressed)
            moveInput += Vector3.left;

        if (keyboard.dKey.isPressed)
            moveInput += Vector3.right;

        Camera mainCamera = Camera.main;
        if (mainCamera != null)
        {
            // 카메라가 내려다보는 각도는 제외하고, 바닥과 평행한 앞/오른쪽 방향을 구한다.
            Vector3 cameraForward = mainCamera.transform.forward;
            Vector3 cameraRight = mainCamera.transform.right;
            cameraForward.y = 0f;
            cameraRight.y = 0f;
            cameraForward.Normalize();
            cameraRight.Normalize();

            // 각 클라이언트가 자신의 카메라 기준 입력을 월드 방향으로 바꿔서 보낸다.
            data.Direction = (cameraForward * moveInput.z + cameraRight * moveInput.x).normalized;
        }
        else
        {
            data.Direction = moveInput.normalized;
        }
        
        input.Set(data);
    }
    public void OnInputMissing(NetworkRunner runner, PlayerRef player, NetworkInput input) { }
    public void OnShutdown(NetworkRunner runner, ShutdownReason reason)
    {
        Debug.Log("Network End");
        
        NetworkManager manager = GetComponent<NetworkManager>();

        if (manager != null)
            manager.HandleNetworkShutdown(reason);
    }
    public void OnConnectedToServer(NetworkRunner runner) { }
    public void OnDisconnectedFromServer(NetworkRunner runner, NetDisconnectReason reason) { }
    public void OnConnectRequest(NetworkRunner runner, NetworkRunnerCallbackArgs.ConnectRequest request, byte[] token) { }
    public void OnConnectFailed(NetworkRunner runner, NetAddress address, NetConnectFailedReason reason) { }
    public void OnUserSimulationMessage(NetworkRunner runner, SimulationMessagePtr message) { }
    public void OnSessionListUpdated(NetworkRunner runner, List<SessionInfo> sessions) { }
    public void OnCustomAuthenticationResponse(NetworkRunner runner, Dictionary<string, object> data) { }
    public void OnHostMigration(NetworkRunner runner, HostMigrationToken token) { }
    public void OnSceneLoadStart(NetworkRunner runner) { _gameSceneReady = false; }
    public void OnObjectExitAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    public void OnObjectEnterAOI(NetworkRunner runner, NetworkObject obj, PlayerRef player) { }
    public void OnReliableDataReceived(NetworkRunner runner, PlayerRef player, ReliableKey key, ReadOnlySpan<byte> data) { }
    public void OnReliableDataProgress(NetworkRunner runner, PlayerRef player, ReliableKey key, float progress) { }
}
