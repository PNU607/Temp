using System;
using System.Collections.Generic;
using System.IO;
using Fusion;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>사용자가 만든 SnackPanel과 세로 배치를 플레이 전에 연결한다.</summary>
public static class SnackObjectiveEditor
{
    private const string CatalogPath = "Assets/09.ScriptableObject/SnackList.asset";
    private const string PrefabPath = "Assets/02.Prefab/SnackPanel.prefab";
    private const string ScenePath = "Assets/00.Scene/GameScene.unity";
    private const string RequestPath = "Temp/SnackObjectiveSetup.request";
    private const string ReportPath = "Temp/SnackObjectiveSetup.json";

    [Serializable]
    private sealed class Report
    {
        public bool passed;
        public string error;
        public List<string> checks = new List<string>();
        public List<string> missingSnackIcons = new List<string>();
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

    [MenuItem("Tools/Snack/Set Up Objective Panels")]
    public static void SetUp()
    {
        Report report = new Report();
        Scene scene = default;
        bool openedScene = false;
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before setting up objective panels.");
            Snack catalog = AssetDatabase.LoadAssetAtPath<Snack>(CatalogPath);
            Sprite empty = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/05.Art/01.UI/02.Panel/EmptyPanel.png");
            Require(catalog != null && catalog.IngredientList != null && empty != null,
                "snack list, ingredient list and empty sprite exist", report);
            ConnectMatchingIcons(catalog);
            Require(catalog.Snacks.Count == 10, "snack list contains 10 snacks", report);
            HashSet<string> ids = new HashSet<string>();
            foreach (SnackData snack in catalog.Snacks)
            {
                Require(catalog.HasValidRecipe(snack) && ids.Add(snack.Id), "three-ingredient recipe: " + snack?.Id, report);
                if (snack.Icon == null)
                    report.missingSnackIcons.Add(snack.Id);
            }

            ConfigurePrefab(empty);
            scene = SceneManager.GetSceneByPath(ScenePath);
            openedScene = !scene.IsValid() || !scene.isLoaded;
            if (openedScene)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);
            Transform randomSnack = FindInScene(scene, "RandomSnack");
            Transform content = randomSnack != null ? randomSnack.Find("Content") : null;
            Require(content != null && content.GetComponent<VerticalLayoutGroup>() != null,
                "Canvas/RandomSnack/Content has the existing vertical layout", report);
            if (content.childCount > SnackObjectives.SlotCount)
                throw new InvalidOperationException("Content has extra children; keep three SnackPanel rows.");

            SnackObjectives objectives = FindComponentInScene<SnackObjectives>(scene);
            if (objectives == null)
            {
                GameObject root = new GameObject("SnackObjectives", typeof(NetworkObject), typeof(SnackObjectives));
                SceneManager.MoveGameObjectToScene(root, scene);
                Undo.RegisterCreatedObjectUndo(root, "Create shared snack objectives");
                objectives = root.GetComponent<SnackObjectives>();
            }
            SerializedObject stateData = new SerializedObject(objectives);
            stateData.FindProperty("_snackList").objectReferenceValue = catalog;
            stateData.ApplyModifiedPropertiesWithoutUndo();
            SerializedObject networkData = new SerializedObject(objectives.GetComponent<NetworkObject>());
            SerializedProperty behaviours = networkData.FindProperty("NetworkedBehaviours");
            behaviours.arraySize = 1;
            behaviours.GetArrayElementAtIndex(0).objectReferenceValue = objectives;
            networkData.ApplyModifiedPropertiesWithoutUndo();

