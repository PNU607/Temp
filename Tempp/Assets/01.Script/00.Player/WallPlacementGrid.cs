using Fusion;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Paving 1m의 격자 위치, 바닥 지지 여부, 설치 공간을 검사한다.
/// 미리보기와 호스트의 최종 설치가 같은 검사를 사용한다.
/// </summary>
[DisallowMultipleComponent]
public class WallPlacementGrid : MonoBehaviour
{
    public const float CellSize = 1f;
    public const float MaxPlacementDistance = 3f;
    private const float ContactTolerance = 0.005f;

    [SerializeField] private Collider _floorCollider;
    [SerializeField] private NetworkObject _wallPrefab;

    private readonly Collider[] _overlaps = new Collider[64];

    public Quaternion Rotation => transform.rotation;
    private PhysicsScene PlacementPhysics => gameObject.scene.GetPhysicsScene();

    public static WallPlacementGrid FindForRunner(NetworkRunner runner)
    {
        foreach (WallPlacementGrid grid in FindObjectsByType<WallPlacementGrid>(FindObjectsSortMode.None))
        {
            if (grid.gameObject.scene.GetPhysicsScene() == runner.GetPhysicsScene())
                return grid;
        }

        return null;
    }

    public Vector3 SnapToCell(Vector3 worldPosition)
    {
        Vector3 localPosition = transform.InverseTransformPoint(worldPosition);

        // 타일의 경계는 정수, 중심은 n + 0.5이다. 큐브 바닥은 바닥 높이 0에 놓인다.
        return CellCenter(Mathf.FloorToInt(localPosition.x), Mathf.FloorToInt(localPosition.z));
    }

    /// <summary>
    /// 캐릭터 정면을 따라 격자 칸을 차례로 방문하고, 자신과 겹치지 않는 첫 칸을 고른다.
    /// 다른 장애물은 건너뛰지 않는다. 해당 칸을 빨간색으로 표시하여 설치를 막는다.
    /// </summary>
    public bool TryGetCandidate(Transform player, out Vector3 position)
    {
        position = default;
        Vector3 localPosition = transform.InverseTransformPoint(player.position);
        Vector3 localForward = transform.InverseTransformDirection(player.forward);
        localForward.y = 0f;
        if (localForward.sqrMagnitude < 0.0001f)
            return false;
        localForward.Normalize();
        player.TryGetComponent(out CharacterController playerController);

        int cellX = Mathf.FloorToInt(localPosition.x);
        int cellZ = Mathf.FloorToInt(localPosition.z);
        int stepX = localForward.x >= 0f ? 1 : -1;
        int stepZ = localForward.z >= 0f ? 1 : -1;
        float deltaX = Mathf.Abs(localForward.x) < 0.0001f
            ? float.PositiveInfinity : CellSize / Mathf.Abs(localForward.x);
        float deltaZ = Mathf.Abs(localForward.z) < 0.0001f
            ? float.PositiveInfinity : CellSize / Mathf.Abs(localForward.z);
        float nextX = float.IsPositiveInfinity(deltaX) ? float.PositiveInfinity
            : ((stepX > 0 ? cellX + 1f : cellX) - localPosition.x) / localForward.x;
        float nextZ = float.IsPositiveInfinity(deltaZ) ? float.PositiveInfinity
            : ((stepZ > 0 ? cellZ + 1f : cellZ) - localPosition.z) / localForward.z;

        // 플레이어가 있는 칸은 제외하고, 정면의 칸을 가까운 순서대로 조사한다.
        for (int visited = 0; visited < 8; visited++)
        {
            if (Mathf.Min(nextX, nextZ) > MaxPlacementDistance)
                return false;

            if (Mathf.Abs(nextX - nextZ) < 0.0001f)
            {
                cellX += stepX;
                cellZ += stepZ;
                nextX += deltaX;
                nextZ += deltaZ;
            }
            else if (nextX < nextZ)
            {
                cellX += stepX;
                nextX += deltaX;
            }
            else
            {
                cellZ += stepZ;
                nextZ += deltaZ;
            }

            Vector3 candidate = CellCenter(cellX, cellZ);
            Vector3 toCandidate = candidate - player.position;
            toCandidate.y = 0f;
            if (toCandidate.sqrMagnitude > MaxPlacementDistance * MaxPlacementDistance)
                return false;

            // CharacterController는 스킨 폭 때문에 물리 쿼리의 모양이 실제 몸보다 작을 수 있다.
            if (playerController != null && playerController.enabled &&
                CharacterOverlapsCell(playerController, candidate))
                continue;

            int count = GetOverlaps(candidate);
            bool overlapsPlayer = count == _overlaps.Length;
            for (int index = 0; index < count && !overlapsPlayer; index++)
            {
                Transform hit = _overlaps[index].transform;
                overlapsPlayer = hit == player || hit.IsChildOf(player);
            }

            if (overlapsPlayer)
                continue;

            position = candidate;
            return true;
        }

        return false;
    }

