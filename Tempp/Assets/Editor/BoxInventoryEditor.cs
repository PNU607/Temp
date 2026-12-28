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

/// <summary>플레이 전에 상자 10칸과 인벤토리 5칸을 실제 씬/프리팹에 저장한다.</summary>
public static class BoxInventoryEditor
{
    private const string CatalogPath = "Assets/09.ScriptableObject/IngredientList.asset";
    private const string PanelPath = "Assets/02.Prefab/BoxPanelUI.prefab";
    private const string ScenePath = "Assets/00.Scene/GameScene.unity";
    private const string RequestPath = "Temp/BoxInventorySetup.request";
    private const string ReportPath = "Temp/BoxInventorySetup.json";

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

    [MenuItem("Tools/Box/Set Up Ingredient Slots")]
    public static void SetUp()
    {
        Report report = new Report();
        Scene scene = default;
        bool openedScene = false;
        try
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before setting up slots.");

            Ingredient catalog = AssetDatabase.LoadAssetAtPath<Ingredient>(CatalogPath);
            Sprite empty = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/05.Art/01.UI/02.Panel/EmptyPanel.png");
            Require(catalog != null && empty != null, "ingredient list and EmptyPanel sprite exist", report);
            ConnectIngredientIcons(catalog);
            Require(catalog.Ingredients.Count == 24, "ingredient list contains 24 ingredients", report);
            HashSet<string> ids = new HashSet<string>();
            foreach (IngredientData ingredient in catalog.Ingredients)
                Require(ingredient != null && ingredient.Icon != null && ids.Add(ingredient.Id),
                    "ingredient icon: " + ingredient?.Id, report);

            ConnectCatalog("Assets/02.Prefab/InteractableBox.prefab", typeof(InteractableBox), catalog);
            ConnectCatalog("Assets/02.Prefab/Player.prefab", typeof(NetworkPlayer), catalog);
            SetUpBoxPanel(empty);

            scene = SceneManager.GetSceneByPath(ScenePath);
            openedScene = !scene.IsValid() || !scene.isLoaded;
            if (openedScene)
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Additive);

            InventoryUI inventory = SetUpInventory(scene, empty);
            BoxPanelUI panel = FindInScene<BoxPanelUI>(scene);
            if (panel == null)
            {
                GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(
                    AssetDatabase.LoadAssetAtPath<GameObject>(PanelPath), scene);
                panel = instance.GetComponent<BoxPanelUI>();
            }

