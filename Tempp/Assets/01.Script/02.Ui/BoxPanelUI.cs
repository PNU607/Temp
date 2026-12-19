using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>로컬 플레이어의 상자 패널과 마우스/입력 잠금을 관리한다.</summary>
public sealed class BoxPanelUI : MonoBehaviour
{
    [SerializeField] private GameObject _panelRoot;
    [SerializeField] private Button _closeButton;

    private NetworkPlayer _player;
    private InteractableBox _box;

    public bool IsOpen => _player != null && _panelRoot != null && _panelRoot.activeSelf;

    private void Awake()
    {
        if (_closeButton != null)
            _closeButton.onClick.AddListener(Close);
        if (_panelRoot != null)
            _panelRoot.SetActive(false);
    }

    public void Show(NetworkPlayer player, InteractableBox box)
    {
        Hide();
        _player = player;
        _box = box;
        _panelRoot.SetActive(true);
        player.SetBoxPanelInputBlocked(true);
        _closeButton.Select();
    }

    public void Close()
    {
        NetworkPlayer player = _player;
        Hide();
        if (player != null && player.Object != null && player.Object.IsValid && player.Object.HasInputAuthority)
            player.RPC_CloseBox();
    }

    public void HideFor(NetworkPlayer player)
    {
        if (_player == player)
            Hide();
    }

    private void Hide()
    {
        NetworkPlayer player = _player;
        _player = null;
        _box = null;
        if (_panelRoot != null)
            _panelRoot.SetActive(false);
        if (player != null)
            player.SetBoxPanelInputBlocked(false);
    }

    private void Update()
    {
        if (!IsOpen)
            return;

        if (_box == null || !_box.isActiveAndEnabled ||
            _player.Object == null || !_player.Object.IsValid ||
            !_player.Object.HasInputAuthority || _player.Role != PlayerRole.Thief ||
            (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame))
        {
            Close();
        }
    }

    private void OnDisable()
    {
        Close();
    }

    private void OnDestroy()
    {
        if (_closeButton != null)
            _closeButton.onClick.RemoveListener(Close);
    }
}
