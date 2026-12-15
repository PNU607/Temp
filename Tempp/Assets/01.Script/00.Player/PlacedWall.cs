using Fusion;
using UnityEngine;

/// <summary>
/// 확정된 벽의 위치를 동기화한다. 나중에 입장한 플레이어에게도 동일한 벽이 생성된다.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class PlacedWall : NetworkBehaviour
{
    [SerializeField] private Transform _visual;

    [Networked] private Vector3 Position { get; set; }
    [Networked] private Quaternion Rotation { get; set; }
    [Networked] private int SpawnTick { get; set; }

    public void Initialize(Vector3 position, Quaternion rotation, int spawnTick)
    {
        Position = position;
        Rotation = rotation;
        SpawnTick = spawnTick;
    }

    public override void Spawned()
    {
        transform.SetPositionAndRotation(Position, Rotation);
        transform.localScale = Vector3.one;
        Physics.SyncTransforms();

        float age = Mathf.Max(0, (int)Runner.Tick - SpawnTick) * Runner.DeltaTime;
        if (age < WallArrival.Duration)
        {
            gameObject.AddComponent<WallArrival>().Show(age, _visual);
        }
    }
}
