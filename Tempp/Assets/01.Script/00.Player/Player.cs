using Fusion;
using UnityEngine;

public enum PlayerRole
{
    None,
    Thief,
    Police
}

/// <summary>
/// 도둑, 경찰 최상위 스크립트
/// </summary>
public class Player : MonoBehaviour
{
    [Header("Stats")]
    [SerializeField, Min(0f)] protected float _moveSpeed;

    // 역할 스크립트에서 설정하고, 이동 스크립트에서는 읽어서 사용한다.
    public virtual float MoveSpeed => _moveSpeed;

    /// <summary>
    /// F키 공통 진입점. 모든 역할이 사용하는 상호작용을 여기에 추가한다.
    /// </summary>
    public virtual void Interact(NetworkRunner runner)
    {
        if (!runner.IsServer)
            return;

        InteractWithObject(runner);
    }

    protected virtual void InteractWithObject(NetworkRunner runner)
    {
        // TODO: 앞에 상호작용할 물체가 있는지 검사하고, 물체 종류에 따라 분기한다.
    }

    /// <summary>
    /// E키 공통 진입점. 각 역할에서 능력 내용을 override하여 구현한다.
    /// </summary>
    public virtual void UseAbility(NetworkRunner runner)
    {
        // TODO: 역할별 능력 구현.
    }

}
