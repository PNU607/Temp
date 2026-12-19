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
    [SerializeField] private Ingredient _ingredientList;
    [SerializeField] private List<SnackData> _snacks = new List<SnackData>();

    public Ingredient IngredientList => _ingredientList;
    public IReadOnlyList<SnackData> Snacks => _snacks;

    public SnackData GetById(string id)
    {
        if (string.IsNullOrEmpty(id))
            return null;

        return _snacks.Find(snack => snack != null && snack.Id == id);
    }
}
