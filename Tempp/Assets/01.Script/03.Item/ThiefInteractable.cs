using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>도둑이 상호작용할 물체의 거리 판정과 로컬 강조 표시를 공유한다.</summary>
[ExecuteAlways, DisallowMultipleComponent]
[RequireComponent(typeof(NetworkObject), typeof(BoxCollider))]
public abstract class ThiefInteractable : NetworkBehaviour
{
    private static readonly HashSet<ThiefInteractable> Interactables = new HashSet<ThiefInteractable>();
    private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorProperty = Shader.PropertyToID("_Color");

    [SerializeField] private Transform _visual;
    [SerializeField] private Color _tint = new Color(.88f, 1.08f, .96f, 1f);
    [SerializeField, ColorUsage(false, true)] private Color _glowColor = new Color(1.4f, .95f, .32f, .85f);

    private MeshRenderer[] _renderers;
    private MaterialPropertyBlock _properties;
    private LineRenderer _outline;
    private Material _outlineMaterial;
    private bool _highlighted;
    private Color _lastTint;

    public abstract bool TryInteract(NetworkPlayer player);

    public bool CanInteract(NetworkPlayer player)
    {
        return isActiveAndEnabled && Object != null && Object.IsValid &&
               player != null && player.Object != null && player.Object.IsValid &&
               player.Role == PlayerRole.Thief && Runner == player.Runner &&
               InteractionRange.Contains(player.transform, transform.position);
    }

    public static ThiefInteractable FindClosest(NetworkPlayer player)
    {
        if (player == null || player.Object == null || !player.Object.IsValid ||
            player.Role != PlayerRole.Thief || player.IsBoxPanelOpen || player.IsLocalBoxPanelOpen || player.IsCrafting)
            return null;

        ThiefInteractable closest = null;
        float closestDistance = float.PositiveInfinity;
        foreach (ThiefInteractable interactable in Interactables)
        {
            if (interactable == null || !interactable.CanInteract(player))
                continue;

            float distance = (interactable.transform.position - player.transform.position).sqrMagnitude;
            if (distance < closestDistance ||
                (Mathf.Approximately(distance, closestDistance) &&
                 closest != null && interactable.Object.Id.Raw < closest.Object.Id.Raw))
            {
                closest = interactable;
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

    protected virtual void OnEnable()
    {
        Interactables.Add(this);
        _renderers = (_visual != null ? _visual : transform).GetComponentsInChildren<MeshRenderer>(true);
        _properties = new MaterialPropertyBlock();
        ApplyTint(1f);
    }

    protected virtual void Update()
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

    protected virtual void OnDisable()
    {
        Interactables.Remove(this);
        SetHighlighted(false);
    }

    protected virtual void OnDestroy()
    {
        Interactables.Remove(this);
        if (_outlineMaterial != null)
        {
            if (Application.isPlaying)
                Destroy(_outlineMaterial);
            else
                DestroyImmediate(_outlineMaterial);
        }
    }
}
