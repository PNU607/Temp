using Fusion;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
using UnityEngine.SceneManagement;

public class NetworkPlayer : NetworkBehaviour
{
    public const int InventoryCapacity = 5;
    public const float CraftingDuration = 5f;

    [System.Serializable]
    private struct Character
    {
        public GameObject Model;
        public AnimationClip RunClip;
        public AnimationClip IdleClip;
        public Vector3 Offset;
    }

    [Networked] public PlayerRole Role { get; set; }
    [Networked] public NetworkObject OpenedBox { get; private set; }
    [Networked, Capacity(InventoryCapacity)] public NetworkArray<int> InventoryItems => default;
    [Networked] public int InventoryCount { get; private set; }
    [Networked] private NetworkButtons PreviousButtons { get; set; }
    [Networked] private TickTimer AbilityDurationTimer { get; set; }
    [Networked] private TickTimer AbilityCooldownTimer { get; set; }
    [Networked] private TickTimer WallCastTimer { get; set; }
    [Networked] private int WallCastStartTick { get; set; }
    [Networked] private int WallCastRequestId { get; set; }
    [Networked] private Vector3 WallCastPosition { get; set; }
    [Networked] private TickTimer CraftingTimer { get; set; }
    [Networked] private int CraftingStartTick { get; set; }
    [Networked] private int CraftingTargetSlot { get; set; }
    [Networked] private NetworkObject CraftingOven { get; set; }
    [Networked] private NetworkObject CraftingObjectives { get; set; }
    [Networked] private Vector3 CraftingStartPosition { get; set; }
    [Networked] public int CraftedSnackCount { get; private set; }
    [SerializeField] private PlayerMovement _movement;
    [SerializeField] private BoxPanelUI _boxPanelPrefab;
    [SerializeField] private CraftingProgressUI _craftingProgressPrefab;
    [SerializeField] private Ingredient _ingredientList;
    [Header("Role Characters")]
    [SerializeField] private Character[] _thiefCharacters;
    [SerializeField] private Character[] _policeCharacters;
    [SerializeField] private Vector3 _modelScale = new Vector3(.55f, .60f, .55f);
    [SerializeField] private float _visualGroundOffset = -.043f;
    [SerializeField, Min(1f)] private float _turnSpeed = 720f;
    [SerializeField, Min(0.01f)] private float _motionBlendDuration = 0.16f;

    [Networked] private int CharacterIndex { get; set; }

    private Transform _visualRoot;
    private Quaternion _visualRotation;
    private PlayableGraph _animationGraph;
    private AnimationMixerPlayable _motionMixer;
    private AnimationClipPlayable _runPlayable;
    private AnimationClipPlayable _crouchWalkPlayable;
    private AnimationClipPlayable _wallWorkPlayable;
    private float _runBlend;
    private float _crouchBlend;
    private float _wallWorkBlend;
    private const float WallWorkCycleDuration = .60f;
    private const float WallCastDuration = WallWorkCycleDuration * 2f;
    private int _displayedIndex = -1;
    private PlayerRole _displayedRole = PlayerRole.None;
    private PlayerRole _selectedCharacterRole = PlayerRole.None;
    private PlayerRole _attachedRole = PlayerRole.None;
    private ThirdPersonCamera _camera;
    private Player _player;
    private BoxPanelUI _boxPanel;
    private InventoryUI _inventoryUI;
    private CraftingProgressUI _craftingUI;
    private NetworkObject _presentedBox;

    public bool IsLocalBoxPanelOpen { get; private set; }
    public bool IsBoxPanelOpen => Object != null && Object.IsValid && OpenedBox != null;
    public Ingredient IngredientList => _ingredientList;
    public bool IsInventoryFull => Object != null && Object.IsValid && InventoryCount >= InventoryCapacity;

    public bool IsWallCasting => Object != null && Object.IsValid && WallCastTimer.IsRunning;
    public bool IsCrafting => Object != null && Object.IsValid && CraftingTimer.IsRunning;
    public float CraftingProgress => IsCrafting
        ? Mathf.Clamp01(1f - (CraftingTimer.RemainingTime(Runner) ?? 0f) / CraftingDuration)
        : 0f;

