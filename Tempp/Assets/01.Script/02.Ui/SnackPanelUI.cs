using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>과자 이미지와 조합 재료 3개를 표시하는 기존 SnackPanel 프리팹의 컨트롤러.</summary>
public sealed class SnackPanelUI : MonoBehaviour
{
    [SerializeField] private Image _snackImage;
    [SerializeField] private Image[] _ingredientImages = new Image[Snack.RecipeSize];
    [SerializeField] private Sprite _emptySprite;

    private readonly int[] _ingredientKeys = new int[Snack.RecipeSize];
    private Graphic[] _graphics;
    private Color[] _originalColors;

    public string SnackId { get; private set; }
    public bool IsCompleted { get; private set; }

    public void Show(SnackData snack, Ingredient ingredients)
    {
        if (snack == null || ingredients == null)
        {
            Clear();
            return;
        }

        SnackId = snack.Id;
        SetCompleted(false);
        SetImage(_snackImage, snack.Icon);
        for (int index = 0; index < _ingredientKeys.Length; index++)
        {
            _ingredientKeys[index] = index < snack.Recipe.Count && snack.Recipe[index] != null
                ? ingredients.GetKeyById(snack.Recipe[index].IngredientId)
                : 0;
        }

        // SO의 재료 목록 순서(1번부터)를 기준으로 왼쪽에서 오른쪽으로 정렬한다.
        Array.Sort(_ingredientKeys);
        for (int index = 0; index < _ingredientImages.Length; index++)
            SetImage(_ingredientImages[index], ingredients.GetByKey(_ingredientKeys[index])?.Icon);
    }

    public void Clear()
    {
        SnackId = null;
        SetCompleted(false);
        SetImage(_snackImage, null);
        foreach (Image image in _ingredientImages)
            SetImage(image, null);
    }

    public void SetCompleted(bool completed)
    {
        if (IsCompleted == completed)
            return;

        if (_graphics == null)
        {
            _graphics = GetComponentsInChildren<Graphic>(true);
            _originalColors = new Color[_graphics.Length];
            for (int index = 0; index < _graphics.Length; index++)
                _originalColors[index] = _graphics[index].color;
        }

        IsCompleted = completed;
        float brightness = completed ? .55f : 1f;
        for (int index = 0; index < _graphics.Length; index++)
        {
            Color color = _originalColors[index];
            _graphics[index].color = new Color(color.r * brightness, color.g * brightness,
                color.b * brightness, color.a);
        }
    }

    private void SetImage(Image image, Sprite sprite)
    {
        image.sprite = sprite != null ? sprite : _emptySprite;
        image.preserveAspect = true;
        image.raycastTarget = false;
    }
}
