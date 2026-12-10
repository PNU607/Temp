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
    public float MoveSpeed => _moveSpeed;
}
