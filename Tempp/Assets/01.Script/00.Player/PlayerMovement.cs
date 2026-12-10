using Fusion;
using UnityEngine;

/// <summary>
/// 플레이어의 이동 담당 스크립트
/// </summary>
// NetworkPlayer가 능력 입력을 처리한 뒤 같은 틱에 변경된 속도를 적용한다.
[DefaultExecutionOrder(100)]
public class PlayerMovement : NetworkBehaviour
{
    [Networked] public NetworkBool IsRunning { get; private set; }
    [Networked] public int RunStartTick { get; private set; }
    
    private NetworkCharacterController _controller;
    private Player _player;

    private void Awake()
    {
        _controller = GetComponent<NetworkCharacterController>();
    }

    public void Initialize(Player player)
    {
        _player = player;
    }

    public override void FixedUpdateNetwork()
    {
        if (_player == null)
            return;

        // 역할별 스탯을 실제 이동 속도와 컨트롤러의 속도 제한에 함께 적용한다.
        _controller.maxSpeed = _player.MoveSpeed;

        Vector3 direction = Vector3.zero;
        
        if (GetInput(out NetworkInputData input))
            direction = input.Direction.normalized;
        
        bool wantsToRun = direction.sqrMagnitude > 0f;
        
        if (wantsToRun && !IsRunning)
            RunStartTick = Runner.Tick;
        
        IsRunning = wantsToRun;

        // 좌우 이동만 바꾼다. 수직 속도는 컨트롤러가 중력과 바닥 충돌에 맞춰 누적한다.
        Vector3 velocity = _controller.Velocity;
        velocity.x = direction.x * _controller.maxSpeed;
        velocity.z = direction.z * _controller.maxSpeed;
        _controller.Velocity = velocity;
        _controller.Move(direction);
    }
}
