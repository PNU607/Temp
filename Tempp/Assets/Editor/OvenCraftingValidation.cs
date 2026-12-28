using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Fusion;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

/// <summary>Single 모드에서 실제 Fusion 상태와 5초 제작/취소 흐름을 검증한다.</summary>
public static class OvenCraftingValidation
{
    private const string RequestPath = "Temp/OvenCraftingValidation.request";
    private const string ReportPath = "Temp/OvenCraftingValidation.json";
    private const string SessionKey = "OvenCraftingValidation.Running";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Serializable]
    private sealed class Report
    {
        public bool passed;
        public string error;
        public float elapsedSeconds;
        public float simulatedSeconds;
        public List<string> checks = new List<string>();
    }

    [InitializeOnLoadMethod]
    private static void Initialize()
    {
        EditorApplication.playModeStateChanged += OnPlayModeChanged;
        EditorApplication.update += BeginRequested;
    }

    private static void BeginRequested()
    {
        if (!File.Exists(RequestPath) || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode)
            return;
        EditorApplication.update -= BeginRequested;
        if (!File.Exists(RequestPath))
            return;
        File.Delete(RequestPath);
        Run();
    }

    [MenuItem("Tools/Validation/Oven Crafting (Play Mode)")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating)
            return;
        SessionState.SetBool(SessionKey, true);
        EditorApplication.EnterPlaymode();
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(SessionKey, false))
            EditorApplication.delayCall += RunInPlayMode;
        if (state == PlayModeStateChange.EnteredEditMode)
            SessionState.EraseBool(SessionKey);
    }

    private static async void RunInPlayMode()
    {
        Report report = new Report();
        NetworkRunner runner = null;
        Snack duplicateCatalog = null;
        try
        {
            GameObject root = new GameObject("Oven Crafting Validation Runner");
            Object.DontDestroyOnLoad(root);
            runner = root.AddComponent<NetworkRunner>();
            runner.ProvideInput = false;
            NetworkSceneManagerDefault scenes = root.AddComponent<NetworkSceneManagerDefault>();
            StartGameResult started = await runner.StartGame(new StartGameArgs
            {
                GameMode = GameMode.Single,
                Scene = SceneRef.FromIndex(SceneUtility.GetBuildIndexByScenePath("Assets/00.Scene/GameScene.unity")),
                SceneManager = scenes
            });
            Require(started.Ok, "offline Fusion runner starts", report);

            SnackObjectives objectives = null;
            float sceneDeadline = Time.realtimeSinceStartup + 15f;
            while (objectives == null && runner.IsRunning && Time.realtimeSinceStartup < sceneDeadline)
            {
                objectives = SnackObjectives.FindForRunner(runner);
                if (objectives == null)
                    await Task.Delay(50);
            }
            Require(objectives != null, "game scene spawns shared snack objectives", report);
            Snack catalog = objectives.SnackList;
            Vector3 origin = new Vector3(40f, 0f, 40f);
            NetworkPlayer player = runner.Spawn(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/02.Prefab/Player.prefab")
                .GetComponent<NetworkObject>(), origin, Quaternion.identity, runner.LocalPlayer,
                onBeforeSpawned: (_, obj) => obj.GetComponent<NetworkPlayer>().Role = PlayerRole.Thief).GetComponent<NetworkPlayer>();
            runner.SetPlayerObject(runner.LocalPlayer, player.Object);
            player.GetComponent<NetworkCharacterController>().gravity = 0f;
            InteractableOven oven = runner.Spawn(AssetDatabase.LoadAssetAtPath<GameObject>(OvenCraftingEditor.OvenPath)
                .GetComponent<NetworkObject>(), origin + new Vector3(0f, .5f, 1.4f), Quaternion.identity).GetComponent<InteractableOven>();

            SetInventory(player);
            Require(!oven.TryInteract(player) && !player.IsCrafting && !player.IsBoxPanelOpen,
                "missing ingredients reject crafting without opening a panel", report);
            player.Role = PlayerRole.Police;
            Require(!oven.CanInteract(player) && !oven.TryInteract(player), "police cannot use the oven", report);
            player.Role = PlayerRole.Thief;

            duplicateCatalog = Object.Instantiate(catalog);
            SerializedObject recipeData = new SerializedObject(duplicateCatalog);
            SerializedProperty recipe = recipeData.FindProperty("_snacks").GetArrayElementAtIndex(0).FindPropertyRelative("_recipe");
            string repeatedId = recipe.GetArrayElementAtIndex(0).FindPropertyRelative("_ingredientId").stringValue;
            recipe.GetArrayElementAtIndex(1).FindPropertyRelative("_ingredientId").stringValue = repeatedId;
            recipeData.ApplyModifiedPropertiesWithoutUndo();
            SnackData duplicateSnack = duplicateCatalog.GetByKey(1);
            int[] duplicateKeys = RecipeKeys(duplicateCatalog, duplicateSnack);
            SetInventory(player, duplicateKeys[0], duplicateKeys[2]);
            Require(!player.CanCraftSnack(duplicateCatalog, duplicateSnack) &&
                    !(bool)Invoke(player, "TryConsumeRecipe", duplicateCatalog, duplicateSnack) && player.InventoryCount == 2,
                "a repeated recipe ingredient needs separate copies and failed consumption is atomic", report);
            SetInventory(player, duplicateKeys[0], duplicateKeys[0], duplicateKeys[2], duplicateKeys[2]);
            Require(player.CanCraftSnack(duplicateCatalog, duplicateSnack) &&
                    (bool)Invoke(player, "TryConsumeRecipe", duplicateCatalog, duplicateSnack) &&
                    player.InventoryCount == 1 && player.InventoryItems[0] == duplicateKeys[2],
                "a valid recipe consumes exactly the required copies and preserves extras", report);

            int firstKey = 1;
            int[] firstRecipe = RecipeKeys(catalog, catalog.GetByKey(firstKey));
            int secondKey = Enumerable.Range(2, catalog.Snacks.Count - 1).First(key =>
                firstRecipe.Union(RecipeKeys(catalog, catalog.GetByKey(key))).Count() <= NetworkPlayer.InventoryCapacity);
            int[] bothRecipes = firstRecipe.Union(RecipeKeys(catalog, catalog.GetByKey(secondKey))).ToArray();
            objectives.TargetKeys.Set(0, firstKey);
            objectives.TargetKeys.Set(1, secondKey);
            SetProperty(objectives, "TargetCount", 2);
            SetProperty(objectives, "CompletedMask", 0);
            SetInventory(player, bothRecipes);
            Require(oven.TryInteract(player) && player.IsCrafting &&
                    (int)GetProperty(player, "CraftingTargetSlot") == 0 && player.InventoryCount == bothRecipes.Length &&
                    !player.IsBoxPanelOpen && !player.IsLocalBoxPanelOpen,
                "multiple valid targets select the top panel and reserve no ingredients", report);
            Invoke(player, "CancelCrafting");

            SetProperty(objectives, "CompletedMask", 1);
            Require(oven.TryInteract(player) && (int)GetProperty(player, "CraftingTargetSlot") == 1,
                "already completed targets are skipped in panel order", report);
            Invoke(player, "CancelCrafting");
            SetProperty(objectives, "CompletedMask", 0);

            SetInventory(player, firstRecipe);
            Require(oven.TryInteract(player), "valid target begins crafting", report);
            Invoke(player, "UpdateCrafting", true, new NetworkInputData { Direction = Vector3.forward }, false);
            Require(!player.IsCrafting && player.InventoryCount == firstRecipe.Length && !objectives.IsCompleted(0),
                "movement input cancels crafting and preserves the recipe", report);

            Require(oven.TryInteract(player) && player.TryStartAbility(.1f, 0f) && !player.IsCrafting &&
                    player.InventoryCount == firstRecipe.Length, "using a skill cancels crafting without ingredient loss", report);
            SetProperty(player, "AbilityDurationTimer", default(TickTimer));
            SetProperty(player, "AbilityCooldownTimer", default(TickTimer));

            Require(oven.TryInteract(player), "crafting can restart after a cancellation", report);
            player.transform.position = origin + Vector3.right * .05f;
            Invoke(player, "UpdateCrafting", false, default(NetworkInputData), false);
            Require(!player.IsCrafting && player.InventoryCount == firstRecipe.Length,
                "actual displacement also cancels crafting", report);
            player.GetComponent<NetworkCharacterController>().Teleport(origin, Quaternion.identity);

            Require(oven.TryInteract(player) && player.CraftingProgress < .05f,
                "a restarted craft begins at zero", report);
            float startedAt = Time.realtimeSinceStartup;
            int startedTick = runner.Tick;
            if (Camera.main != null)
                Camera.main.transform.rotation = Quaternion.Euler(35f, 75f, 0f);
            await Task.Delay(2000);
            Require(player.IsCrafting && player.InventoryCount == firstRecipe.Length &&
                    player.CraftingProgress > .25f && player.CraftingProgress < .75f,
                "camera movement does not cancel and ingredients remain until completion", report);
            Require((float)typeof(NetworkPlayer).GetField("_wallWorkBlend", Private).GetValue(player) > .8f,
                "thief plays the shared wall work animation while crafting", report);

            CraftingProgressUI progress = Object.FindFirstObjectByType<CraftingProgressUI>();
            Require(progress != null && progress.GetComponent<CanvasGroup>().alpha == 1f &&
                    progress.GetComponentInChildren<Scrollbar>().size > .25f &&
                    !progress.GetComponent<CanvasGroup>().blocksRaycasts,
                "local bottom progress bar shows increasing progress without locking the camera", report);
            ScreenCapture.CaptureScreenshot("Temp/OvenCraftingPreview.png");

            float deadline = Time.realtimeSinceStartup + 4f;
            while (player.IsCrafting && Time.realtimeSinceStartup < deadline)
                await Task.Delay(30);
            report.elapsedSeconds = Time.realtimeSinceStartup - startedAt;
            report.simulatedSeconds = ((int)runner.Tick - startedTick) * runner.DeltaTime;
            Require(!player.IsCrafting && report.simulatedSeconds >= NetworkPlayer.CraftingDuration - runner.DeltaTime &&
                    report.simulatedSeconds < NetworkPlayer.CraftingDuration + .25f &&
                    player.InventoryCount == 0 && player.CraftedSnackCount == 1 && objectives.IsCompleted(0) && !objectives.IsCompleted(1),
                "five seconds complete one snack, consume its ingredients, and synchronize only its objective", report);
            await Task.Delay(50);
            Require(progress.GetComponentInChildren<Scrollbar>().size == 1f,
                "successful crafting displays 100 percent", report);
            RandomSnackUI randomUi = Object.FindFirstObjectByType<RandomSnackUI>();
            SnackPanelUI[] panels = (SnackPanelUI[])typeof(RandomSnackUI).GetField("_panels", Private).GetValue(randomUi);
            Require(panels[0].IsCompleted && !panels[1].IsCompleted,
                "the completed snack panel dims while the next panel stays normal", report);
            await Task.Delay(220);
            Require(progress.GetComponent<CanvasGroup>().alpha == 0f,
                "progress UI hides after completion", report);

            SetInventory(player, firstRecipe);
            Require(!(bool)Invoke(objectives, "TryCompleteTarget", player, 0) && player.InventoryCount == firstRecipe.Length,
                "duplicate completion does not consume another recipe", report);

            SetProperty(objectives, "CompletedMask", 0);
            Require(oven.TryInteract(player), "another craft begins for cancellation UI validation", report);
            Invoke(progress, "LateUpdate");
            Invoke(player, "UpdateCrafting", true, new NetworkInputData { Direction = Vector3.left }, false);
            Invoke(progress, "LateUpdate");
            Require(!player.IsCrafting && progress.GetComponent<CanvasGroup>().alpha == 0f &&
                    progress.GetComponentInChildren<Scrollbar>().size == 0f,
                "cancellation immediately hides and resets the progress UI", report);

            SetInventory(player);
            InteractableBox box = runner.Spawn(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/02.Prefab/InteractableBox.prefab")
                .GetComponent<NetworkObject>(), origin + new Vector3(1.2f, .5f, .8f), Quaternion.identity).GetComponent<InteractableBox>();
            int count = box.ItemCount;
            int ingredientKey = box.Items[0];
            Require(box.TryInteract(player) && player.IsBoxPanelOpen && box.TryTakeIngredient(player, ingredientKey) &&
                    player.InventoryCount == 1 && box.ItemCount == count - 1 &&
                    box.TryReturnIngredient(player, ingredientKey) && player.InventoryCount == 0 && box.ItemCount == count,
                "existing box interaction and take/return still work after shared interaction extraction", report);
            report.passed = true;
        }
        catch (Exception exception)
        {
            report.error = exception.ToString();
            Debug.LogException(exception);
        }
        finally
        {
            File.WriteAllText(ReportPath, JsonUtility.ToJson(report, true));
            Debug.Log($"Oven crafting validation: {report.passed}, {report.checks.Count} checks. {ReportPath}");
            if (duplicateCatalog != null)
                Object.Destroy(duplicateCatalog);
            if (runner != null && runner.IsRunning)
                await runner.Shutdown();
            EditorApplication.ExitPlaymode();
        }
    }

    private static int[] RecipeKeys(Snack catalog, SnackData snack)
    {
        return snack.Recipe.Select(item => catalog.IngredientList.GetKeyById(item.IngredientId)).ToArray();
    }

    private static void SetInventory(NetworkPlayer player, params int[] keys)
    {
        for (int slot = 0; slot < NetworkPlayer.InventoryCapacity; slot++)
            player.InventoryItems.Set(slot, slot < keys.Length ? keys[slot] : 0);
        SetProperty(player, "InventoryCount", keys.Length);
    }

    private static object GetProperty(object target, string name)
    {
        return target.GetType().GetProperty(name, Private | BindingFlags.Public).GetValue(target);
    }

    private static void SetProperty(object target, string name, object value)
    {
        target.GetType().GetProperty(name, Private | BindingFlags.Public).SetValue(target, value);
    }

    private static object Invoke(object target, string method, params object[] arguments)
    {
        return target.GetType().GetMethod(method, Private).Invoke(target, arguments);
    }

    private static void Require(bool condition, string message, Report report)
    {
        if (!condition)
            throw new InvalidOperationException(message);
        report.checks.Add(message);
    }
}
