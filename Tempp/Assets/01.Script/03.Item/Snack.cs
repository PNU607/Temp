using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class SnackData
{
    [Serializable]
    public sealed class RecipeIngredient
    {
        [SerializeField] private string _ingredientId;

        public string IngredientId => _ingredientId;
    }

    [SerializeField] private string _id;
    [SerializeField] private Sprite _icon;

    [Header("Recipe")]
    [SerializeField, Tooltip("조합에 필요한 재료 ID 목록.")]
    private List<RecipeIngredient> _recipe = new List<RecipeIngredient>();

    public string Id => _id;
    public Sprite Icon => _icon;
    public IReadOnlyList<RecipeIngredient> Recipe => _recipe;
}

/// <summary>
/// 하나의 SO에서 전체 과자 목록과 조합식을 관리한다.
/// </summary>
[CreateAssetMenu(fileName = "SnackList", menuName = "ScriptableObject/Items/Snack List")]
public sealed class Snack : ScriptableObject
{
    public const int RecipeSize = 3;

    [SerializeField] private Ingredient _ingredientList;
    [SerializeField] private List<SnackData> _snacks = new List<SnackData>();

    public Ingredient IngredientList => _ingredientList;
    public IReadOnlyList<SnackData> Snacks => _snacks;

    public SnackData GetByKey(int key)
    {
        return key > 0 && key <= _snacks.Count ? _snacks[key - 1] : null;
    }

    public bool HasValidRecipe(SnackData snack)
    {
        if (snack == null || string.IsNullOrEmpty(snack.Id) || _ingredientList == null ||
            snack.Recipe.Count != RecipeSize)
            return false;

        foreach (SnackData.RecipeIngredient ingredient in snack.Recipe)
        {
            if (ingredient == null || _ingredientList.GetKeyById(ingredient.IngredientId) == 0)
                return false;
        }
        return true;
    }

    public SnackData GetById(string id)
    {
        if (string.IsNullOrEmpty(id))
            return null;

        return _snacks.Find(snack => snack != null && snack.Id == id);
    }
}
