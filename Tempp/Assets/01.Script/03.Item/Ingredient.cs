using UnityEngine;

/// <summary>
/// 재료의 이름과 UI 아이콘을 관리하는 데이터. 보유 수량은 인벤토리에서 별도로 관리한다.
/// </summary>
[CreateAssetMenu(fileName = "Ingredient_New", menuName = "ScriptableObject/Items/Ingredient")]
public sealed class Ingredient : ScriptableObject
{
    [Header("Identity")]
    [SerializeField, Tooltip("저장이나 네트워크에서 사용할 고유 ID. 이름을 바꿔도 이 값은 유지한다.")]
    private string _id;
    [SerializeField] private string _koreanName;
    [SerializeField] private string _englishName;

    [Header("UI")]
    [SerializeField] private Sprite _icon;

    public string Id => _id;
    public string KoreanName => _koreanName;
    public string EnglishName => _englishName;
    public Sprite Icon => _icon;
}
