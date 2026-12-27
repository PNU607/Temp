using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>로컬 플레이어의 상자 패널과 마우스/입력 잠금을 관리한다.</summary>
public sealed class BoxPanelUI : MonoBehaviour
{
    [SerializeField] private GameObject _panelRoot;
    [SerializeField] private Button _closeButton;
    [SerializeField] private IngredientSlotUI[] _slots = new IngredientSlotUI[InteractableBox.SlotCount];
    [SerializeField] private TMP_Text _hint;

    private NetworkPlayer _player;
    private InteractableBox _box;
    private int _displayedItemCount = -1;
    private readonly int[] _previousKeys = new int[InteractableBox.SlotCount];
    private readonly Vector3[] _previousPositions = new Vector3[InteractableBox.SlotCount];
    private UnityAction[] _takeActions;

    public bool IsOpen => _player != null && _panelRoot != null && _panelRoot.activeSelf;

    private void Awake()
    {
        _takeActions = new UnityAction[_slots.Length];
        for (int index = 0; index < _slots.Length; index++)
        {
            int slotIndex = index;
            _takeActions[index] = () => TakeIngredient(slotIndex);
            if (_slots[index] != null && _slots[index].Button != null)
                _slots[index].Button.onClick.AddListener(_takeActions[index]);
        }
        if (_closeButton != null)
            _closeButton.onClick.AddListener(Close);
        if (_panelRoot != null)
            _panelRoot.SetActive(false);
    }

    public void Show(NetworkPlayer player, InteractableBox box)
    {
        Hide();
        if (player == null || player.Object == null || !player.Object.IsValid ||
            !player.Object.HasInputAuthority || player.Role != PlayerRole.Thief || box == null)
            return;
        _player = player;
        _box = box;
        _displayedItemCount = -1;
        _panelRoot.SetActive(true);
        player.SetBoxPanelInputBlocked(true);
        Canvas.ForceUpdateCanvases();
        RefreshContents(false);
        _closeButton.Select();
    }

    private void TakeIngredient(int slotIndex)
    {
        if (!IsOpen || _player.Role != PlayerRole.Thief || _player.IsInventoryFull ||
            !_player.Object.HasInputAuthority || _box.Object == null || !_box.Object.IsValid)
            return;

        int key = _slots[slotIndex].IngredientKey;
        if (key > 0)
            _player.RPC_TakeIngredient(_box.Object.Id, key);
    }

    private void RefreshContents(bool animate)
    {
        bool contentsChanged = _displayedItemCount != _box.ItemCount;
        for (int index = 0; index < _slots.Length && !contentsChanged; index++)
        {
            int key = index < _box.ItemCount ? _box.Items[index] : 0;
            contentsChanged = _slots[index].IngredientKey != key;
        }

        if (contentsChanged)
        {
            for (int index = 0; index < _slots.Length; index++)
            {
                _previousKeys[index] = _slots[index].IngredientKey;
                _previousPositions[index] = _slots[index].IconPosition;
            }

            _displayedItemCount = _box.ItemCount;
            for (int index = 0; index < _slots.Length; index++)
            {
                int key = index < _displayedItemCount ? _box.Items[index] : 0;
                Vector3? previousPosition = null;
                if (animate && key > 0)
                {
                    for (int previous = 0; previous < _slots.Length; previous++)
                    {
                        if (_previousKeys[previous] != key || previous == index)
                            continue;
                        previousPosition = _previousPositions[previous];
                        break;
                    }
                }
                _slots[index].SetIngredient(key, _box.IngredientList.GetByKey(key)?.Icon, previousPosition);
            }
        }

        bool canTake = _player.Role == PlayerRole.Thief && !_player.IsInventoryFull;
        foreach (IngredientSlotUI slot in _slots)
            slot.SetInteractable(canTake && slot.IngredientKey > 0);
        if (_hint != null)
            _hint.text = _player.IsInventoryFull
                ? "Inventory full (5/5) / Click inventory to return / Esc to close"
                : "Click box to take / Click inventory to return / Esc to close";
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
            return;
        }
    }

    private void LateUpdate()
    {
        // 인벤토리와 같은 시점에 그려, 획득한 프레임에도 두 UI를 함께 갱신한다.
        if (IsOpen)
            RefreshContents(true);
    }

    private void OnDisable()
    {
        Close();
    }

    private void OnDestroy()
    {
        if (_takeActions != null)
        {
            for (int index = 0; index < _slots.Length; index++)
            {
                if (_slots[index] != null && _slots[index].Button != null)
                    _slots[index].Button.onClick.RemoveListener(_takeActions[index]);
            }
        }
        if (_closeButton != null)
            _closeButton.onClick.RemoveListener(Close);
    }
}