    public bool CanPlace(Vector3 position)
    {
        if (!IsFinite(position) || (SnapToCell(position) - position).sqrMagnitude > 0.0001f)
            return false;

        if (!HasFloorSupport(position))
            return false;

        if (HasCharacterOverlap(position))
            return false;

        int count = GetOverlaps(position);
        if (count == _overlaps.Length)
            return false;

        for (int index = 0; index < count; index++)
        {
            // 지지하는 바닥만 제외한다. 플레이어, 기존 벽, 다른 물체는 모두 막는다.
            if (_overlaps[index] != _floorCollider)
                return false;
        }

        return true;
    }

    public bool CanPlaceFor(Transform player, Vector3 position)
    {
        if (!IsFinite(position))
        {
            return false;
        }

        Vector3 toPosition = position - player.position;
        toPosition.y = 0f;
        Vector3 forward = player.forward;
        forward.y = 0f;
        if (toPosition.sqrMagnitude > MaxPlacementDistance * MaxPlacementDistance ||
            Vector3.Dot(forward, toPosition) <= 0f)
        {
            return false;
        }

        return CanPlace(position);
    }

    public bool TryPlace(NetworkRunner runner, Transform player, Vector3 position)
    {
        if (!runner.IsServer || _wallPrefab == null || runner.GetPhysicsScene() != PlacementPhysics)
        {
            return false;
        }

        Physics.SyncTransforms();
        if (!CanPlaceFor(player, position))
        {
            return false;
        }

        Quaternion rotation = Rotation;
        NetworkObject wall = runner.Spawn(_wallPrefab, position, rotation,
            onBeforeSpawned: (spawnRunner, obj) =>
                obj.GetComponent<PlacedWall>().Initialize(position, rotation, spawnRunner.Tick));
        Physics.SyncTransforms();
        return wall != null;
    }

    public bool TryGetFloorCells(out Vector2Int minimum, out Vector2Int size)
    {
        minimum = default;
        size = default;

        if (_floorCollider == null || !_floorCollider.enabled)
        {
            return false;
        }

        Bounds bounds = _floorCollider.bounds;
        Vector2 lower = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        Vector2 upper = new Vector2(float.NegativeInfinity, float.NegativeInfinity);

        for (int x = 0; x < 2; x++)
        {
            for (int y = 0; y < 2; y++)
            {
                for (int z = 0; z < 2; z++)
                {
                    Vector3 point = new Vector3(x == 0 ? bounds.min.x : bounds.max.x,
                        y == 0 ? bounds.min.y : bounds.max.y, z == 0 ? bounds.min.z : bounds.max.z);
                    Vector3 local = transform.InverseTransformPoint(point);
                    Vector2 cell = new Vector2(local.x, local.z);
                    lower = Vector2.Min(lower, cell);
                    upper = Vector2.Max(upper, cell);
                }
            }
        }

        minimum = new Vector2Int(Mathf.FloorToInt(lower.x + ContactTolerance), Mathf.FloorToInt(lower.y + ContactTolerance));
        Vector2Int maximum = new Vector2Int(Mathf.CeilToInt(upper.x - ContactTolerance), Mathf.CeilToInt(upper.y - ContactTolerance));
        size = maximum - minimum;

        return size.x > 0 && size.y > 0 && size.x <= SystemInfo.maxTextureSize && size.y <= SystemInfo.maxTextureSize;
    }

