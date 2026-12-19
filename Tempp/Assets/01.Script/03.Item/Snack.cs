using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 과자의 이름, UI 아이콘, 한 개를 만드는 데 필요한 조합식을 관리한다.
/// </summary>
[CreateAssetMenu(fileName = "Snack_New", menuName = "ScriptableObject/Items/Snack")]
public sealed class Snack : ScriptableObject
{
    [Serializable]
    public sealed class RecipeIngredient
    {
        [SerializeField] private Ingredient _ingredient;
        [SerializeField, Min(1)] private int _amount = 1;

        public Ingredient Ingredient => _ingredient;
        public int Amount => _amount;
    }

    [Header("Identity")]
    [SerializeField, Tooltip("저장이나 네트워크에서 사용할 고유 ID. 이름을 바꿔도 이 값은 유지한다.")]
    private string _id;
    [SerializeField] private string _koreanName;
    [SerializeField] private string _englishName;

    [Header("UI")]
    [SerializeField] private Sprite _icon;

    [Header("Recipe")]
    [SerializeField, Tooltip("과자 한 개를 만드는 데 필요한 재료와 수량.")]
    private List<RecipeIngredient> _recipe = new List<RecipeIngredient>();

    public string Id => _id;
    public string KoreanName => _koreanName;
    public string EnglishName => _englishName;
    public Sprite Icon => _icon;
    public IReadOnlyList<RecipeIngredient> Recipe => _recipe;
}
