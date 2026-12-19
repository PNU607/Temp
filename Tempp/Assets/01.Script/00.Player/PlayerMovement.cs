using Fusion;
using UnityEngine;

/// <summary>
/// 플레이어의 이동 담당 스크립트
/// </summary>
// NetworkPlayer가 능력 입력을 처리한 뒤 같은 틱에 변경된 속도를 적용한다.
[DefaultExecutionOrder(100)]
public class PlayerMovement : NetworkBehaviour
{
    private const float GroundSnapDistance = .08f;
    private const float CrouchMoveSpeed = .66f;

    [Networked] public NetworkBool IsRunning { get; private set; }
    [Networked] public int RunStartTick { get; private set; }
    [Networked] public NetworkBool IsCrouching { get; private set; }
    
    private NetworkCharacterController _controller;
    private CharacterController _capsule;
    private NetworkPlayer _networkPlayer;
    private Player _player;

    private void Awake()
    {
        _controller = GetComponent<NetworkCharacterController>();
        _capsule = GetComponent<CharacterController>();
        _networkPlayer = GetComponent<NetworkPlayer>();
    }

    public void Initialize(Player player)
    {
        _player = player;
    }

    public override void FixedUpdateNetwork()
    {
        if (_player == null)
        {
            return;
        }

        Vector3 direction = Vector3.zero;
        bool crouching = false;

        if (!_networkPlayer.IsWallCasting && !_networkPlayer.IsBoxPanelOpen &&
            GetInput(out NetworkInputData input) && !input.IsUIBlocked)
        {
            direction = input.Direction.normalized;
            crouching = input.Buttons.IsSet(InputButton.Crouch);
        }

        IsCrouching = crouching;
        _controller.maxSpeed = crouching ? Mathf.Min(CrouchMoveSpeed, _player.MoveSpeed) : _player.MoveSpeed;

        bool wantsToRun = direction.sqrMagnitude > 0f;
        
        if (wantsToRun && !IsRunning)
        {
            RunStartTick = Runner.Tick;
        }
        
        IsRunning = wantsToRun;

        Vector3 velocity = _controller.Velocity;
        bool followGround = wantsToRun && _controller.Grounded && velocity.y <= 0f;
        velocity.x = direction.x * _controller.maxSpeed;
        velocity.z = direction.z * _controller.maxSpeed;
        _controller.Velocity = velocity;
        _controller.Move(direction);

        if (followGround && !_controller.Grounded)
        {
            FollowGround();
        }
    }

    private void FollowGround()
    {
        Vector3 sole = transform.TransformPoint(_capsule.center - Vector3.up * (_capsule.height * .5f));
        float probeLift = _capsule.skinWidth;
        Vector3 origin = sole + Vector3.up * probeLift;
        float minimumNormal = Mathf.Cos(_capsule.slopeLimit * Mathf.Deg2Rad);

        if (!Runner.GetPhysicsScene().Raycast(origin, Vector3.down, out RaycastHit ground,
            probeLift + GroundSnapDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
            ground.collider is CharacterController || ground.normal.y < minimumNormal)
        {
            return;
        }

        float drop = Mathf.Max(0f, ground.distance - probeLift);
        CollisionFlags contact = _capsule.Move(Vector3.down * (drop + probeLift));

        if ((contact & CollisionFlags.Below) != 0)
        {
            _controller.Grounded = true;
            Vector3 velocity = _controller.Velocity;
            velocity.y = 0f;
            _controller.Velocity = velocity;
        }
    }
}