    internal Vector3 CellCenter(int x, int z)
    {
        return transform.TransformPoint(new Vector3(x + 0.5f, 0.5f, z + 0.5f));
    }

    private int GetOverlaps(Vector3 position)
    {
        // 완전히 맞닿은 이웃 칸이나 바닥을 겹침으로 오판하지 않도록 검사만 조금 줄인다.
        Vector3 halfExtents = Vector3.one * (CellSize * 0.5f - ContactTolerance);
        return PlacementPhysics.OverlapBox(position, halfExtents, _overlaps, Rotation,
            Physics.AllLayers, QueryTriggerInteraction.Collide);
    }

    private bool HasCharacterOverlap(Vector3 position)
    {
        // 넓게 찾은 뒤 실제 캡슐과 큐브를 비교하여 컨트롤러의 스킨 폭도 포함한다.
        int count = PlacementPhysics.OverlapBox(position, Vector3.one * 1.5f, _overlaps,
            Rotation, Physics.AllLayers, QueryTriggerInteraction.Collide);
        if (count == _overlaps.Length)
            return true;

        for (int index = 0; index < count; index++)
        {
            if (_overlaps[index] is CharacterController controller && CharacterOverlapsCell(controller, position))
                return true;
        }

        return false;
    }

    private bool CharacterOverlapsCell(CharacterController controller, Vector3 position)
    {
        Vector3 scale = controller.transform.lossyScale;
        float radius = controller.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z));
        float segmentHalfHeight = Mathf.Max(controller.height * Mathf.Abs(scale.y) * 0.5f - radius, 0f);
        Vector3 center = Quaternion.Inverse(Rotation) *
                         (controller.transform.TransformPoint(controller.center) - position);

        // 수직 캡슐의 중심 선분에서 큐브까지의 최단 거리가 반지름보다 작으면 겹친다.
        float dx = Mathf.Max(Mathf.Abs(center.x) - 0.5f, 0f);
        float dy = Mathf.Max(Mathf.Abs(center.y) - segmentHalfHeight - 0.5f, 0f);
        float dz = Mathf.Max(Mathf.Abs(center.z) - 0.5f, 0f);
        float innerRadius = Mathf.Max(radius - ContactTolerance, 0f);
        return dx * dx + dy * dy + dz * dz < innerRadius * innerRadius;
    }

    private bool HasFloorSupport(Vector3 position)
    {
        if (_floorCollider == null || !_floorCollider.enabled || !_floorCollider.gameObject.activeInHierarchy)
            return false;

        Vector3 up = transform.up;
        Vector3 right = transform.right * (0.5f - ContactTolerance);
        Vector3 forward = transform.forward * (0.5f - ContactTolerance);
        Vector3 bottom = position - up * 0.5f;

        // 네 모서리가 모두 바닥 위에 있어야 한다. 맵 바깥이나 가장자리에 걸친 설치를 막는다.
        for (int x = -1; x <= 1; x += 2)
        {
            for (int z = -1; z <= 1; z += 2)
            {
                Vector3 corner = bottom + right * x + forward * z;
                Ray ray = new Ray(corner + up, -up);
                if (!_floorCollider.Raycast(ray, out RaycastHit hit, 2f) ||
                    Mathf.Abs(Vector3.Dot(hit.point - corner, up)) > 0.02f)
                    return false;
            }
        }

        return true;
    }

    private static bool IsFinite(Vector3 position)
    {
        return !float.IsNaN(position.x) && !float.IsInfinity(position.x) &&
               !float.IsNaN(position.y) && !float.IsInfinity(position.y) &&
               !float.IsNaN(position.z) && !float.IsInfinity(position.z);
    }
}
