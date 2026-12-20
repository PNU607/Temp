using System;
using System.Collections.Generic;
using System.IO;
using Fusion;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>상자 프리팹 생성과 씬 배치용 격자 맞춤 도구.</summary>
public static class BoxInteractionEditor
{
    private const string BoxPath = "Assets/02.Prefab/InteractableBox.prefab";
    private const string PanelPath = "Assets/02.Prefab/BoxPanelUI.prefab";
    private const string RequestPath = "Temp/BoxInteractionSetup.request";
    private const string ReportPath = "Temp/BoxInteractionSetup.json";

    [Serializable]
    private sealed class Report
    {
        public bool passed;
        public string error;
        public List<string> checks = new List<string>();
    }

    [InitializeOnLoadMethod]
    private static void RunRequestedSetup()
    {
        if (File.Exists(RequestPath))
            EditorApplication.update += WaitForEditor;
    }

    private static void WaitForEditor()
    {
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        EditorApplication.update -= WaitForEditor;
        if (!File.Exists(RequestPath))
            return;
        File.Delete(RequestPath);
        CreatePrefabs();
    }

    [MenuItem("Tools/Box/Create Prefabs and Validate")]
    public static void CreatePrefabs()
    {
        Report report = new Report();
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before creating prefabs.");

            if (AssetDatabase.LoadAssetAtPath<GameObject>(BoxPath) == null)
                CreateBox();
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PanelPath) == null)
                CreatePanel();
            ConnectPlayerPanel();
            AssetDatabase.SaveAssets();
            Validate(report);
            report.passed = true;
        }
        catch (Exception exception)
        {
            report.error = exception.ToString();
            Debug.LogException(exception);
        }

        File.WriteAllText(ReportPath, JsonUtility.ToJson(report, true));
        Debug.Log($"Box setup: {report.passed}, {report.checks.Count} checks. {ReportPath}");
    }

    private static void CreateBox()
    {
        GameObject root = PrefabUtility.LoadPrefabContents("Assets/02.Prefab/PoliceWall.prefab");
        try
        {
            Transform visual = new SerializedObject(root.GetComponent<PlacedWall>())
                .FindProperty("_visual").objectReferenceValue as Transform;
            Object.DestroyImmediate(root.GetComponent<PlacedWall>());
            root.name = "InteractableBox";
            InteractableBox box = root.AddComponent<InteractableBox>();
            SerializedObject boxData = new SerializedObject(box);
            boxData.FindProperty("_visual").objectReferenceValue = visual;
            boxData.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject networkData = new SerializedObject(root.GetComponent<NetworkObject>());
            SerializedProperty behaviours = networkData.FindProperty("NetworkedBehaviours");
            behaviours.arraySize = 1;
            behaviours.GetArrayElementAtIndex(0).objectReferenceValue = box;
            networkData.FindProperty("SortKey").longValue = 0x42B01001;
            networkData.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, BoxPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }

        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BoxPath);
        AssetDatabase.SetLabels(prefab, new[] { "FusionPrefab" });
    }

    private static void CreatePanel()
    {
        Scene preview = EditorSceneManager.NewPreviewScene();
        GameObject root = new GameObject("BoxPanelUI", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(GraphicRaycaster));
        SceneManager.MoveGameObjectToScene(root, preview);
        try
        {
            root.layer = 5;
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 100;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = .5f;

            RectTransform backdrop = Rect("BoxPanel", root.transform, Vector2.zero, Vector2.zero);
            backdrop.anchorMin = Vector2.zero;
            backdrop.anchorMax = Vector2.one;
            AddImage(backdrop, new Color(.05f, .025f, .08f, .7f));
            RectTransform panel = Rect("Panel", backdrop, Vector2.zero, new Vector2(620f, 420f));
            AddImage(panel, new Color(.97f, .9f, .79f, 1f));

            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            if (font == null)
                throw new InvalidOperationException("Missing UI font.");
            Text(Rect("Title", panel, new Vector2(-185f, 155f), new Vector2(180f, 65f)),
                "BOX", font, 42f, new Color(.28f, .15f, .09f));

            RectTransform body = Rect("Contents", panel, new Vector2(0f, -15f), new Vector2(540f, 230f));
            AddImage(body, new Color(.88f, .77f, .6f, .45f));
            Text(Rect("Hint", panel, new Vector2(0f, -175f), new Vector2(350f, 35f)),
                "Esc to close", font, 22f, new Color(.43f, .3f, .2f));

            RectTransform close = Rect("CloseButton", panel, new Vector2(230f, 155f), new Vector2(110f, 52f));
            Image closeImage = AddImage(close, new Color(.43f, .26f, .16f));
            Button closeButton = close.gameObject.AddComponent<Button>();
            closeButton.targetGraphic = closeImage;
            RectTransform closeLabel = Rect("Text", close, Vector2.zero, Vector2.zero);
            closeLabel.anchorMin = Vector2.zero;
            closeLabel.anchorMax = Vector2.one;
            Text(closeLabel, "Close", font, 26f, new Color(1f, .97f, .89f));

            BoxPanelUI controller = root.AddComponent<BoxPanelUI>();
            SerializedObject data = new SerializedObject(controller);
            data.FindProperty("_panelRoot").objectReferenceValue = backdrop.gameObject;
            data.FindProperty("_closeButton").objectReferenceValue = closeButton;
            data.ApplyModifiedPropertiesWithoutUndo();
            backdrop.gameObject.SetActive(false);
            PrefabUtility.SaveAsPrefabAsset(root, PanelPath);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.layer = 5;
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static Image AddImage(RectTransform rect, Color color)
    {
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        return image;
    }

    private static void Text(RectTransform rect, string text, TMP_FontAsset font, float size, Color color)
    {
        TextMeshProUGUI label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.text = text;
        label.fontSize = size;
        label.color = color;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
    }

    private static void ConnectPlayerPanel()
    {
        const string playerPath = "Assets/02.Prefab/Player.prefab";
        GameObject player = PrefabUtility.LoadPrefabContents(playerPath);
        try
        {
            SerializedObject data = new SerializedObject(player.GetComponent<NetworkPlayer>());
            data.FindProperty("_boxPanelPrefab").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>(PanelPath).GetComponent<BoxPanelUI>();
            data.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(player, playerPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(player);
        }
    }

    [MenuItem("CONTEXT/InteractableBox/Snap to 1m Grid")]
    private static void Snap(MenuCommand command)
    {
        InteractableBox box = command.context as InteractableBox;
        if (box == null || !box.gameObject.scene.IsValid())
            return;

        Undo.RecordObject(box.transform, "Snap box to 1m grid");
        Vector3 position = box.transform.position;
        box.transform.position = new Vector3(Mathf.Floor(position.x) + .5f,
            Mathf.Round(position.y - .5f) + .5f, Mathf.Floor(position.z) + .5f);
        box.transform.localScale = Vector3.one;
        foreach (WallPlacementGrid grid in Object.FindObjectsByType<WallPlacementGrid>(FindObjectsSortMode.None))
        {
            if (grid.gameObject.scene != box.gameObject.scene)
                continue;
            box.transform.position = grid.SnapToCell(position);
            box.transform.rotation = grid.Rotation;
            break;
        }

        PrefabUtility.RecordPrefabInstancePropertyModifications(box.transform);
        EditorUtility.SetDirty(box.transform);
    }

    private static void Validate(Report report)
    {
        GameObject wall = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/02.Prefab/PoliceWall.prefab");
        GameObject box = AssetDatabase.LoadAssetAtPath<GameObject>(BoxPath);
        Require(box != null && box.GetComponent<InteractableBox>() != null, "box prefab exists", report);
        Require(box.transform.localScale == wall.transform.localScale &&
                box.GetComponent<BoxCollider>().size == wall.GetComponent<BoxCollider>().size &&
                box.GetComponent<BoxCollider>().center == wall.GetComponent<BoxCollider>().center,
            "wall and box have identical 1m dimensions", report);
        Require(box.GetComponentInChildren<MeshFilter>().sharedMesh == wall.GetComponentInChildren<MeshFilter>().sharedMesh &&
                box.GetComponentInChildren<MeshFilter>().transform.localPosition == wall.GetComponentInChildren<MeshFilter>().transform.localPosition,
            "wall and box share the same art and visual offset", report);
        Require(box.GetComponentsInChildren<Collider>(true).Length == 1 && box.GetComponent<PlacedWall>() == null,
            "box is solid and does not run wall spawn movement", report);
        Require(box.GetComponent<NetworkObject>().NetworkedBehaviours.Length == 1 &&
                box.GetComponent<NetworkObject>().NetworkedBehaviours[0] == box.GetComponent<InteractableBox>(),
            "box is registered as a Fusion object", report);

        BoxPanelUI panel = AssetDatabase.LoadAssetAtPath<GameObject>(PanelPath).GetComponent<BoxPanelUI>();
        SerializedObject panelData = new SerializedObject(panel);
        GameObject panelRoot = panelData.FindProperty("_panelRoot").objectReferenceValue as GameObject;
        Require(panelRoot != null && !panelRoot.activeSelf &&
                panelData.FindProperty("_closeButton").objectReferenceValue != null,
            "panel starts closed and has a close button", report);
        Require(panel.GetComponent<Canvas>().sortingOrder == 100 && panel.GetComponent<GraphicRaycaster>() != null,
            "panel overlays the game and receives mouse clicks", report);
        NetworkPlayer player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/02.Prefab/Player.prefab").GetComponent<NetworkPlayer>();
        Require(new SerializedObject(player).FindProperty("_boxPanelPrefab").objectReferenceValue == panel,
            "player prefab has the panel reference", report);

        Scene preview = EditorSceneManager.NewPreviewScene();
        GameObject observer = new GameObject("Interaction validation");
        SceneManager.MoveGameObjectToScene(observer, preview);
        try
        {
            Require(InteractionRange.Contains(observer.transform, Vector3.forward * 2f), "2m front target is allowed", report);
            Require(!InteractionRange.Contains(observer.transform, Vector3.forward * 2.01f), "distant target is rejected", report);
            Require(!InteractionRange.Contains(observer.transform, Vector3.back), "rear target is rejected", report);
            Require(InteractionRange.Contains(observer.transform, Quaternion.Euler(0f, 74f, 0f) * Vector3.forward),
                "target inside 150 degree field is allowed", report);
            Require(!InteractionRange.Contains(observer.transform, Quaternion.Euler(0f, 76f, 0f) * Vector3.forward),
                "target outside 150 degree field is rejected", report);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    private static void Require(bool condition, string name, Report report)
    {
        if (!condition)
            throw new InvalidOperationException(name);
        report.checks.Add(name);
    }
}
