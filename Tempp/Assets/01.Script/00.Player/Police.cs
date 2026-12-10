using UnityEngine;
using Fusion;

/// <summary>
/// 경찰 스크립트
/// </summary>
public class Police : Player
{
    [Header("Catch")]
    [SerializeField, Min(0f)] private float _catchRange = 2f;
    [SerializeField, Range(0f, 360f)] private float _viewAngle = 150f;

    private void Awake()
    {
        _moveSpeed = 3f;
    }

    public override void Interact(NetworkRunner runner)
    {
        if (!runner.IsServer)
            return;

        // 도둑 탐색과 포획은 경찰의 F키 상호작용에서만 실행한다.
        NetworkPlayer target = FindCatchTarget(runner);
        if (target != null)
        {
            TryCatch(runner, target);
            return;
        }

        // 잡을 도둑이 없으면 Player의 공통 물체 상호작용으로 넘어간다.
        base.Interact(runner);
    }

    public override void UseAbility(NetworkRunner runner)
    {
        // TODO: 경찰의 E키 능력은 이 함수 안에 구현한다.
    }

    private NetworkPlayer FindCatchTarget(NetworkRunner runner)
    {
        NetworkPlayer closestTarget = null;
        float closestSqrDistance = _catchRange * _catchRange;
        Vector3 forward = transform.forward;
        forward.y = 0f;

        foreach (PlayerRef player in runner.ActivePlayers)
        {
            if (!runner.TryGetPlayerObject(player, out NetworkObject obj) || obj.gameObject == gameObject)
                continue;

            if (!obj.TryGetComponent(out NetworkPlayer target) || target.Role != PlayerRole.Thief)
                continue;

            Vector3 toTarget = target.transform.position - transform.position;
            float sqrDistance = toTarget.sqrMagnitude;
            if (sqrDistance > closestSqrDistance)
                continue;

            toTarget.y = 0f;
            if (Vector3.Angle(forward, toTarget) > _viewAngle * 0.5f)
                continue;

            closestTarget = target;
            closestSqrDistance = sqrDistance;
        }

        return closestTarget;
    }

    private void TryCatch(NetworkRunner runner, NetworkPlayer target)
    {
        // 거리와 시야각은 FindCatchTarget에서 검사하고, 포획은 호스트에서만 판정한다.
        if (!runner.IsServer || target == null || target.Role != PlayerRole.Thief)
            return;

        // TODO: 실제 구금 등의 처리는 이곳에 구현한다. 현재는 기존 포획 로그를 유지한다.
        Debug.Log("잡았다!");
    }
}
