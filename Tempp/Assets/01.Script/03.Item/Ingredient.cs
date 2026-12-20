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

    // 네트워크에는 목록의 위치 + 1을 보낸다. 0은 재료가 없는 빈칸이다.
    public IngredientData GetByKey(int key)
    {
        return key > 0 && key <= _ingredients.Count ? _ingredients[key - 1] : null;
    }

    public int GetKeyById(string id)
    {
        if (string.IsNullOrEmpty(id))
            return 0;

        int index = _ingredients.FindIndex(ingredient => ingredient != null && ingredient.Id == id);
        return index + 1;
    }

    public IngredientData GetById(string id)
    {
        if (string.IsNullOrEmpty(id))
            return null;

        return _ingredients.Find(ingredient => ingredient != null && ingredient.Id == id);
    }
}
