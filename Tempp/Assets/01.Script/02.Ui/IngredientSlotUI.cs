using UnityEngine;
using UnityEngine.UI;

/// <summary>미리 배치한 빈 슬롯 위에 재료 이미지를 표시하고 이동시킨다.</summary>
public sealed class IngredientSlotUI : MonoBehaviour
{
    [SerializeField] private Image _icon;
    [SerializeField] private Button _button;
    [SerializeField, Min(.01f)] private float _slideDuration = .18f;

    private Vector2 _slideFrom;
    private float _slideElapsed;
    private bool _sliding;
    private bool _canInteract;

    public int IngredientKey { get; private set; }
    public Button Button => _button;
    public Vector3 IconPosition => _icon.rectTransform.position;

    public void SetIngredient(int key, Sprite sprite, Vector3? previousPosition = null)
    {
        if (IngredientKey == key && _icon.sprite == sprite)
            return;

        IngredientKey = key;
        _icon.sprite = sprite;
        _icon.enabled = key > 0 && sprite != null;
        _icon.rectTransform.anchoredPosition = Vector2.zero;
        _sliding = _icon.enabled && previousPosition.HasValue;
        if (_sliding)
        {
            _icon.rectTransform.position = previousPosition.Value;
            _slideFrom = _icon.rectTransform.anchoredPosition;
            _slideElapsed = 0f;
        }
    }

    public void SetInteractable(bool interactable)
    {
        _canInteract = interactable;
        if (_button != null)
            _button.interactable = interactable && !_sliding;
    }

    private void Update()
    {
        if (!_sliding)
            return;

        _slideElapsed += Time.unscaledDeltaTime;
        float progress = Mathf.Clamp01(_slideElapsed / _slideDuration);
        _icon.rectTransform.anchoredPosition = Vector2.LerpUnclamped(
            _slideFrom, Vector2.zero, Mathf.SmoothStep(0f, 1f, progress));
        if (progress >= 1f)
        {
            _sliding = false;
            if (_button != null)
                _button.interactable = _canInteract;
        }
    }

    private void OnDisable()
    {
        _sliding = false;
        if (_icon != null)
            _icon.rectTransform.anchoredPosition = Vector2.zero;
    }
}
