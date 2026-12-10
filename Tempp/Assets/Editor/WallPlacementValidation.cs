using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Tools > Validation > Wall Placement에서 실행한다.
// 별도 PreviewScene에서 실제 격자/물리 검사를 수행하고 결과는 Temp에만 저장한다.
public static class WallPlacementValidation
{
    [Serializable]
    private class CaseResult
    {
        public string name;
        public bool passed;
        public string error;
    }

    [Serializable]
    private class Report
    {
        public string projectPath;
        public int passed;
        public int failed;
        public CaseResult[] cases;
    }

    private static readonly string ResultPath = Path.GetFullPath("Temp/WallPlacementValidation.json");
    private static readonly List<CaseResult> Results = new List<CaseResult>();

    [MenuItem("Tools/Validation/Wall Placement")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            Debug.LogWarning("플레이 모드와 컴파일이 끝난 뒤 벽 설치 검증을 실행해주세요.");
            return;
        }

        Results.Clear();
        Check("snap-positive-cell", f => Equal(f.Grid.SnapToCell(f.World(0.2f, 4f, 1.9f)), f.World(0.5f, 0.5f, 1.5f)));
        Check("snap-negative-cell", f => Equal(f.Grid.SnapToCell(f.World(-0.001f, 0f, -1f)), f.World(-0.5f, 0.5f, -0.5f)));
        Check("snap-rotated-translated-grid", f =>
        {
            f.Grid.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            Equal(f.Grid.SnapToCell(f.World(1.2f, 0f, -0.2f)), f.World(1.5f, 0.5f, -0.5f));
        });
        Check("empty-supported-cell-allowed", f => Require(f.Grid.CanPlace(f.World(0.5f, 0.5f, 0.5f)), "Empty floor cell rejected."));
        Check("occupied-cell-blocked", f =>
        {
            f.Box(new Vector3(0.5f, 0.5f, 0.5f));
            Require(!f.Grid.CanPlace(f.World(0.5f, 0.5f, 0.5f)), "Occupied cell accepted.");
        });
        Check("adjacent-touching-cube-allowed", f =>
        {
            f.Box(new Vector3(1.5f, 0.5f, 0.5f));
            Require(f.Grid.CanPlace(f.World(0.5f, 0.5f, 0.5f)), "Touching neighbor blocked the cell.");
        });
        Check("player-overlap-blocked", f =>
        {
            f.Player(new Vector3(0.5f, 0f, 0.5f), 0f);
            Require(!f.Grid.CanPlace(f.World(0.5f, 0.5f, 0.5f)), "Player overlap accepted.");
        });
        Check("player-skin-edge-overlap-blocked", f =>
        {
            f.Player(new Vector3(0.5f, 0f, 0.6f), 0f);
            Require(!f.Grid.CanPlace(f.World(0.5f, 0.5f, 1.5f)), "Player skin edge overlap accepted.");
        });
        Check("trigger-object-overlap-blocked", f =>
        {
            f.Box(new Vector3(0.5f, 0.5f, 0.5f)).isTrigger = true;
            Require(!f.Grid.CanPlace(f.World(0.5f, 0.5f, 0.5f)), "Trigger overlap accepted.");
        });
        Check("outside-floor-blocked", f => Require(!f.Grid.CanPlace(f.World(10.5f, 0.5f, 0.5f)), "Outside floor accepted."));
        Check("disabled-floor-blocked", f =>
        {
            f.Floor.enabled = false;
            Require(!f.Grid.CanPlace(f.World(0.5f, 0.5f, 0.5f)), "Disabled support accepted.");
        });
        Check("non-grid-position-blocked", f => Require(!f.Grid.CanPlace(f.World(0.6f, 0.5f, 0.5f)), "Unsnapped cell accepted."));
        Check("stacked-height-blocked", f => Require(!f.Grid.CanPlace(f.World(0.5f, 1.5f, 0.5f)), "Unsupported stacking accepted."));
        Check("invalid-numeric-position-blocked", f =>
        {
            Require(!f.Grid.CanPlace(new Vector3(float.NaN, 0f, 0f)), "NaN accepted.");
            Require(!f.Grid.CanPlace(new Vector3(float.PositiveInfinity, 0f, 0f)), "Infinity accepted.");
        });
        Check("nearest-front-cell", f =>
        {
            Transform player = f.Player(new Vector3(0.5f, 0f, 0.5f), 0f);
            Require(f.Grid.TryGetCandidate(player, out Vector3 candidate), "No front candidate.");
            Equal(candidate, f.World(0.5f, 0.5f, 1.5f));
        });
        Check("skip-cell-overlapping-self", f =>
        {
            Transform player = f.Player(new Vector3(0.5f, 0f, 0.6f), 0f);
            Require(f.Grid.TryGetCandidate(player, out Vector3 candidate), "No non-overlapping candidate.");
            Equal(candidate, f.World(0.5f, 0.5f, 2.5f));
        });
        Check("blocked-front-cell-is-not-skipped", f =>
        {
            Transform player = f.Player(new Vector3(0.5f, 0f, 0.5f), 0f);
            f.Box(new Vector3(0.5f, 0.5f, 1.5f));
            Require(f.Grid.TryGetCandidate(player, out Vector3 candidate), "No blocked preview candidate.");
            Equal(candidate, f.World(0.5f, 0.5f, 1.5f));
            Require(!f.Grid.CanPlace(candidate), "Blocked preview was installable.");
        });
        Check("player-facing-backward", f =>
        {
            Transform player = f.Player(new Vector3(0.5f, 0f, 0.5f), 180f);
            Require(f.Grid.TryGetCandidate(player, out Vector3 candidate), "No backward-facing candidate.");
            Equal(candidate, f.World(0.5f, 0.5f, -0.5f));
        });
        Check("player-facing-diagonal", f =>
        {
            Transform player = f.Player(new Vector3(0.5f, 0f, 0.5f), 45f);
            Require(f.Grid.TryGetCandidate(player, out Vector3 candidate), "No diagonal candidate.");
            Equal(candidate, f.World(1.5f, 0.5f, 1.5f));
        });
        Check("wall-prefab-exact-dimensions", f =>
        {
            GameObject wall = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/02.Prefab/PoliceWall.prefab");
            Require(wall != null, "Missing wall prefab.");
            Equal(wall.transform.localScale, Vector3.one);
            Equal(wall.GetComponent<MeshFilter>().sharedMesh.bounds.size, Vector3.one);
            BoxCollider box = wall.GetComponent<BoxCollider>();
            Equal(box.size, Vector3.one);
            Equal(box.center, Vector3.zero);
            Require(box.enabled && !box.isTrigger, "Wall collider is not solid.");
            Require(wall.GetComponent<PlacedWall>() != null, "Missing wall replication.");
            Require(wall.GetComponent<Fusion.NetworkObject>() != null, "Missing NetworkObject.");
            Require(AssetDatabase.GetLabels(wall).Contains("FusionPrefab"), "Unregistered Fusion prefab.");
        });
        Check("paving-grid-references", f =>
        {
            GameObject map = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/02.Prefab/Wafer Yard .prefab");
            WallPlacementGrid grid = map.GetComponentInChildren<WallPlacementGrid>(true);
            Require(grid != null && grid.name == "Paving 1m", "Grid missing on Paving 1m.");
            SerializedObject serialized = new SerializedObject(grid);
            Require(serialized.FindProperty("_floorCollider").objectReferenceValue != null, "Missing support reference.");
            Require(serialized.FindProperty("_wallPrefab").objectReferenceValue != null, "Missing wall reference.");
            Require(grid.PreviewMaterial != null, "Missing preview material.");
        });
        Check("preview-material-is-transparent", f =>
        {
            Material material = AssetDatabase.LoadAssetAtPath<Material>("Assets/04.Material/WallPlacementPreview.mat");
            Require(material != null && material.shader != null, "Preview shader missing.");
            Require(material.GetFloat("_Surface") == 1f && material.renderQueue == 3000, "Preview is opaque.");
            Require(material.GetColor("_BaseColor").a < 1f, "Preview alpha is opaque.");
        });
        Check("fusion-wall-weaver-completed", f =>
            Require(typeof(PlacedWall).GetCustomAttributes(false).Any(a => a.GetType().Name == "NetworkBehaviourWeavedAttribute"),
                "Fusion did not weave PlacedWall."));