            SnackPanelUI[] panels = PreparePanels(content);
            RandomSnackUI ui = randomSnack.GetComponent<RandomSnackUI>();
            if (ui == null)
                ui = Undo.AddComponent<RandomSnackUI>(randomSnack.gameObject);
            SerializedObject uiData = new SerializedObject(ui);
            uiData.FindProperty("_objectives").objectReferenceValue = objectives;
            SerializedProperty panelArray = uiData.FindProperty("_panels");
            panelArray.arraySize = panels.Length;
            for (int index = 0; index < panels.Length; index++)
                panelArray.GetArrayElementAtIndex(index).objectReferenceValue = panels[index];
            uiData.ApplyModifiedPropertiesWithoutUndo();

            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)content);
            Require(EditorSceneManager.SaveScene(scene), "game scene saved with three prepared panels", report);
            Require(content.childCount == 3, "exactly three complete panels exist before Play", report);
            foreach (SnackPanelUI panel in panels)
            {
                SerializedObject data = new SerializedObject(panel);
                Require(panel.transform.childCount == 4 && panel.GetComponent<HorizontalLayoutGroup>() != null &&
                        data.FindProperty("_snackImage").objectReferenceValue != null &&
                        data.FindProperty("_ingredientImages").arraySize == 3,
                    "panel has one snack image followed by three ingredient images: " + panel.name, report);
            }
            Require(objectives.GetComponent<NetworkObject>().NetworkedBehaviours.Length == 1 &&
                    objectives.GetComponent<NetworkObject>().NetworkedBehaviours[0] == objectives,
                "shared scene objectives are registered with Fusion", report);
            report.passed = true;
        }
        catch (Exception exception)
        {
            report.error = exception.ToString();
            Debug.LogException(exception);
        }
        finally
        {
            if (openedScene && scene.IsValid() && scene.isLoaded)
                EditorSceneManager.CloseScene(scene, true);
        }
        File.WriteAllText(ReportPath, JsonUtility.ToJson(report, true));
        Debug.Log($"Snack objective setup: {report.passed}, {report.checks.Count} checks, " +
                  $"{report.missingSnackIcons.Count} missing snack icons. {ReportPath}");
    }

    private static void ConnectMatchingIcons(Snack catalog)
    {
        Dictionary<string, Sprite> icons = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in Directory.GetFiles("Assets/05.Art/01.UI/00.Snack", "*.png"))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            icons[name.Substring(name.IndexOf('_') + 1)] = AssetDatabase.LoadAssetAtPath<Sprite>(path.Replace('\\', '/'));
        }
        SerializedObject data = new SerializedObject(catalog);
        SerializedProperty snacks = data.FindProperty("_snacks");
        for (int index = 0; index < snacks.arraySize; index++)
        {
            SerializedProperty snack = snacks.GetArrayElementAtIndex(index);
            SerializedProperty icon = snack.FindPropertyRelative("_icon");
            if (icon.objectReferenceValue == null &&
                icons.TryGetValue(snack.FindPropertyRelative("_id").stringValue, out Sprite sprite))
                icon.objectReferenceValue = sprite;
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssetIfDirty(catalog);
    }

    private static void ConfigurePrefab(Sprite empty)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            SnackPanelUI panel = root.GetComponent<SnackPanelUI>();
            if (panel == null)
                panel = root.AddComponent<SnackPanelUI>();
            SerializedObject data = new SerializedObject(panel);
            data.FindProperty("_snackImage").objectReferenceValue = root.transform.Find("SnackImage").GetComponent<Image>();
            data.FindProperty("_emptySprite").objectReferenceValue = empty;
            SerializedProperty images = data.FindProperty("_ingredientImages");
            images.arraySize = Snack.RecipeSize;
            for (int index = 0; index < images.arraySize; index++)
                images.GetArrayElementAtIndex(index).objectReferenceValue =
                    root.transform.Find($"Ingredient{index + 1}Image").GetComponent<Image>();
            data.ApplyModifiedPropertiesWithoutUndo();
            foreach (Image image in root.GetComponentsInChildren<Image>(true))
            {
                image.raycastTarget = false;
                if (image.transform != root.transform)
                    image.preserveAspect = true;
            }
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static SnackPanelUI[] PreparePanels(Transform content)
    {
        SnackPanelUI[] panels = new SnackPanelUI[SnackObjectives.SlotCount];
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        for (int index = 0; index < panels.Length; index++)
        {
            Transform existing = index < content.childCount ? content.GetChild(index) : null;
            SnackPanelUI panel = existing != null ? existing.GetComponent<SnackPanelUI>() : null;
            if (panel == null)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, content);
                Undo.RegisterCreatedObjectUndo(instance, "Prepare snack objective panel");
                instance.name = existing != null ? existing.name : $"SnackPanel ({index + 1})";
                instance.transform.SetSiblingIndex(index);
                if (existing != null)
                    Undo.DestroyObjectImmediate(existing.gameObject);
                panel = instance.GetComponent<SnackPanelUI>();
            }
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)panel.transform);
            panels[index] = panel;
        }
        return panels;
    }

    private static Transform FindInScene(Scene scene, string name)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == name)
                    return child;
            }
        }
        return null;
    }

    private static T FindComponentInScene<T>(Scene scene) where T : Component
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            T component = root.GetComponentInChildren<T>(true);
            if (component != null)
                return component;
        }
        return null;
    }

    private static void Require(bool condition, string message, Report report)
    {
        if (!condition)
            throw new InvalidOperationException(message);
        report.checks.Add(message);
    }
}
