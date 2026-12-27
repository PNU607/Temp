using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>로컬 도둑이 제작하는 동안 화면 아래에 0~100% 진행바를 표시한다.</summary>
public sealed class CraftingProgressUI : MonoBehaviour
{
    [SerializeField] private CanvasGroup _visibility;
    [SerializeField] private Scrollbar _progress;
    [SerializeField] private TMP_Text _percentage;

    private NetworkPlayer _player;
    private int _completedCount;
    private float _showCompletedUntil;

    private void Awake()
    {
        Hide();
    }

    public void Bind(NetworkPlayer player)
    {
        if (player == null || player.Object == null || !player.Object.IsValid ||
            !player.Object.HasInputAuthority || _player == player)
            return;

        _player = player;
        _completedCount = player.CraftedSnackCount;
        _showCompletedUntil = 0f;
    }

    public void Unbind(NetworkPlayer player)
    {
        if (_player != player)
            return;
        _player = null;
        Hide();
    }

    private void LateUpdate()
    {
        if (_player == null || _player.Object == null || !_player.Object.IsValid ||
            !_player.Object.HasInputAuthority || _player.Role != PlayerRole.Thief)
        {
            Hide();
            return;
        }

        if (_completedCount != _player.CraftedSnackCount)
        {
            _completedCount = _player.CraftedSnackCount;
            _showCompletedUntil = Time.unscaledTime + .2f;
        }

        bool crafting = _player.IsCrafting;
        if (!crafting && Time.unscaledTime >= _showCompletedUntil)
        {
            Hide();
            return;
        }

        float progress = crafting ? _player.CraftingProgress : 1f;
        _visibility.alpha = 1f;
        _progress.size = progress;
        _progress.value = 0f;
        _percentage.text = $"Baking  {Mathf.FloorToInt(progress * 100f)}%";
    }

    private void Hide()
    {
        _visibility.alpha = 0f;
        _visibility.interactable = false;
        _visibility.blocksRaycasts = false;
        _showCompletedUntil = 0f;
        _progress.size = 0f;
        _progress.value = 0f;
    }
}