        Report report = new Report
        {
            projectPath = Application.dataPath,
            passed = Results.Count(r => r.passed),
            failed = Results.Count(r => !r.passed),
            cases = Results.ToArray()
        };
        File.WriteAllText(ResultPath, JsonUtility.ToJson(report, true));
        Debug.Log($"Wall placement validation: {report.passed} passed, {report.failed} failed. {ResultPath}");
    }

    private static void Check(string name, Action<Fixture> body)
    {
        CaseResult result = new CaseResult { name = name };
        Fixture fixture = null;
        try
        {
            fixture = new Fixture();
            body(fixture);
            result.passed = true;
        }
        catch (Exception exception)
        {
            result.error = exception.ToString();
        }
        finally
        {
            fixture?.Dispose();
            Results.Add(result);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static void Equal(Vector3 actual, Vector3 expected)
    {
        Require((actual - expected).sqrMagnitude < 0.0001f, $"Expected {expected}, got {actual}.");
    }

    private sealed class Fixture : IDisposable
    {
        private readonly Scene _scene;
        public readonly WallPlacementGrid Grid;
        public readonly BoxCollider Floor;

        public Fixture()
        {
            _scene = EditorSceneManager.NewPreviewScene();
            GameObject root = Create("Validation Grid");
            root.transform.position = new Vector3(1000f, 0f, 1000f);
            Grid = root.AddComponent<WallPlacementGrid>();
            GameObject floor = Create("Validation Floor");
            floor.transform.SetParent(root.transform, false);
            floor.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            Floor = floor.AddComponent<BoxCollider>();
            Floor.size = new Vector3(20f, 1f, 20f);
            SerializedObject serialized = new SerializedObject(Grid);
            serialized.FindProperty("_floorCollider").objectReferenceValue = Floor;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Physics.SyncTransforms();
        }

        public Vector3 World(float x, float y, float z)
        {
            return Grid.transform.TransformPoint(new Vector3(x, y, z));
        }

        public BoxCollider Box(Vector3 localPosition)
        {
            GameObject obj = Create("Validation Blocker");
            obj.transform.SetParent(Grid.transform, false);
            obj.transform.localPosition = localPosition;
            BoxCollider box = obj.AddComponent<BoxCollider>();
            Physics.SyncTransforms();
            return box;
        }

        public Transform Player(Vector3 localPosition, float yaw)
        {
            GameObject obj = Create("Validation Player");
            obj.transform.SetParent(Grid.transform, false);
            obj.transform.localPosition = localPosition;
            obj.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            CharacterController controller = obj.AddComponent<CharacterController>();
            controller.height = 2f;
            controller.radius = 0.5f;
            controller.center = Vector3.up;
            Physics.SyncTransforms();
            return obj.transform;
        }

        private GameObject Create(string name)
        {
            GameObject obj = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            SceneManager.MoveGameObjectToScene(obj, _scene);
            return obj;
        }

        public void Dispose()
        {
            EditorSceneManager.ClosePreviewScene(_scene);
        }
    }
}
