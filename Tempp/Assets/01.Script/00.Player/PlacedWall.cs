using Fusion;
using UnityEngine;

/// <summary>
/// 확정된 벽의 위치를 동기화한다. 나중에 입장한 플레이어에게도 동일한 벽이 생성된다.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class PlacedWall : NetworkBehaviour
{
    [Networked] private Vector3 Position { get; set; }
    [Networked] private Quaternion Rotation { get; set; }

    public void Initialize(Vector3 position, Quaternion rotation)
    {
        Position = position;
        Rotation = rotation;
    }

    public override void Spawned()
    {
        transform.SetPositionAndRotation(Position, Rotation);
        transform.localScale = Vector3.one;
        // 수신한 위치를 콜라이더에도 즉시 반영한다. 다른 클라이언트의 첫 이동부터 벽을 감지한다.
        Physics.SyncTransforms();
    }
}
