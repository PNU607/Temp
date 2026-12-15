using UnityEngine;
using UnityEngine.Rendering;

public sealed class WallPlacementEffects : MonoBehaviour
{
    private const float Corner = .48f;

    private readonly LineRenderer[] _beams = new LineRenderer[8];
    private LineRenderer _outline;
    private MeshRenderer _sides;
    private WallPlacementGrid _grid;
    private Vector2Int _minimum;
    private Vector2Int _size;
    private Texture2D _mask;
    private Material _floorMaterial;
    private Material _columnMaterial;
    private Material _streakMaterial;
    private Material _outlineMaterial;
    private Material _sideMaterial;
    private Mesh _floorMesh;
    private Mesh _sideMesh;
    private byte[] _availability;
    private int _cellIndex;
    private float _refreshAt;

    public void Initialize(WallPlacementGrid grid)
    {
        _grid = grid;
        Shader floor = Resources.Load<Shader>("WallEffects/PavingNeon");
        Shader beam = Resources.Load<Shader>("WallEffects/WallGlow");

        if (floor != null && grid.TryGetFloorCells(out _minimum, out _size))
        {
            CreateFloor(floor);
        }

        if (beam != null)
        {
            _columnMaterial = new Material(beam) { renderQueue = 3015 };
            _streakMaterial = new Material(beam) { renderQueue = 3016 };
            _outlineMaterial = new Material(beam) { renderQueue = 3014 };
            _outlineMaterial.SetFloat("_Shape", 3f);
            _sideMaterial = new Material(beam) { renderQueue = 3013 };
            _sideMaterial.SetFloat("_Shape", 4f);
            CreateSides();
            CreateBeams();
            CreateOutline();
        }
    }

    public void UpdatePreview(bool hasCandidate, Vector3 center, bool valid, bool casting)
    {
        if (_mask != null)
        {
            RefreshFloor(hasCandidate, center, valid);
            _floorMaterial.SetFloat("_Strength", casting ? 1.25f : .78f);
        }

        if (_columnMaterial == null)
        {
            return;
        }

        _outline.enabled = hasCandidate;
        _sides.enabled = hasCandidate;

        foreach (LineRenderer beam in _beams)
        {
            beam.enabled = hasCandidate;
        }

        if (!hasCandidate)
        {
            return;
        }

        Quaternion rotation = _grid.Rotation;
        Vector3 up = rotation * Vector3.up;
        float height = valid ? 1.36f : .76f;
        Vector3 baseCenter = center - up * .485f;
        _sides.transform.SetPositionAndRotation(baseCenter, rotation);
        _sides.transform.localScale = new Vector3(1f, height, 1f);
        _sideMaterial.SetColor("_Tint", valid
            ? new Color(.57f, .28f, 1f, casting ? .26f : .20f)
            : new Color(1f, .19f, .28f, .18f));

        _outline.transform.SetPositionAndRotation(center + rotation * (Vector3.down * .476f),
            rotation * Quaternion.Euler(90f, 0f, 0f));
        _outlineMaterial.SetColor("_Tint", valid
            ? new Color(.86f, .5f, 1.48f, .94f)
            : new Color(1.2f, .19f, .28f, .88f));

        _columnMaterial.SetColor("_Tint", valid
            ? new Color(.82f, .39f, 1.5f, 1f)
            : new Color(1f, .16f, .23f, .75f));
        _streakMaterial.SetColor("_Tint", valid
            ? new Color(1.36f, 1.06f, 1.85f, 1f)
            : new Color(1.3f, .42f, .48f, .9f));

        for (int corner = 0; corner < 4; corner++)
        {
            LineRenderer column = _beams[corner * 2];
            LineRenderer streak = _beams[corner * 2 + 1];
            float x = (corner & 1) == 0 ? -Corner : Corner;
            float z = (corner & 2) == 0 ? -Corner : Corner;
            Vector3 origin = baseCenter + rotation * new Vector3(x, 0f, z);
            float rise = Mathf.Repeat(Time.time * (casting ? 2.4f : 1.32f) + corner * .21f, 1f);
            float brightness = Mathf.Sin(rise * Mathf.PI);

            column.SetPosition(0, origin);
            column.SetPosition(1, origin + up * height);
            streak.SetPosition(0, origin + up * (rise * height));
            streak.SetPosition(1, origin + up * Mathf.Min(height, rise * height + .34f));
            streak.startColor = new Color(1f, 1f, 1f, brightness * .28f);
            streak.endColor = new Color(1f, 1f, 1f, brightness);
        }
    }

