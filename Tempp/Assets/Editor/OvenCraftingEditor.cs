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

/// <summary>상자 복사본으로 오븐을 만들고 제작 진행바 프리팹을 연결한다.</summary>
public static class OvenCraftingEditor
{
    public const string OvenPath = "Assets/02.Prefab/Oven.prefab";
    public const string ProgressPath = "Assets/02.Prefab/CraftingProgressUI.prefab";
    private const string RequestPath = "Temp/OvenCraftingSetup.request";
    private const string ReportPath = "Temp/OvenCraftingSetup.json";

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
        SetUp();
    }

    [MenuItem("Tools/Oven/Set Up Oven and Progress UI")]
    public static void SetUp()
    {
        Report report = new Report();
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before creating the oven prefabs.");

            CreateOven();
            if (AssetDatabase.LoadAssetAtPath<GameObject>(ProgressPath) == null)
                CreateProgress();
            ConnectPlayer();
            Validate(report);
            report.passed = true;
        }
        catch (Exception exception)
        {
            report.error = exception.ToString();
            Debug.LogException(exception);
        }
        File.WriteAllText(ReportPath, JsonUtility.ToJson(report, true));
        Debug.Log($"Oven setup: {report.passed}, {report.checks.Count} checks. {ReportPath}");
    }

    private static void CreateOven()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(OvenPath) != null)
            return;
        if (!AssetDatabase.CopyAsset("Assets/02.Prefab/InteractableBox.prefab", OvenPath))
            throw new InvalidOperationException("Could not duplicate InteractableBox.prefab.");

        GameObject root = PrefabUtility.LoadPrefabContents(OvenPath);
        try
        {
            InteractableBox box = root.GetComponent<InteractableBox>();
            SerializedObject source = new SerializedObject(box);
            Transform visual = source.FindProperty("_visual").objectReferenceValue as Transform;
            Color tint = source.FindProperty("_tint").colorValue;
            Color glow = source.FindProperty("_glowColor").colorValue;
            Object.DestroyImmediate(box);
            root.name = "Oven";
            InteractableOven oven = root.AddComponent<InteractableOven>();
            SerializedObject data = new SerializedObject(oven);
            data.FindProperty("_visual").objectReferenceValue = visual;
            data.FindProperty("_tint").colorValue = tint;
            data.FindProperty("_glowColor").colorValue = glow;
            data.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject network = new SerializedObject(root.GetComponent<NetworkObject>());
            SerializedProperty behaviours = network.FindProperty("NetworkedBehaviours");
            behaviours.arraySize = 1;
            behaviours.GetArrayElementAtIndex(0).objectReferenceValue = oven;
            network.FindProperty("SortKey").longValue = 0x4F56454E;
            network.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, OvenPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        AssetDatabase.SetLabels(AssetDatabase.LoadAssetAtPath<GameObject>(OvenPath), new[] { "FusionPrefab" });
    }

    private static void CreateProgress()
    {
        Scene preview = EditorSceneManager.NewPreviewScene();
        GameObject root = new GameObject("CraftingProgressUI", typeof(RectTransform), typeof(Canvas),
            typeof(CanvasScaler), typeof(CanvasGroup), typeof(CraftingProgressUI));
        SceneManager.MoveGameObjectToScene(root, preview);
        try
        {
            root.layer = 5;
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 120;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = .5f;
            CanvasGroup visibility = root.GetComponent<CanvasGroup>();
            visibility.alpha = 0f;
            visibility.interactable = visibility.blocksRaycasts = false;

            RectTransform panel = MakeRect("Crafting Bar", root.transform, new Vector2(620f, 76f));
            panel.anchorMin = panel.anchorMax = new Vector2(.5f, 0f);
            panel.anchoredPosition = new Vector2(0f, 250f);
            MakeImage(panel, new Color(.08f, .06f, .05f, .92f));

            RectTransform bar = MakeRect("Progress", panel, new Vector2(580f, 22f));
            bar.anchoredPosition = new Vector2(0f, -14f);
            MakeImage(bar, new Color(.18f, .13f, .10f, 1f));
            RectTransform fill = MakeRect("Fill", bar, Vector2.zero);
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = Vector2.one;
            fill.offsetMin = fill.offsetMax = Vector2.zero;
            Image fillImage = MakeImage(fill, new Color(1f, .65f, .22f, 1f));
            Scrollbar progress = bar.gameObject.AddComponent<Scrollbar>();
            progress.handleRect = fill;
            progress.targetGraphic = fillImage;
            progress.direction = Scrollbar.Direction.LeftToRight;
            progress.navigation = new Navigation { mode = Navigation.Mode.None };
            progress.transition = Selectable.Transition.None;
            progress.interactable = false;
            progress.size = 0f;
            progress.value = 0f;

            RectTransform labelRect = MakeRect("Percentage", panel, new Vector2(580f, 26f));
            labelRect.anchoredPosition = new Vector2(0f, 17f);
            TextMeshProUGUI label = labelRect.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = TMP_Settings.defaultFontAsset;
            label.fontSize = 22f;
            label.alignment = TextAlignmentOptions.Center;
            label.color = new Color(1f, .94f, .82f, 1f);
            label.raycastTarget = false;
            label.text = "Baking  0%";

            SerializedObject data = new SerializedObject(root.GetComponent<CraftingProgressUI>());
            data.FindProperty("_visibility").objectReferenceValue = visibility;
            data.FindProperty("_progress").objectReferenceValue = progress;
            data.FindProperty("_percentage").objectReferenceValue = label;
            data.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, ProgressPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
            EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    private static RectTransform MakeRect(string name, Transform parent, Vector2 size)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.layer = 5;
        RectTransform rect = obj.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(.5f, .5f);
        rect.sizeDelta = size;
        return rect;
    }

    private static Image MakeImage(RectTransform rect, Color color)
    {
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void ConnectPlayer()
    {
        GameObject root = PrefabUtility.LoadPrefabContents("Assets/02.Prefab/Player.prefab");
        try
        {
            SerializedObject data = new SerializedObject(root.GetComponent<NetworkPlayer>());
            data.FindProperty("_craftingProgressPrefab").objectReferenceValue =
                AssetDatabase.LoadAssetAtPath<GameObject>(ProgressPath).GetComponent<CraftingProgressUI>();
            data.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, "Assets/02.Prefab/Player.prefab");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void Validate(Report report)
    {
        GameObject oven = AssetDatabase.LoadAssetAtPath<GameObject>(OvenPath);
        Require(oven != null && oven.name == "Oven" && oven.GetComponent<InteractableOven>() != null &&
                oven.GetComponent<InteractableBox>() == null, "Oven is a separate interactable without a box inventory", report);
        NetworkObject network = oven.GetComponent<NetworkObject>();
        Require(network != null && oven.GetComponent<BoxCollider>() != null &&
                network.NetworkedBehaviours.Length == 1 && network.NetworkedBehaviours[0] == oven.GetComponent<InteractableOven>(),
            "Oven has its collider and registered Fusion behaviour", report);
        Require(new SerializedObject(oven.GetComponent<InteractableOven>()).FindProperty("_visual").objectReferenceValue != null,
            "Oven preserves the copied box visual and highlight settings", report);

        GameObject progress = AssetDatabase.LoadAssetAtPath<GameObject>(ProgressPath);
        Require(progress != null && progress.GetComponent<Canvas>().renderMode == RenderMode.ScreenSpaceOverlay &&
                progress.GetComponent<CanvasGroup>().alpha == 0f &&
                !progress.GetComponent<CanvasGroup>().blocksRaycasts &&
                progress.GetComponentInChildren<Scrollbar>(true).direction == Scrollbar.Direction.LeftToRight,
            "bottom progress bar starts hidden, fills left to right, and does not block camera input", report);

        NetworkPlayer player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/02.Prefab/Player.prefab").GetComponent<NetworkPlayer>();
        SerializedObject playerData = new SerializedObject(player);
        Require(playerData.FindProperty("_craftingProgressPrefab").objectReferenceValue == progress.GetComponent<CraftingProgressUI>(),
            "Player prefab is connected to the saved progress UI prefab", report);

        SerializedProperty thieves = playerData.FindProperty("_thiefCharacters");
        for (int index = 0; index < thieves.arraySize; index++)
        {
            GameObject model = thieves.GetArrayElementAtIndex(index).FindPropertyRelative("Model").objectReferenceValue as GameObject;
            Require(model != null && Array.Exists(Resources.LoadAll<AnimationClip>("WallMotions/" + model.name), clip => clip.name == "WallWork"),
                "thief has the shared WallWork animation: " + model?.name, report);
        }
    }

    private static void Require(bool condition, string message, Report report)
    {
        if (!condition)
            throw new InvalidOperationException(message);
        report.checks.Add(message);
    }
}
