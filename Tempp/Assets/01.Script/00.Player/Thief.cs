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

    // 네트워크 타이머가 끝나면 기본 속도 7로 자동 복귀한다.
    public override float MoveSpeed => _networkPlayer != null && _networkPlayer.IsAbilityActive
        ? _abilityMoveSpeed
        : base.MoveSpeed;

    private void Awake()
    {
        _moveSpeed = 7f;
        _networkPlayer = GetComponent<NetworkPlayer>();
    }

    public override void UseAbility(NetworkRunner runner)
    {
        // 사용 중이거나 쿨타임이면 TryStartAbility가 거부하므로 시간이 연장되지 않는다.
        _networkPlayer.TryStartAbility(_abilityDuration, _abilityCooldown);
    }
}