    private void CreateFloor(Shader shader)
    {
        _availability = new byte[_size.x * _size.y];
        _mask = new Texture2D(_size.x, _size.y, TextureFormat.R8, false, true);
        _mask.filterMode = FilterMode.Point;
        _mask.wrapMode = TextureWrapMode.Clamp;
        UploadMask();

        _floorMaterial = new Material(shader);
        _floorMaterial.SetTexture("_CellMask", _mask);
        _floorMaterial.SetVector("_CellCount", new Vector4(_size.x, _size.y, 0f, 0f));

        GameObject floor = new GameObject("Installable Paving Glow", typeof(MeshFilter), typeof(MeshRenderer));
        floor.transform.SetParent(transform, false);
        floor.transform.SetPositionAndRotation(_grid.transform.TransformPoint(new Vector3(_minimum.x, .012f, _minimum.y)), _grid.Rotation);
        floor.transform.localScale = _grid.transform.lossyScale;

        _floorMesh = new Mesh { name = "Paving glow overlay" };
        _floorMesh.vertices = new[]
        {
            Vector3.zero,
            new Vector3(0f, 0f, _size.y),
            new Vector3(_size.x, 0f, _size.y),
            new Vector3(_size.x, 0f, 0f)
        };
        _floorMesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
        _floorMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        _floorMesh.RecalculateBounds();
        floor.GetComponent<MeshFilter>().sharedMesh = _floorMesh;
        MeshRenderer renderer = floor.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = _floorMaterial;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private void RefreshFloor(bool hasCandidate, Vector3 candidate, bool valid)
    {
        bool changed = false;

        if (Time.unscaledTime >= _refreshAt)
        {
            int end = Mathf.Min(_cellIndex + 160, _availability.Length);

            for (; _cellIndex < end; _cellIndex++)
            {
                int x = _cellIndex % _size.x + _minimum.x;
                int z = _cellIndex / _size.x + _minimum.y;
                _availability[_cellIndex] = _grid.CanPlace(_grid.CellCenter(x, z)) ? (byte)255 : (byte)0;
            }

            changed = true;

            if (_cellIndex == _availability.Length)
            {
                _cellIndex = 0;
                _refreshAt = Time.unscaledTime + .15f;
            }
        }

        if (hasCandidate)
        {
            Vector3 local = _grid.transform.InverseTransformPoint(candidate);
            int x = Mathf.FloorToInt(local.x) - _minimum.x;
            int z = Mathf.FloorToInt(local.z) - _minimum.y;

            if (x >= 0 && x < _size.x && z >= 0 && z < _size.y)
            {
                int selected = x + z * _size.x;
                byte available = valid ? (byte)255 : (byte)0;
                changed |= _availability[selected] != available;
                _availability[selected] = available;
            }
        }

        if (changed)
        {
            UploadMask();
        }
    }

    private void UploadMask()
    {
        _mask.LoadRawTextureData(_availability);
        _mask.Apply(false, false);
    }

    private void CreateBeams()
    {
        for (int i = 0; i < _beams.Length; i++)
        {
            GameObject beam = new GameObject("Placement Corner Light", typeof(LineRenderer));
            beam.transform.SetParent(transform, false);
            LineRenderer line = beam.GetComponent<LineRenderer>();
            _beams[i] = line;
            bool streak = (i & 1) != 0;
            line.useWorldSpace = true;
            line.positionCount = 2;
            line.startWidth = streak ? .09f : .19f;
            line.endWidth = streak ? .06f : .105f;
            line.startColor = new Color(1f, 1f, 1f, .75f);
            line.endColor = new Color(1f, 1f, 1f, .21f);
            line.sharedMaterial = streak ? _streakMaterial : _columnMaterial;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.enabled = false;
        }
    }

    private void CreateOutline()
    {
        GameObject outline = new GameObject("Placement Cell Outline", typeof(LineRenderer));
        outline.transform.SetParent(transform, false);
        _outline = outline.GetComponent<LineRenderer>();
        _outline.alignment = LineAlignment.TransformZ;
        _outline.useWorldSpace = false;
        _outline.loop = true;
        _outline.positionCount = 4;
        _outline.SetPositions(new[]
        {
            new Vector3(-Corner, -Corner),
            new Vector3(Corner, -Corner),
            new Vector3(Corner, Corner),
            new Vector3(-Corner, Corner)
        });
        _outline.widthMultiplier = .075f;
        _outline.sharedMaterial = _outlineMaterial;
        _outline.shadowCastingMode = ShadowCastingMode.Off;
        _outline.receiveShadows = false;
        _outline.enabled = false;
    }

    private void CreateSides()
    {
        Vector3[] corners =
        {
            new Vector3(-Corner, 0f, -Corner),
            new Vector3(Corner, 0f, -Corner),
            new Vector3(Corner, 0f, Corner),
            new Vector3(-Corner, 0f, Corner)
        };
        Vector3[] vertices = new Vector3[16];
        Vector2[] uv = new Vector2[16];
        Color32[] colors = new Color32[16];
        int[] indices = new int[24];

        for (int side = 0; side < corners.Length; side++)
        {
            int vertex = side * 4;
            Vector3 start = corners[side];
            Vector3 end = corners[(side + 1) % corners.Length];
            vertices[vertex] = start;
            vertices[vertex + 1] = end;
            vertices[vertex + 2] = end + Vector3.up;
            vertices[vertex + 3] = start + Vector3.up;
            uv[vertex] = Vector2.zero;
            uv[vertex + 1] = Vector2.right;
            uv[vertex + 2] = Vector2.one;
            uv[vertex + 3] = Vector2.up;

            int index = side * 6;
            indices[index] = vertex;
            indices[index + 1] = vertex + 1;
            indices[index + 2] = vertex + 2;
            indices[index + 3] = vertex;
            indices[index + 4] = vertex + 2;
            indices[index + 5] = vertex + 3;
        }

        System.Array.Fill(colors, (Color32)Color.white);
        _sideMesh = new Mesh { name = "Four placement side panels" };
        _sideMesh.vertices = vertices;
        _sideMesh.uv = uv;
        _sideMesh.colors32 = colors;
        _sideMesh.triangles = indices;
        _sideMesh.RecalculateBounds();

        GameObject sides = new GameObject("Placement Cell Sides", typeof(MeshFilter), typeof(MeshRenderer));
        sides.transform.SetParent(transform, false);
        sides.GetComponent<MeshFilter>().sharedMesh = _sideMesh;
        _sides = sides.GetComponent<MeshRenderer>();
        _sides.sharedMaterial = _sideMaterial;
        _sides.shadowCastingMode = ShadowCastingMode.Off;
        _sides.receiveShadows = false;
        _sides.enabled = false;
    }

    private void OnDestroy()
    {
        Destroy(_floorMesh);
        Destroy(_mask);
        Destroy(_floorMaterial);
        Destroy(_columnMaterial);
        Destroy(_streakMaterial);
        Destroy(_outlineMaterial);
        Destroy(_sideMaterial);
        Destroy(_sideMesh);
    }
}