            Require(EditorSceneManager.SaveScene(scene), "game scene saved with the prepared UI", report);
            Validate(panel, inventory, empty, catalog, report);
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
        Debug.Log($"Box inventory setup: {report.passed}, {report.checks.Count} checks. {ReportPath}");
    }

    private static void ConnectIngredientIcons(Ingredient catalog)
    {
        Dictionary<string, Sprite> icons = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in Directory.GetFiles("Assets/05.Art/01.UI/01.Ingredient", "*.png"))
        {
            string filename = Path.GetFileNameWithoutExtension(path);
            string id = filename.Substring(filename.IndexOf('_') + 1);
            icons[id] = AssetDatabase.LoadAssetAtPath<Sprite>(path.Replace('\\', '/'));
        }

        SerializedObject data = new SerializedObject(catalog);
        SerializedProperty ingredients = data.FindProperty("_ingredients");
        for (int index = 0; index < ingredients.arraySize; index++)
        {
            SerializedProperty item = ingredients.GetArrayElementAtIndex(index);
            SerializedProperty icon = item.FindPropertyRelative("_icon");
            string id = item.FindPropertyRelative("_id").stringValue;
            if (icon.objectReferenceValue == null && icons.TryGetValue(id, out Sprite sprite))
                icon.objectReferenceValue = sprite;
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssetIfDirty(catalog);
    }

    private static void ConnectCatalog(string path, Type componentType, Ingredient catalog)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            SerializedObject data = new SerializedObject(root.GetComponent(componentType));
            data.FindProperty("_ingredientList").objectReferenceValue = catalog;
            data.ApplyModifiedPropertiesWithoutUndo();
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void SetUpBoxPanel(Sprite empty)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(PanelPath);
        try
        {
            BoxPanelUI ui = root.GetComponent<BoxPanelUI>();
            RectTransform contents = FindChild(root.transform, "Contents") as RectTransform;
            if (contents == null)
                throw new InvalidOperationException("BoxPanelUI is missing Contents.");

            GridLayoutGroup grid = GetOrAdd<GridLayoutGroup>(contents.gameObject);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 5;
            grid.startAxis = GridLayoutGroup.Axis.Horizontal;
            grid.startCorner = GridLayoutGroup.Corner.UpperLeft;
            grid.childAlignment = TextAnchor.MiddleCenter;
            grid.padding = new RectOffset(16, 16, 16, 16);
            grid.spacing = new Vector2(14f, 14f);
            float size = Mathf.Floor(Mathf.Min((contents.rect.width - 32f - 56f) / 5f,
                (contents.rect.height - 32f - 14f) / 2f));
            grid.cellSize = Vector2.one * Mathf.Max(24f, size);

            IngredientSlotUI[] slots = PrepareSlots(contents, InteractableBox.SlotCount, empty, grid.cellSize, true);
            SerializedObject data = new SerializedObject(ui);
            SetSlots(data, slots);
            Transform hint = FindChild(root.transform, "Hint");
            if (hint != null)
                data.FindProperty("_hint").objectReferenceValue = hint.GetComponent<TMP_Text>();
            data.ApplyModifiedPropertiesWithoutUndo();

            GameObject panel = (GameObject)data.FindProperty("_panelRoot").objectReferenceValue;
            panel.SetActive(true);
            LayoutRebuilder.ForceRebuildLayoutImmediate(contents);
            panel.SetActive(false);
            PrefabUtility.SaveAsPrefabAsset(root, PanelPath);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static InventoryUI SetUpInventory(Scene scene, Sprite empty)
    {
        Transform inventory = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            inventory = FindChild(root.transform, "Inventory");
            if (inventory != null)
                break;
        }
        if (inventory == null || inventory is not RectTransform rect)
            throw new InvalidOperationException("GameScene is missing the Inventory UI.");

        HorizontalLayoutGroup layout = GetOrAdd<HorizontalLayoutGroup>(inventory.gameObject);
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.padding = new RectOffset(32, 32, 24, 24);
        layout.spacing = 12f;
        layout.childControlWidth = layout.childControlHeight = false;
        layout.childForceExpandWidth = layout.childForceExpandHeight = false;
        float size = Mathf.Floor(Mathf.Min((rect.rect.width - 64f - 48f) / 5f, rect.rect.height - 48f));
        IngredientSlotUI[] slots = PrepareSlots(inventory, NetworkPlayer.InventoryCapacity, empty,
            Vector2.one * Mathf.Max(24f, size), true);

        CanvasGroup visibility = GetOrAdd<CanvasGroup>(inventory.gameObject);
        visibility.alpha = 1f;
        visibility.blocksRaycasts = visibility.interactable = false;
        Canvas canvas = GetOrAdd<Canvas>(inventory.gameObject);
        canvas.overrideSorting = true;
        canvas.sortingOrder = 110;
        GetOrAdd<GraphicRaycaster>(inventory.gameObject);
        InventoryUI ui = GetOrAdd<InventoryUI>(inventory.gameObject);
        SerializedObject data = new SerializedObject(ui);
        data.FindProperty("_visibility").objectReferenceValue = visibility;
        SetSlots(data, slots);
        data.ApplyModifiedPropertiesWithoutUndo();
        if (inventory.TryGetComponent(out Image background))
            background.raycastTarget = false;
        LayoutRebuilder.ForceRebuildLayoutImmediate(rect);
        EditorSceneManager.MarkSceneDirty(scene);
        return ui;
    }

    private static IngredientSlotUI[] PrepareSlots(Transform parent, int count, Sprite empty, Vector2 size, bool clickable)
    {
        IngredientSlotUI[] slots = new IngredientSlotUI[count];
        for (int index = 0; index < count; index++)
        {
            string name = $"Slot {index + 1:00}";
            Transform existing = parent.Find(name);
            RectTransform rect = existing as RectTransform;
            if (rect == null)
            {
                GameObject obj = new GameObject(name, typeof(RectTransform));
                obj.layer = 5;
                rect = obj.GetComponent<RectTransform>();
                rect.SetParent(parent, false);
            }
            rect.sizeDelta = size;
            rect.SetSiblingIndex(index);
            Image background = GetOrAdd<Image>(rect.gameObject);
            background.sprite = empty;
            background.color = Color.white;
            background.preserveAspect = true;
            background.raycastTarget = clickable;

            RectTransform iconRect = rect.Find("Icon") as RectTransform;
            if (iconRect == null)
            {
                GameObject iconObject = new GameObject("Icon", typeof(RectTransform));
                iconObject.layer = 5;
                iconRect = iconObject.GetComponent<RectTransform>();
                iconRect.SetParent(rect, false);
            }
            iconRect.anchorMin = Vector2.zero;
            iconRect.anchorMax = Vector2.one;
            iconRect.offsetMin = iconRect.offsetMax = Vector2.zero;
            Image icon = GetOrAdd<Image>(iconRect.gameObject);
            icon.sprite = null;
            icon.color = Color.white;
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.enabled = false;

            Button button = clickable ? GetOrAdd<Button>(rect.gameObject) : null;
            if (button != null)
            {
                button.targetGraphic = icon;
                button.interactable = false;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
            }
            IngredientSlotUI slot = GetOrAdd<IngredientSlotUI>(rect.gameObject);
            SerializedObject data = new SerializedObject(slot);
            data.FindProperty("_icon").objectReferenceValue = icon;
            data.FindProperty("_button").objectReferenceValue = button;
            data.ApplyModifiedPropertiesWithoutUndo();
            slots[index] = slot;
        }
        return slots;
    }

    private static void SetSlots(SerializedObject data, IngredientSlotUI[] slots)
    {
        SerializedProperty array = data.FindProperty("_slots");
        array.arraySize = slots.Length;
        for (int index = 0; index < slots.Length; index++)
            array.GetArrayElementAtIndex(index).objectReferenceValue = slots[index];
    }

    private static T GetOrAdd<T>(GameObject obj) where T : Component
    {
        return obj.TryGetComponent(out T component) ? component : obj.AddComponent<T>();
    }

    private static Transform FindChild(Transform parent, string name)
    {
        if (parent.name == name)
            return parent;
        foreach (Transform child in parent)
        {
            Transform found = FindChild(child, name);
            if (found != null)
                return found;
        }
        return null;
    }

    private static T FindInScene<T>(Scene scene) where T : Component
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            T component = root.GetComponentInChildren<T>(true);
            if (component != null)
                return component;
        }
        return null;
    }

    private static void Validate(BoxPanelUI panel, InventoryUI inventory, Sprite empty, Ingredient catalog, Report report)
    {
        GridLayoutGroup grid = panel.GetComponentInChildren<GridLayoutGroup>(true);
        Require(grid != null && grid.constraint == GridLayoutGroup.Constraint.FixedColumnCount &&
                grid.constraintCount == 5 && grid.transform.childCount == 10,
            "box Contents has a saved 5-column, 2-row grid with 10 slots", report);
        Require(inventory.GetComponent<HorizontalLayoutGroup>() != null && inventory.transform.childCount == 5,
            "scene Inventory has a saved horizontal layout with 5 slots", report);

        foreach (IngredientSlotUI slot in panel.GetComponentsInChildren<IngredientSlotUI>(true))
            ValidateEmptySlot(slot, empty, true);
        foreach (IngredientSlotUI slot in inventory.GetComponentsInChildren<IngredientSlotUI>(true))
            ValidateEmptySlot(slot, empty, true);
        Require(panel.GetComponentsInChildren<IngredientSlotUI>(true).Length == 10 &&
                inventory.GetComponentsInChildren<IngredientSlotUI>(true).Length == 5,
            "all 15 slots already exist and display EmptyPanel before Play", report);

        SerializedObject panelData = new SerializedObject(panel);
        Require(!((GameObject)panelData.FindProperty("_panelRoot").objectReferenceValue).activeSelf &&
                panelData.FindProperty("_slots").arraySize == 10 &&
                new SerializedObject(inventory).FindProperty("_slots").arraySize == 5,
            "scene panel starts closed and both slot arrays are wired", report);
        InteractableBox box = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/02.Prefab/InteractableBox.prefab")
            .GetComponent<InteractableBox>();
        NetworkPlayer player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/02.Prefab/Player.prefab")
            .GetComponent<NetworkPlayer>();
        Require(box.IngredientList == catalog && player.IngredientList == catalog,
            "box and player use the same ingredient list", report);
    }

    private static void ValidateEmptySlot(IngredientSlotUI slot, Sprite empty, bool clickable)
    {
        SerializedObject data = new SerializedObject(slot);
        Image icon = data.FindProperty("_icon").objectReferenceValue as Image;
        if (slot.GetComponent<Image>().sprite != empty || icon == null || icon.enabled ||
            (clickable && (slot.Button == null || slot.Button.interactable)))
            throw new InvalidOperationException("Unconfigured empty slot: " + slot.name);
    }

    private static void Require(bool condition, string name, Report report)
    {
        if (!condition)
            throw new InvalidOperationException(name);
        report.checks.Add(name);
    }
}
