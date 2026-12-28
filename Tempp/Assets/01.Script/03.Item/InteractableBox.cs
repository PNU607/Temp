using System.Collections.Generic;
using Fusion;
using UnityEngine;

/// <summary>도둑이 재료를 넣고 꺼낼 수 있는 10칸 상자.</summary>
public sealed class InteractableBox : ThiefInteractable
{
    public const int SlotCount = 10;
    public const int InitialIngredientCount = 7;

    [Networked, Capacity(SlotCount)] public NetworkArray<int> Items => default;
    [Networked] public int ItemCount { get; private set; }

    [SerializeField] private Ingredient _ingredientList;

    public Ingredient IngredientList => _ingredientList;

    public override bool TryInteract(NetworkPlayer player)
    {
        return player != null && player.TryOpenBox(this);
    }

    public override void Spawned()
    {
        if (!Object.HasStateAuthority)
            return;

        ItemCount = 0;
        for (int index = 0; index < SlotCount; index++)
            Items.Set(index, 0);

        if (_ingredientList == null)
        {
            Debug.LogError("상자에 IngredientList SO를 연결해주세요.", this);
            return;
        }

        List<int> candidates = new List<int>();
        HashSet<string> ids = new HashSet<string>();
        for (int index = 0; index < _ingredientList.Ingredients.Count; index++)
        {
            IngredientData ingredient = _ingredientList.Ingredients[index];
            if (ingredient != null && !string.IsNullOrEmpty(ingredient.Id) &&
                ingredient.Icon != null && ids.Add(ingredient.Id))
                candidates.Add(index + 1);
        }

        int count = Mathf.Min(InitialIngredientCount, candidates.Count);
        for (int index = 0; index < count; index++)
        {
            int random = Random.Range(index, candidates.Count);
            (candidates[index], candidates[random]) = (candidates[random], candidates[index]);
            Items.Set(index, candidates[index]);
        }
        ItemCount = count;
    }

    public bool TryTakeIngredient(NetworkPlayer player, int ingredientKey)
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority ||
            !CanInteract(player) || player.OpenedBox != Object ||
            player.IngredientList != _ingredientList || ingredientKey <= 0)
            return false;

        // 위치 대신 재료 키를 확인한다. 다른 사람이 먼저 가져가 슬롯이 당겨져도
        // 클릭했던 재료만 가져가며, 같은 재료를 두 번 가져갈 수 없다.
        int slot = -1;
        for (int index = 0; index < ItemCount; index++)
        {
            if (Items[index] == ingredientKey)
            {
                slot = index;
                break;
            }
        }

        // 보관에 성공한 경우에만 상자에서 제거한다. 가득 찼다면 상자도 그대로다.
        if (slot < 0 || !player.TryStoreIngredient(ingredientKey))
            return false;

        for (int index = slot; index < ItemCount - 1; index++)
            Items.Set(index, Items[index + 1]);
        Items.Set(ItemCount - 1, 0);
        ItemCount--;
        return true;
    }

    public bool TryReturnIngredient(NetworkPlayer player, int ingredientKey)
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority ||
            !CanInteract(player) || player.OpenedBox != Object ||
            player.IngredientList != _ingredientList || ingredientKey <= 0 || ItemCount >= SlotCount)
            return false;

        // 상자에 자리가 있고 실제로 보유한 재료일 때만 옮긴다.
        if (!player.TryRemoveIngredient(ingredientKey))
            return false;

        Items.Set(ItemCount, ingredientKey);
        ItemCount++;
        return true;
    }

}