    public bool IsAbilityActive => Object != null && Object.IsValid &&
                                   !AbilityDurationTimer.ExpiredOrNotRunning(Runner);

    public bool CanUseAbility => Object != null && Object.IsValid &&
                                 !IsBoxPanelOpen &&
                                 AbilityDurationTimer.ExpiredOrNotRunning(Runner) &&
                                 AbilityCooldownTimer.ExpiredOrNotRunning(Runner);

    /// <summary>
    /// 능력의 지속 시간과 쿨타임을 모든 클라이언트에 동기화한다.
    /// 쿨타임은 능력 효과가 끝난 뒤부터 계산한다.
    /// </summary>
    public bool TryStartAbility(float duration, float cooldown)
    {
        if (!CanUseAbility || !Object.HasStateAuthority)
            return false;

        CancelCrafting();
        AbilityDurationTimer = TickTimer.CreateFromSeconds(Runner, duration);
        AbilityCooldownTimer = TickTimer.CreateFromSeconds(Runner, duration + cooldown);
        return true;
    }

    public bool TryOpenBox(InteractableBox box)
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority || IsBoxPanelOpen || IsWallCasting || IsCrafting ||
            box == null || !box.CanInteract(this))
            return false;

        OpenedBox = box.Object;
        return true;
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_CloseBox()
    {
        OpenedBox = null;
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_TakeIngredient(NetworkId boxId, int ingredientKey)
    {
        if (Role != PlayerRole.Thief || !IsBoxPanelOpen || OpenedBox.Id != boxId ||
            !OpenedBox.TryGetComponent(out InteractableBox box))
            return;

        box.TryTakeIngredient(this, ingredientKey);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_ReturnIngredient(NetworkId boxId, int ingredientKey)
    {
        if (Role != PlayerRole.Thief || !IsBoxPanelOpen || OpenedBox.Id != boxId ||
            !OpenedBox.TryGetComponent(out InteractableBox box))
            return;

        box.TryReturnIngredient(this, ingredientKey);
    }

    internal bool TryStoreIngredient(int ingredientKey)
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority ||
            Role != PlayerRole.Thief || InventoryCount >= InventoryCapacity ||
            _ingredientList == null || _ingredientList.GetByKey(ingredientKey) == null)
            return false;

        InventoryItems.Set(InventoryCount, ingredientKey);
        InventoryCount++;
        return true;
    }

    internal bool TryRemoveIngredient(int ingredientKey)
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority ||
            Role != PlayerRole.Thief || ingredientKey <= 0)
            return false;

        // 슬롯이 당겨져도 클릭한 재료 키에 해당하는 물건 하나만 제거한다.
        for (int slot = 0; slot < InventoryCount; slot++)
        {
            if (InventoryItems[slot] != ingredientKey)
                continue;

            for (int index = slot; index < InventoryCount - 1; index++)
                InventoryItems.Set(index, InventoryItems[index + 1]);
            InventoryItems.Set(InventoryCount - 1, 0);
            InventoryCount--;
            return true;
        }

        return false;
    }

    public bool CanCraftSnack(Snack catalog, SnackData snack)
    {
        return TryGetRecipeSlots(catalog, snack, out _);
    }

    private bool TryGetRecipeSlots(Snack catalog, SnackData snack, out int usedSlots)
    {
        usedSlots = 0;
        if (Object == null || !Object.IsValid || Role != PlayerRole.Thief || catalog == null ||
            catalog.IngredientList != _ingredientList || !catalog.HasValidRecipe(snack))
            return false;

        foreach (SnackData.RecipeIngredient ingredient in snack.Recipe)
        {
            int key = _ingredientList.GetKeyById(ingredient.IngredientId);
            int matchedSlot = -1;
            for (int slot = 0; slot < InventoryCount; slot++)
            {
                if ((usedSlots & (1 << slot)) == 0 && InventoryItems[slot] == key)
                {
                    matchedSlot = slot;
                    break;
                }
            }
            if (matchedSlot < 0)
                return false;
            usedSlots |= 1 << matchedSlot;
        }
        return true;
    }

    internal bool TryConsumeRecipe(Snack catalog, SnackData snack)
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority ||
            !TryGetRecipeSlots(catalog, snack, out int usedSlots))
            return false;

        // 조합 전체를 먼저 검사하므로, 재료가 모자라면 하나도 소모하지 않는다.
        int remaining = 0;
        for (int slot = 0; slot < InventoryCount; slot++)
        {
            if ((usedSlots & (1 << slot)) == 0)
                InventoryItems.Set(remaining++, InventoryItems[slot]);
        }
        for (int slot = remaining; slot < InventoryCount; slot++)
            InventoryItems.Set(slot, 0);
        InventoryCount = remaining;
        return true;
    }

    public bool TryStartCrafting(InteractableOven oven)
    {
        if (Object == null || !Object.IsValid || !Object.HasStateAuthority ||
            Role != PlayerRole.Thief || IsCrafting || IsBoxPanelOpen || IsWallCasting || IsAbilityActive ||
            oven == null || !oven.CanInteract(this))
            return false;

        SnackObjectives objectives = SnackObjectives.FindForRunner(Runner);
        if (objectives == null || !objectives.TryFindCraftableTarget(this, out int targetSlot))
            return false;

        CraftingOven = oven.Object;
        CraftingObjectives = objectives.Object;
        CraftingTargetSlot = targetSlot;
        CraftingStartPosition = transform.position;
        CraftingStartTick = Runner.Tick;
        CraftingTimer = TickTimer.CreateFromSeconds(Runner, CraftingDuration);
        return true;
    }

    private void CancelCrafting()
    {
        CraftingTimer = default;
        CraftingOven = null;
        CraftingObjectives = null;
        CraftingTargetSlot = -1;
    }

    private void UpdateCrafting(bool hasInput, NetworkInputData input, bool abilityPressed)
    {
        if (!IsCrafting)
            return;

        Vector3 displacement = transform.position - CraftingStartPosition;
        displacement.y = 0f;
        if ((hasInput && (input.Direction.sqrMagnitude > .0001f || (abilityPressed && CanUseAbility))) ||
            displacement.sqrMagnitude > .0001f || IsBoxPanelOpen || IsWallCasting ||
            CraftingOven == null || !CraftingOven.IsValid ||
            !CraftingOven.TryGetComponent(out InteractableOven oven) || !oven.CanInteract(this) ||
            CraftingObjectives == null || !CraftingObjectives.IsValid ||
            !CraftingObjectives.TryGetComponent(out SnackObjectives objectives) ||
            !objectives.CanCraftTarget(this, CraftingTargetSlot))
        {
            CancelCrafting();
            return;
        }

        // 만료 틱에도 취소 입력을 먼저 검사한 후 재료와 목표를 함께 갱신한다.
        if (CraftingTimer.Expired(Runner))
        {
            if (objectives.TryCompleteTarget(this, CraftingTargetSlot))
                CraftedSnackCount++;
            CancelCrafting();
        }
    }

    public void SetBoxPanelInputBlocked(bool blocked)
    {
        IsLocalBoxPanelOpen = blocked;
        if (_camera != null)
            _camera.SetUIInputBlocked(blocked);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_RequestWallPlacement(Vector3 position, int requestId)
    {
        if (IsWallCasting || IsBoxPanelOpen || _player is not Police police || !police.CanStartWallPlacement(position))
        {
            RPC_WallPlacementResult(requestId, false);
            return;
        }

        WallCastPosition = position;
        WallCastRequestId = requestId;
        WallCastStartTick = Runner.Tick;
        WallCastTimer = TickTimer.CreateFromSeconds(Runner, WallCastDuration);
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_CancelWallPlacement(int requestId)
    {
        if (IsWallCasting && requestId == WallCastRequestId)
        {
            WallCastTimer = default;
        }
    }

    [Rpc(RpcSources.StateAuthority, RpcTargets.InputAuthority)]
    private void RPC_WallPlacementResult(int requestId, bool placed)
    {
        if (_player is Police police)
            police.OnWallPlacementResult(requestId, placed);
    }

    public override void FixedUpdateNetwork()
    {
        if (Object.HasStateAuthority && _selectedCharacterRole != Role)
        {
            SelectCharacter();
            AbilityDurationTimer = default;
            AbilityCooldownTimer = default;
            WallCastTimer = default;
            OpenedBox = null;
            CancelCrafting();
        }

        AttachRole();

        if (!Object.HasStateAuthority || _player == null)
        {
            return;
        }

        if (OpenedBox != null &&
            (!OpenedBox.TryGetComponent(out InteractableBox openedBox) || !openedBox.CanInteract(this)))
        {
            OpenedBox = null;
        }

        if (IsWallCasting && WallCastTimer.Expired(Runner))
        {
            WallCastTimer = default;
            bool placed = _player is Police police && police.TryPlaceWall(WallCastPosition);
            RPC_WallPlacementResult(WallCastRequestId, placed);
        }

        bool hasInput = GetInput(out NetworkInputData input);
        bool interactPressed = hasInput && input.Buttons.WasPressed(PreviousButtons, InputButton.Interact);
        bool abilityPressed = hasInput && input.Buttons.WasPressed(PreviousButtons, InputButton.Ability);

        if (hasInput)
            PreviousButtons = input.Buttons;

        UpdateCrafting(hasInput, input, abilityPressed);

        if (!hasInput || IsWallCasting || IsBoxPanelOpen || input.IsUIBlocked)
        {
            return;
        }

        if (interactPressed && !IsCrafting)
        {
            if (_player is not Thief thief || !thief.TryInteractWithObject(Runner, input.InteractionTarget))
                _player.Interact(Runner);
        }

        // F와 E를 같은 틱에 눌러도, 상자가 열렸다면 능력을 실행하지 않는다.
        if (abilityPressed && !IsBoxPanelOpen)
        {
            _player.UseAbility(Runner);
        }

        // 처음 F를 누른 틱부터 이동 입력이 있다면 즉시 취소한다.
        if (IsCrafting && input.Direction.sqrMagnitude > .0001f)
            CancelCrafting();
    }

    public override void Spawned()
    {
        if (Object.HasStateAuthority)
        {
            CancelCrafting();
            CraftedSnackCount = 0;
            InventoryCount = 0;
            for (int index = 0; index < InventoryCapacity; index++)
                InventoryItems.Set(index, 0);
            SelectCharacter();
        }

        ShowCharacter(CharacterIndex);
        AttachRole();

        // 카메라는 각 컴퓨터에서 자신이 조종하는 플레이어만 따라간다.
        if (Object.HasInputAuthority)
        {
            Camera mainCamera = Camera.main;
            if (mainCamera != null && mainCamera.TryGetComponent(out _camera))
            {
                _camera.SetTarget(transform);
            }
            else
            {
                Debug.LogWarning("Main Camera에 ThirdPersonCamera를 연결해주세요.", this);
            }
        }
    }

    public override void Render()
    {
        AttachRole();
        if (Object.HasInputAuthority)
        {
            BindInventoryUI();
            BindCraftingUI();
            UpdateBoxPanel();
        }

        // 역할과 외형 인덱스가 같은 네트워크 틱에서 갱신된 뒤 표시한다.
        if (Object.HasStateAuthority && _selectedCharacterRole != Role)
            return;

        if (Role != _displayedRole || CharacterIndex != _displayedIndex)
        {
            ShowCharacter(CharacterIndex);
            return;
        }

        if (_visualRoot == null)
            return;

        float deltaTime = Time.deltaTime;
        _visualRotation = Quaternion.RotateTowards(_visualRotation, transform.rotation, _turnSpeed * deltaTime);
        _visualRoot.rotation = _visualRotation;

        bool isRunning = _movement.IsRunning;
        if (isRunning && _runBlend == 0f)
        {
            SetRunTime();
        }

        _runBlend = Mathf.MoveTowards(_runBlend, isRunning ? 1f : 0f, deltaTime / _motionBlendDuration);
        _crouchBlend = Mathf.MoveTowards(_crouchBlend, _movement.IsCrouching ? 1f : 0f, deltaTime / .23f);
        bool isWorking = IsWallCasting || IsCrafting;
        _wallWorkBlend = Mathf.MoveTowards(_wallWorkBlend, isWorking ? 1f : 0f, deltaTime / .10f);

        if (isWorking)
        {
            int startTick = IsCrafting ? CraftingStartTick : WallCastStartTick;
            float duration = IsCrafting ? CraftingDuration : WallCastDuration;
            float age = Mathf.Max(0, (int)Runner.Tick - startTick) * Runner.DeltaTime;
            float cycleTime = age < duration ? Mathf.Repeat(age, WallWorkCycleDuration) : WallWorkCycleDuration;
            _wallWorkPlayable.SetTime(cycleTime);
        }

        UpdateMotionWeights();
        _animationGraph.Evaluate(deltaTime);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (_inventoryUI != null)
            _inventoryUI.Unbind(this);
        _inventoryUI = null;
        if (_craftingUI != null)
            _craftingUI.Unbind(this);
        _craftingUI = null;
        if (_boxPanel != null)
            _boxPanel.HideFor(this);
        IsLocalBoxPanelOpen = false;
        _presentedBox = null;

        if (_camera != null)
        {
            _camera.ClearTarget(transform);
            _camera = null;
        }

        ClearCharacter();
    }

    private void BindInventoryUI()
    {
        if (_inventoryUI != null)
            return;

        foreach (InventoryUI inventory in FindObjectsByType<InventoryUI>(FindObjectsSortMode.None))
        {
            if (inventory.gameObject.scene.GetPhysicsScene() != Runner.GetPhysicsScene())
                continue;
            _inventoryUI = inventory;
            inventory.Bind(this);
            break;
        }
    }

    private void BindCraftingUI()
    {
        if (_craftingUI != null || Role != PlayerRole.Thief)
            return;

        foreach (CraftingProgressUI progress in FindObjectsByType<CraftingProgressUI>(FindObjectsSortMode.None))
        {
            if (progress.gameObject.scene.GetPhysicsScene() == Runner.GetPhysicsScene())
            {
                _craftingUI = progress;
                break;
            }
        }
        if (_craftingUI == null && _craftingProgressPrefab != null)
        {
            _craftingUI = Instantiate(_craftingProgressPrefab);
            Runner.MoveToRunnerScene(_craftingUI.gameObject);
            if (Runner.Config.PeerMode == NetworkProjectConfig.PeerModes.Multiple)
                Runner.AddVisibilityNodes(_craftingUI.gameObject);
        }
        if (_craftingUI != null)
            _craftingUI.Bind(this);
    }

    private void UpdateBoxPanel()
    {
        NetworkObject openedBox = OpenedBox;
        if (openedBox == null || !openedBox.IsValid)
        {
            _presentedBox = null;
            if (_boxPanel != null)
                _boxPanel.HideFor(this);
            return;
        }

        if (openedBox == _presentedBox)
            return;
        _presentedBox = openedBox;

        if (!openedBox.TryGetComponent(out InteractableBox box))
        {
            RPC_CloseBox();
            return;
        }

        if (_boxPanel == null)
        {
            foreach (BoxPanelUI panel in FindObjectsByType<BoxPanelUI>(FindObjectsSortMode.None))
            {
                if (panel.gameObject.scene.GetPhysicsScene() == Runner.GetPhysicsScene())
                {
                    _boxPanel = panel;
                    break;
                }
            }

            if (_boxPanel == null && _boxPanelPrefab != null)
            {
                _boxPanel = Instantiate(_boxPanelPrefab);
                Runner.MoveToRunnerScene(_boxPanel.gameObject);
                if (Runner.Config.PeerMode == NetworkProjectConfig.PeerModes.Multiple)
                    Runner.AddVisibilityNodes(_boxPanel.gameObject);
            }
        }

        if (_boxPanel == null)
        {
            Debug.LogError("BoxPanelUI 프리팹을 Player에 연결해주세요.", this);
            RPC_CloseBox();
            return;
        }

        _boxPanel.Show(this, box);
    }

    private Character[] GetCharacters()
    {
        return Role switch
        {
            PlayerRole.Thief => _thiefCharacters ?? System.Array.Empty<Character>(),
            PlayerRole.Police => _policeCharacters ?? System.Array.Empty<Character>(),
            _ => System.Array.Empty<Character>()
        };
    }

    private void SelectCharacter()
    {
        _selectedCharacterRole = Role;
        Character[] characters = GetCharacters();
        int[] useCounts = new int[characters.Length];

        foreach (PlayerRef player in Runner.ActivePlayers)
        {
            if (Runner.TryGetPlayerObject(player, out NetworkObject playerObject) &&
                playerObject != Object &&
                playerObject.TryGetComponent(out NetworkPlayer character) &&
                character.Role == Role &&
                character.CharacterIndex >= 0 && character.CharacterIndex < useCounts.Length)
            {
                useCounts[character.CharacterIndex]++;
            }
        }

        int selectedIndex = -1;
        for (int index = 0; index < characters.Length; index++)
        {
            if (characters[index].Model == null || characters[index].RunClip == null ||
                characters[index].IdleClip == null)
                continue;

            // 같은 역할 안에서 덜 사용한 외형을 고른다. 모두 사용 중이면 역할 전용 외형을 재사용한다.
            if (selectedIndex < 0 || useCounts[index] < useCounts[selectedIndex])
                selectedIndex = index;
        }

        CharacterIndex = selectedIndex;
    }

    private void ShowCharacter(int index)
    {
        ClearCharacter();
        _displayedIndex = index;
        _displayedRole = Role;

        Character[] characters = GetCharacters();
        if (index < 0 || index >= characters.Length || characters[index].Model == null ||
            characters[index].RunClip == null || characters[index].IdleClip == null)
        {
            Debug.LogError($"No character configured for {Role} at index {index}.", this);
            return;
        }

        Character character = characters[index];
        _visualRotation = transform.rotation;
        _visualRoot = new GameObject("Character Visual").transform;
        _visualRoot.SetParent(transform, false);

        GameObject model = Instantiate(character.Model, _visualRoot, false);
        model.name = character.Model.name;
        model.transform.localPosition = Vector3.Scale(character.Offset, _modelScale) + Vector3.up * _visualGroundOffset;
        model.transform.localScale = _modelScale;

        if (!model.TryGetComponent(out Animator animator))
        {
            animator = model.AddComponent<Animator>();
        }

        animator.applyRootMotion = false;
        _animationGraph = PlayableGraph.Create("Player Locomotion");
        _animationGraph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
        _motionMixer = AnimationMixerPlayable.Create(_animationGraph, 5);

        AnimationClipPlayable idlePlayable = AnimationClipPlayable.Create(_animationGraph, character.IdleClip);
        _motionMixer.ConnectInput(0, idlePlayable, 0);

        AnimationClip[] extraClips = Resources.LoadAll<AnimationClip>("WallMotions/" + character.Model.name);
        AnimationClip approvedRun = Resources.Load<AnimationClip>("ApprovedRuns/" + character.Model.name);
        if (approvedRun != null)
        {
            _runPlayable = AnimationClipPlayable.Create(_animationGraph, approvedRun);
            _motionMixer.ConnectInput(1, _runPlayable, 0);
        }
        else
        {
            _runPlayable = ConnectClip(1, extraClips, "GroundedRun", character.RunClip);
        }

        ConnectClip(2, extraClips, "CrouchIdle", character.IdleClip);
        _crouchWalkPlayable = ConnectClip(3, extraClips, "CrouchWalk", character.RunClip);
        _wallWorkPlayable = ConnectClip(4, extraClips, "WallWork", character.IdleClip);
        _wallWorkPlayable.SetSpeed(0);

        AnimationPlayableOutput output = AnimationPlayableOutput.Create(_animationGraph, "Locomotion", animator);
        output.SetSourcePlayable(_motionMixer);

        idlePlayable.SetTime((int)Runner.Tick * Runner.DeltaTime + index * 0.27f);
        SetRunTime();
        _runBlend = _movement.IsRunning ? 1f : 0f;
        _crouchBlend = _movement.IsCrouching ? 1f : 0f;
        _wallWorkBlend = 0f;
        UpdateMotionWeights();
        _animationGraph.Play();

        if (Runner.Config.PeerMode == NetworkProjectConfig.PeerModes.Multiple)
        {
            Runner.AddVisibilityNodes(model);
        }

        _animationGraph.Evaluate();
    }

    private void SetRunTime()
    {
        int elapsedTicks = (int)Runner.Tick - _movement.RunStartTick;
        float elapsed = Mathf.Max(0, elapsedTicks) * Runner.DeltaTime;
        _runPlayable.SetTime(elapsed);
        _crouchWalkPlayable.SetTime(elapsed);
    }

    private AnimationClipPlayable ConnectClip(int index, AnimationClip[] clips, string name, AnimationClip fallback)
    {
        AnimationClip clip = System.Array.Find(clips, item => item.name == name);

        if (clip == null)
        {
            Debug.LogWarning($"Animation clip {name} is missing for {GetCharacters()[_displayedIndex].Model.name}.", this);
            clip = fallback;
        }

        AnimationClipPlayable playable = AnimationClipPlayable.Create(_animationGraph, clip);
        _motionMixer.ConnectInput(index, playable, 0);
        return playable;
    }

    private void UpdateMotionWeights()
    {
        float runWeight = Mathf.SmoothStep(0f, 1f, _runBlend);
        float crouchWeight = Mathf.SmoothStep(0f, 1f, _crouchBlend);
        float workWeight = Mathf.SmoothStep(0f, 1f, _wallWorkBlend);
        float standing = (1f - crouchWeight) * (1f - workWeight);
        float crouching = crouchWeight * (1f - workWeight);

        _motionMixer.SetInputWeight(0, standing * (1f - runWeight));
        _motionMixer.SetInputWeight(1, standing * runWeight);
        _motionMixer.SetInputWeight(2, crouching * (1f - runWeight));
        _motionMixer.SetInputWeight(3, crouching * runWeight);
        _motionMixer.SetInputWeight(4, workWeight);
    }

    private void ClearCharacter()
    {
        DestroyAnimationGraph();

        if (_visualRoot != null)
        {
            _visualRoot.gameObject.SetActive(false);
            Destroy(_visualRoot.gameObject);
        }

        _visualRoot = null;
        _displayedIndex = -1;
        _displayedRole = PlayerRole.None;
    }

    private void OnDestroy()
    {
        if (_inventoryUI != null)
            _inventoryUI.Unbind(this);
        if (_craftingUI != null)
            _craftingUI.Unbind(this);
        if (_boxPanel != null)
            _boxPanel.HideFor(this);
        if (_camera != null)
            _camera.ClearTarget(transform);
        DestroyAnimationGraph();
    }

    private void DestroyAnimationGraph()
    {
        if (_animationGraph.IsValid())
        {
            _animationGraph.Destroy();
        }
    }

    /// <summary>
    /// 역할에 맞는 스크립트 Prefab에 부여
    /// </summary>
    private void AttachRole()
    {
        if (_attachedRole == Role)
            return;

        if (_player != null)
        {
            _player.enabled = false;
            Destroy(_player);
            _player = null;
        }

        _attachedRole = Role;
        switch (Role)
        {
            case PlayerRole.Thief:
                _player = gameObject.AddComponent<Thief>();
                break;
            case PlayerRole.Police:
                _player = gameObject.AddComponent<Police>();
                break;
        }

        // AddComponent에서 Awake가 실행되어 역할별 스탯이 설정된 뒤 이동에 연결한다.
        _movement.Initialize(_player);
    }
}
