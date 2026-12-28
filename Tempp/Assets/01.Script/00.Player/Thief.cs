using Fusion;
using UnityEngine;

/// <summary>
/// 도둑 스크립트
/// </summary>
public class Thief : Player
{
    [Header("Ability")]
    [SerializeField, Min(0f)] private float _abilityMoveSpeed = 12f;
    [SerializeField, Min(0.01f)] private float _abilityDuration = 5f;
    [SerializeField, Min(0f)] private float _abilityCooldown = 3f;

    private NetworkPlayer _networkPlayer;
    private ThiefInteractable _focusedObject;

    // 네트워크 타이머가 끝나면 기본 속도 7로 자동 복귀한다.
    public override float MoveSpeed => _networkPlayer != null && _networkPlayer.IsAbilityActive
        ? _abilityMoveSpeed
        : base.MoveSpeed;

    private void Awake()
    {
        _moveSpeed = 7f;
        _networkPlayer = GetComponent<NetworkPlayer>();
    }

    private void Update()
    {
        ThiefInteractable target = null;
        if (_networkPlayer.Object != null && _networkPlayer.Object.IsValid &&
            _networkPlayer.Object.HasInputAuthority && Application.isFocused)
        {
            target = ThiefInteractable.FindClosest(_networkPlayer);
        }

        if (_focusedObject == target)
            return;

        if (_focusedObject != null)
            _focusedObject.SetHighlighted(false);
        _focusedObject = target;
        if (_focusedObject != null)
            _focusedObject.SetHighlighted(true);
    }

    public bool TryInteractWithObject(NetworkRunner runner, NetworkId targetId)
    {
        return runner.IsServer && targetId.IsValid &&
               runner.TryFindObject(targetId, out NetworkObject target) &&
               target.TryGetComponent(out ThiefInteractable interactable) && interactable.TryInteract(_networkPlayer);
    }

    private void OnDisable()
    {
        if (_focusedObject != null)
            _focusedObject.SetHighlighted(false);
        _focusedObject = null;
    }

    public override void UseAbility(NetworkRunner runner)
    {
        // 사용 중이거나 쿨타임이면 TryStartAbility가 거부하므로 시간이 연장되지 않는다.
        _networkPlayer.TryStartAbility(_abilityDuration, _abilityCooldown);
    }
}
