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

    public Snack SnackList => _snackList;

    public override void Spawned()
    {
        if (!Object.HasStateAuthority)
            return;

        TargetCount = 0;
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
