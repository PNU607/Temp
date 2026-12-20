using UnityEngine;

/// <summary>씬에 미리 배치한 5칸을 로컬 도둑의 보유 재료에 연결한다.</summary>
[RequireComponent(typeof(CanvasGroup))]
public sealed class InventoryUI : MonoBehaviour
{
    [SerializeField] private CanvasGroup _visibility;
    [SerializeField] private IngredientSlotUI[] _slots = new IngredientSlotUI[NetworkPlayer.InventoryCapacity];

    private NetworkPlayer _player;
    private int _displayedCount = -1;

    private void Awake()
    {
        _visibility.alpha = 0f;
        _visibility.interactable = false;
        _visibility.blocksRaycasts = false;
    }

    public void Bind(NetworkPlayer player)
    {
        if (player == null || player.Object == null || !player.Object.IsValid || !player.Object.HasInputAuthority)
            return;

        _player = player;
        _displayedCount = -1;
        Refresh();
    }

    public void Unbind(NetworkPlayer player)
    {
        if (_player != player)
            return;
        _player = null;
        _displayedCount = -1;
        _visibility.alpha = 0f;
        foreach (IngredientSlotUI slot in _slots)
            slot.SetIngredient(0, null);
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
        if (!visible || _displayedCount == _player.InventoryCount)
            return;

        _displayedCount = _player.InventoryCount;
        for (int index = 0; index < _slots.Length; index++)
        {
            int key = index < _displayedCount ? _player.InventoryItems[index] : 0;
            _slots[index].SetIngredient(key, _player.IngredientList.GetByKey(key)?.Icon);
        }
    }
}
