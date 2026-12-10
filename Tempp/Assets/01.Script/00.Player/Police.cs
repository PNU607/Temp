using UnityEngine;
using Fusion;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// 경찰 스크립트
/// </summary>
public class Police : Player
{
    [Header("Catch")]
    [SerializeField, Min(0f)] private float _catchRange = 2f;
    [SerializeField, Range(0f, 360f)] private float _viewAngle = 150f;

    [Header("Wall Placement (R)")]
    [SerializeField] private Color _validPlacementColor = new Color(0.2f, 1f, 0.45f, 0.3f);
    [SerializeField] private Color _blockedPlacementColor = new Color(1f, 0.2f, 0.2f, 0.3f);

    private NetworkPlayer _networkPlayer;
    private WallPlacementGrid _wallGrid;
    private GameObject _wallPreview;
    private Renderer _previewRenderer;
    private MaterialPropertyBlock _previewProperties;
    private Vector3 _placementPosition;
    private bool _isPlacingWall;
    private bool _canPlaceWall;
    private bool _awaitingPlacement;
    private int _placementRequestId;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private void Awake()
    {
        _moveSpeed = 3f;
        _networkPlayer = GetComponent<NetworkPlayer>();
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

    private void Update()
    {
        // 미리보기와 R/마우스 입력은 자신이 조종하는 경찰에서만 처리한다.
        if (_networkPlayer.Object == null || !_networkPlayer.Object.IsValid ||
            !_networkPlayer.Object.HasInputAuthority)
            return;

        Keyboard keyboard = Keyboard.current;
        if (!Application.isFocused || Cursor.lockState != CursorLockMode.Locked ||
            (keyboard != null && keyboard.escapeKey.wasPressedThisFrame))
        {
            if (_isPlacingWall)
                CancelWallPlacement();
            return;
        }

        if (keyboard != null && keyboard.rKey.wasPressedThisFrame)
        {
            if (_isPlacingWall)
                CancelWallPlacement();
            else
                BeginWallPlacement();
            return;
        }

        Mouse mouse = Mouse.current;
        if (!_isPlacingWall || _awaitingPlacement || mouse == null ||
            !mouse.leftButton.wasPressedThisFrame)
            return;

        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
            return;

        RefreshWallPreview();
        if (!_canPlaceWall)
            return;

        _awaitingPlacement = true;
        _placementRequestId++;
        _networkPlayer.RPC_RequestWallPlacement(_placementPosition, _placementRequestId);
    }

    private void LateUpdate()
    {
        if (_isPlacingWall)
            RefreshWallPreview();
    }

    private void BeginWallPlacement()
    {
        if (!FindWallGrid() || _wallGrid.PreviewMaterial == null)
        {
            Debug.LogWarning("Paving 1m의 WallPlacementGrid 설정을 확인해주세요.", this);
            return;
        }

        _wallPreview = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _wallPreview.name = "Wall Placement Preview";
        _wallPreview.hideFlags = HideFlags.DontSave;
        _wallPreview.layer = 2; // Ignore Raycast
        _wallPreview.GetComponent<Collider>().enabled = false;
        _networkPlayer.Runner.MoveToRunnerScene(_wallPreview);

        _previewRenderer = _wallPreview.GetComponent<Renderer>();
        _previewRenderer.sharedMaterial = _wallGrid.PreviewMaterial;
        _previewRenderer.shadowCastingMode = ShadowCastingMode.Off;
        _previewRenderer.receiveShadows = false;
        _previewProperties = new MaterialPropertyBlock();
        _isPlacingWall = true;
        _awaitingPlacement = false;
        RefreshWallPreview();
    }

    private void RefreshWallPreview()
    {
        if (_wallGrid == null || _wallPreview == null)
        {
            CancelWallPlacement();
            return;
        }

        bool hasCandidate = _wallGrid.TryGetCandidate(transform, out _placementPosition);
        _canPlaceWall = hasCandidate && _wallGrid.CanPlace(_placementPosition);
        _wallPreview.SetActive(hasCandidate);
        if (!hasCandidate)
            return;

        _wallPreview.transform.SetPositionAndRotation(_placementPosition, _wallGrid.Rotation);
        _wallPreview.transform.localScale = Vector3.one;
        _previewProperties.SetColor(BaseColorId, _canPlaceWall ? _validPlacementColor : _blockedPlacementColor);
        _previewRenderer.SetPropertyBlock(_previewProperties);
    }

    // 호스트가 RPC를 받은 뒤 호출한다. 클라이언트의 미리보기 판정을 그대로 믿지 않는다.
    public bool TryPlaceWall(Vector3 position)
    {
        return FindWallGrid() && _wallGrid.TryPlace(_networkPlayer.Runner, transform, position);
    }

    public void OnWallPlacementResult(int requestId, bool placed)
    {
        // 취소한 이전 설치 요청의 응답이 새 미리보기를 닫지 않도록 구분한다.
        if (requestId != _placementRequestId || !_isPlacingWall)
            return;

        _awaitingPlacement = false;
        if (placed)
            CancelWallPlacement();
    }

    public void CancelWallPlacement()
    {
        _isPlacingWall = false;
        _canPlaceWall = false;
        _awaitingPlacement = false;
        _placementRequestId++;
        if (_wallPreview != null)
        {
            _wallPreview.SetActive(false);
            Destroy(_wallPreview);
        }

        _wallPreview = null;
        _previewRenderer = null;
        _previewProperties = null;
    }

    private bool FindWallGrid()
    {
        if (_wallGrid == null)
            _wallGrid = WallPlacementGrid.FindForRunner(_networkPlayer.Runner);
        return _wallGrid != null;
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus && _isPlacingWall)
            CancelWallPlacement();
    }

    private void OnDisable()
    {
        CancelWallPlacement();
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
