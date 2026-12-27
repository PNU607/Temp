using UnityEngine;
using UnityEngine.Events;

/// <summary>씬에 미리 배치한 5칸을 로컬 도둑의 보유 재료에 연결한다.</summary>
[RequireComponent(typeof(CanvasGroup))]
public sealed class InventoryUI : MonoBehaviour
{
    [SerializeField] private CanvasGroup _visibility;
    [SerializeField] private IngredientSlotUI[] _slots = new IngredientSlotUI[NetworkPlayer.InventoryCapacity];

    private NetworkPlayer _player;
    private UnityAction[] _returnActions;

    private void Awake()
    {
        _visibility.alpha = 0f;
        _visibility.interactable = false;
        _visibility.blocksRaycasts = false;

        _returnActions = new UnityAction[_slots.Length];
        for (int index = 0; index < _slots.Length; index++)
        {
            int slotIndex = index;
            _returnActions[index] = () => ReturnIngredient(slotIndex);
            if (_slots[index] != null && _slots[index].Button != null)
                _slots[index].Button.onClick.AddListener(_returnActions[index]);
        }
    }

    public void Bind(NetworkPlayer player)
    {
        if (player == null || player.Object == null || !player.Object.IsValid || !player.Object.HasInputAuthority)
            return;

        _player = player;
        Refresh();
    }

    public void Unbind(NetworkPlayer player)
    {
        if (_player != player)
            return;
        _player = null;
        _visibility.alpha = 0f;
        _visibility.interactable = false;
        _visibility.blocksRaycasts = false;
        foreach (IngredientSlotUI slot in _slots)
        {
            slot.SetIngredient(0, null);
            slot.SetInteractable(false);
        }
    }

    private void LateUpdate()
    {
        Refresh();
    }

    private void Refresh()
    {
        bool visible = _player != null && _player.Object != null && _player.Object.IsValid &&
                       _player.Object.HasInputAuthority && _player.Role == PlayerRole.Thief;
        _visibility.alpha = visible ? 1f : 0f;
        bool canReturn = visible && CanReturnToOpenedBox(out _);
        _visibility.interactable = canReturn;
        _visibility.blocksRaycasts = canReturn;
        if (!visible)
            return;

        for (int index = 0; index < _slots.Length; index++)
        {
            int key = index < _player.InventoryCount ? _player.InventoryItems[index] : 0;
            _slots[index].SetIngredient(key, _player.IngredientList.GetByKey(key)?.Icon);
            _slots[index].SetInteractable(canReturn && key > 0);
        }
    }

    private bool CanReturnToOpenedBox(out InteractableBox box)
    {
        box = null;
        return _player != null && _player.Object != null && _player.Object.IsValid &&
               _player.Object.HasInputAuthority && _player.Role == PlayerRole.Thief &&
               _player.IsLocalBoxPanelOpen && _player.IsBoxPanelOpen && _player.OpenedBox.IsValid &&
               _player.OpenedBox.TryGetComponent(out box) && box.CanInteract(_player) &&
               box.IngredientList == _player.IngredientList && box.ItemCount < InteractableBox.SlotCount;
    }

    private void ReturnIngredient(int slotIndex)
    {
        if (!CanReturnToOpenedBox(out InteractableBox box))
            return;

        int key = _slots[slotIndex].IngredientKey;
        if (key > 0)
            _player.RPC_ReturnIngredient(box.Object.Id, key);
    }

    private void OnDestroy()
    {
        if (_returnActions == null)
            return;

        for (int index = 0; index < _slots.Length; index++)
        {
            if (_slots[index] != null && _slots[index].Button != null)
                _slots[index].Button.onClick.RemoveListener(_returnActions[index]);
        }
    }
}
