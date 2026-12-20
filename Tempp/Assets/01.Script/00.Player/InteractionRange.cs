using UnityEngine;

/// <summary>경찰의 포획과 상자 상호작용이 사용하는 거리와 수평 시야 판정.</summary>
public static class InteractionRange
{
    public const float Distance = 2f;
    public const float ViewAngle = 150f;

    public static bool Contains(Transform observer, Vector3 target,
        float distance = Distance, float viewAngle = ViewAngle)
    {
        Vector3 direction = target - observer.position;
        if (direction.sqrMagnitude > distance * distance)
            return false;

        Vector3 forward = observer.forward;
        forward.y = 0f;
        direction.y = 0f;
        return Vector3.Angle(forward, direction) <= viewAngle * .5f;
    }
}
