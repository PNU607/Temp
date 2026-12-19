using UnityEngine;
using Fusion;

public enum InputButton
{
    Interact,
    Ability,
    Crouch
}

/// <summary>
/// 네트워크 이동 입력을 받을 구조체
/// </summary>
public struct NetworkInputData : INetworkInput
{
    // 입력을 보내는 클라이언트의 카메라를 기준으로 계산한 월드 이동 방향.
    public Vector3 Direction;
    public NetworkButtons Buttons;
    public NetworkId InteractionTarget;
    public NetworkBool IsUIBlocked;
}
