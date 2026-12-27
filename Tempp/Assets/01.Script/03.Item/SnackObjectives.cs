using System.Collections.Generic;
using Fusion;
using UnityEngine;

/// <summary>게임 시작 시 방 전체가 공유할 과자 목표 3개를 한 번만 선택한다.</summary>
[DisallowMultipleComponent, RequireComponent(typeof(NetworkObject))]
public sealed class SnackObjectives : NetworkBehaviour
{
    public const int SlotCount = 3;

    [SerializeField] private Snack _snackList;

    [Networked, Capacity(SlotCount)] public NetworkArray<int> TargetKeys => default;
    [Networked] public int TargetCount { get; private set; }
    [Networked] public int CompletedMask { get; private set; }

    public Snack SnackList => _snackList;

    public static SnackObjectives FindForRunner(NetworkRunner runner)
    {
        foreach (SnackObjectives objectives in FindObjectsByType<SnackObjectives>(FindObjectsSortMode.None))
        {
            if (objectives.Object != null && objectives.Object.IsValid && objectives.Runner == runner)
                return objectives;
        }
        return null;
    }

    public bool IsCompleted(int slot)
    {
        return Object != null && Object.IsValid && slot >= 0 && slot < TargetCount &&
               (CompletedMask & (1 << slot)) != 0;
    }

    public bool CanCraftTarget(NetworkPlayer player, int slot)
    {
        return Object != null && Object.IsValid && player != null && player.Runner == Runner &&
               slot >= 0 && slot < TargetCount && !IsCompleted(slot) && _snackList != null &&
               player.CanCraftSnack(_snackList, _snackList.GetByKey(TargetKeys[slot]));
    }

    public bool TryFindCraftableTarget(NetworkPlayer player, out int slot)
    {
        // TargetKeys와 UI 패널 배열은 모두 위에서 아래 순서다.
        for (slot = 0; slot < TargetCount; slot++)
        {
            if (CanCraftTarget(player, slot))
                return true;
        }
        slot = -1;
        return false;
    }

    internal bool TryCompleteTarget(NetworkPlayer player, int slot)
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority ||
            !CanCraftTarget(player, slot) ||
            !player.TryConsumeRecipe(_snackList, _snackList.GetByKey(TargetKeys[slot])))
            return false;

        CompletedMask |= 1 << slot;
        return true;
    }

    public override void Spawned()
    {
        if (!Object.HasStateAuthority)
            return;

        TargetCount = 0;
        CompletedMask = 0;
        for (int index = 0; index < SlotCount; index++)
            TargetKeys.Set(index, 0);

        if (_snackList == null)
        {
            Debug.LogError("SnackObjectives에 SnackList SO를 연결해주세요.", this);
            return;
        }

        List<int> candidates = new List<int>();
        HashSet<string> ids = new HashSet<string>();
        for (int index = 0; index < _snackList.Snacks.Count; index++)
        {
            SnackData snack = _snackList.Snacks[index];
            if (_snackList.HasValidRecipe(snack) && ids.Add(snack.Id))
                candidates.Add(index + 1);
        }

        int count = Mathf.Min(SlotCount, candidates.Count);
        for (int index = 0; index < count; index++)
        {
            int random = Random.Range(index, candidates.Count);
            (candidates[index], candidates[random]) = (candidates[random], candidates[index]);
            TargetKeys.Set(index, candidates[index]);
        }
        TargetCount = count;

        if (count < SlotCount)
            Debug.LogError("재료 3개가 정상적으로 연결된 과자가 3종 이상 필요해요.", this);
    }
}
