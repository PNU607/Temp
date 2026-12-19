using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class IngredientData
{
    [SerializeField] private string _id;
    [SerializeField] private Sprite _icon;

    public string Id => _id;
    public Sprite Icon => _icon;
}

/// <summary>
/// 하나의 SO에서 전체 재료 목록을 관리한다.
/// </summary>
[CreateAssetMenu(fileName = "IngredientList", menuName = "ScriptableObject/Items/Ingredient List")]
public sealed class Ingredient : ScriptableObject
{
    [SerializeField] private List<IngredientData> _ingredients = new List<IngredientData>();

    public IReadOnlyList<IngredientData> Ingredients => _ingredients;

    public IngredientData GetById(string id)
    {
        if (string.IsNullOrEmpty(id))
            return null;

        return _ingredients.Find(ingredient => ingredient != null && ingredient.Id == id);
    }
}
