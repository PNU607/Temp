using UnityEngine;

/// <summary>미리 배치한 패널 3개를 방의 동기화된 목표 목록에 연결한다.</summary>
public sealed class RandomSnackUI : MonoBehaviour
{
    [SerializeField] private SnackObjectives _objectives;
    [SerializeField] private SnackPanelUI[] _panels = new SnackPanelUI[SnackObjectives.SlotCount];

    private readonly int[] _displayedKeys = new int[SnackObjectives.SlotCount];

    private void Awake()
    {
        foreach (SnackPanelUI panel in _panels)
        {
            if (panel != null)
                panel.Clear();
        }
    }

    private void OnEnable()
    {
        for (int index = 0; index < _displayedKeys.Length; index++)
            _displayedKeys[index] = -1;
    }

    private void LateUpdate()
    {
        bool ready = _objectives != null && _objectives.Object != null && _objectives.Object.IsValid;
        for (int index = 0; index < _panels.Length; index++)
        {
            int key = ready && index < _objectives.TargetCount ? _objectives.TargetKeys[index] : 0;
            if (_panels[index] == null)
                continue;

            if (_displayedKeys[index] != key)
            {
                _displayedKeys[index] = key;
                if (key == 0)
                    _panels[index].Clear();
                else
                    _panels[index].Show(_objectives.SnackList.GetByKey(key), _objectives.SnackList.IngredientList);
            }

            _panels[index].SetCompleted(ready && _objectives.IsCompleted(index));
        }
    }
}
