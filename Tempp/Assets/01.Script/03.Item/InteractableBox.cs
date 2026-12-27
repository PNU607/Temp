using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>씬에 배치하는 1m 상자. 강조 표시는 조종 중인 도둑에게만 보인다.</summary>
[ExecuteAlways, DisallowMultipleComponent]
[RequireComponent(typeof(NetworkObject), typeof(BoxCollider))]
public sealed class InteractableBox : NetworkBehaviour
{
    public const int SlotCount = 10;
    public const int InitialIngredientCount = 7;

    [Networked, Capacity(SlotCount)] public NetworkArray<int> Items => default;
    [Networked] public int ItemCount { get; private set; }

    private static readonly HashSet<InteractableBox> Boxes = new HashSet<InteractableBox>();
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorProperty = Shader.PropertyToID("_Color");

    [SerializeField] private Transform _visual;
    [SerializeField] private Ingredient _ingredientList;
    [SerializeField] private Color _tint = new Color(.88f, 1.08f, .96f, 1f);
    [SerializeField, ColorUsage(false, true)] private Color _glowColor = new Color(1.4f, .95f, .32f, .85f);

    private MeshRenderer[] _renderers;
    private MaterialPropertyBlock _properties;
    private LineRenderer _outline;
    private Material _outlineMaterial;
    private bool _highlighted;
    private Color _lastTint;

    public Ingredient IngredientList => _ingredientList;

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

    public bool CanInteract(NetworkPlayer player)
    {
        return isActiveAndEnabled && Object != null && Object.IsValid &&
               player != null && player.Object != null && player.Object.IsValid &&
               player.Role == PlayerRole.Thief && Runner == player.Runner &&
               InteractionRange.Contains(player.transform, transform.position);
    }

    public static InteractableBox FindClosest(NetworkPlayer player)
    {
        if (player == null || player.Object == null || !player.Object.IsValid ||
            player.Role != PlayerRole.Thief || player.IsBoxPanelOpen || player.IsLocalBoxPanelOpen)
            return null;

        InteractableBox closest = null;
        float closestDistance = float.PositiveInfinity;
        foreach (InteractableBox box in Boxes)
        {
            if (box == null || !box.CanInteract(player))
                continue;

            float distance = (box.transform.position - player.transform.position).sqrMagnitude;
            if (distance < closestDistance ||
                (Mathf.Approximately(distance, closestDistance) &&
                 closest != null && box.Object.Id.Raw < closest.Object.Id.Raw))
            {
                closest = box;
                closestDistance = distance;
            }
        }

        return closest;
    }

    public void SetHighlighted(bool highlighted)
    {
        if (_highlighted == highlighted)
            return;

        _highlighted = highlighted;
        if (highlighted && _outline == null)
            CreateOutline();

        if (_outline != null)
            _outline.enabled = highlighted;

        ApplyTint(highlighted ? 1.18f : 1f);
    }

    private void OnEnable()
    {
        Boxes.Add(this);
        _renderers = (_visual != null ? _visual : transform).GetComponentsInChildren<MeshRenderer>(true);
        _properties = new MaterialPropertyBlock();
        ApplyTint(1f);
    }

    private void Update()
    {
        if (_highlighted)
        {
            float pulse = .5f + .5f * Mathf.Sin(Time.unscaledTime * 3f);
            ApplyTint(1.12f + pulse * .12f);
            if (_outlineMaterial != null)
                _outlineMaterial.SetColor("_Tint", _glowColor * (.85f + pulse * .15f));
        }
        else if (_lastTint != _tint)
        {
            ApplyTint(1f);
        }
    }

    private void ApplyTint(float brightness)
    {
        if (_renderers == null || _properties == null)
            return;

        _lastTint = _tint;
        foreach (MeshRenderer meshRenderer in _renderers)
        {
            if (meshRenderer == null)
                continue;

            Material[] materials = meshRenderer.sharedMaterials;
            for (int index = 0; index < materials.Length; index++)
            {
                Material material = materials[index];
                if (material == null)
                    continue;

                int colorProperty = material.HasProperty(BaseColor) ? BaseColor : ColorProperty;
                if (!material.HasProperty(colorProperty))
                    continue;

                Color original = material.GetColor(colorProperty);
                Color tinted = original * _tint * brightness;
                tinted.a = original.a;
                _properties.Clear();
                meshRenderer.GetPropertyBlock(_properties, index);
                _properties.SetColor(colorProperty, tinted);
                meshRenderer.SetPropertyBlock(_properties, index);
            }
        }
    }

    private void CreateOutline()
    {
        Shader shader = Resources.Load<Shader>("WallEffects/WallGlow");
        if (shader == null)
            return;

        _outlineMaterial = new Material(shader);
        _outlineMaterial.SetFloat("_Shape", 3f);
        _outlineMaterial.SetColor("_Tint", _glowColor);
        GameObject outline = new GameObject("Interaction Glow", typeof(LineRenderer));
        outline.transform.SetParent(transform, false);
        _outline = outline.GetComponent<LineRenderer>();
        _outline.useWorldSpace = false;
        _outline.sharedMaterial = _outlineMaterial;
        _outline.widthMultiplier = .018f;
        _outline.numCornerVertices = 2;
        _outline.shadowCastingMode = ShadowCastingMode.Off;
        _outline.receiveShadows = false;
        const float edge = .505f;
        Vector3 a = new Vector3(-edge, -edge, -edge);
        Vector3 b = new Vector3(edge, -edge, -edge);
        Vector3 c = new Vector3(edge, -edge, edge);
        Vector3 d = new Vector3(-edge, -edge, edge);
        Vector3 e = new Vector3(-edge, edge, -edge);
        Vector3 f = new Vector3(edge, edge, -edge);
        Vector3 g = new Vector3(edge, edge, edge);
        Vector3 h = new Vector3(-edge, edge, edge);
        Vector3[] points = { a, b, c, d, a, e, f, b, f, g, c, g, h, d, h, e };
        _outline.positionCount = points.Length;
        _outline.SetPositions(points);

        if (Object != null && Object.IsValid && Runner.Config.PeerMode == NetworkProjectConfig.PeerModes.Multiple)
            Runner.AddVisibilityNodes(outline);
    }

    private void OnDisable()
    {
        Boxes.Remove(this);
        SetHighlighted(false);
    }

    private void OnDestroy()
    {
        Boxes.Remove(this);
        if (_outlineMaterial != null)
        {
            if (Application.isPlaying)
                Destroy(_outlineMaterial);
            else
                DestroyImmediate(_outlineMaterial);
        }
    }
}
