using Fusion;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

public class NetworkPlayer : NetworkBehaviour
{
    [System.Serializable]
    private struct Character
    {
        public GameObject Model;
        public AnimationClip RunClip;
        public AnimationClip IdleClip;
        public Vector3 Offset;
    }

    [Networked] public PlayerRole Role { get; set; }
    [Networked] private NetworkButtons PreviousButtons { get; set; }
    [Networked] private TickTimer AbilityDurationTimer { get; set; }
    [Networked] private TickTimer AbilityCooldownTimer { get; set; }
    [Networked] private TickTimer WallCastTimer { get; set; }
    [Networked] private int WallCastStartTick { get; set; }
    [Networked] private int WallCastRequestId { get; set; }
    [Networked] private Vector3 WallCastPosition { get; set; }
    [SerializeField] private PlayerMovement _movement;
    [SerializeField] private Character[] _characters;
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
    private ThirdPersonCamera _camera;
    private Player _player;

    public bool IsWallCasting => Object != null && Object.IsValid && WallCastTimer.IsRunning;

    public bool IsAbilityActive => Object != null && Object.IsValid &&
                                   !AbilityDurationTimer.ExpiredOrNotRunning(Runner);

    public bool CanUseAbility => Object != null && Object.IsValid &&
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

        AbilityDurationTimer = TickTimer.CreateFromSeconds(Runner, duration);
        AbilityCooldownTimer = TickTimer.CreateFromSeconds(Runner, duration + cooldown);
        return true;
    }

    [Rpc(RpcSources.InputAuthority, RpcTargets.StateAuthority)]
    public void RPC_RequestWallPlacement(Vector3 position, int requestId)
    {
        if (IsWallCasting || _player is not Police police || !police.CanStartWallPlacement(position))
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
        if (!Object.HasStateAuthority || _player == null)
        {
            return;
        }

        if (IsWallCasting && WallCastTimer.Expired(Runner))
        {
            WallCastTimer = default;
            bool placed = _player is Police police && police.TryPlaceWall(WallCastPosition);
            RPC_WallPlacementResult(WallCastRequestId, placed);
        }

        if (!GetInput(out NetworkInputData input))
        {
            return;
        }
        
        bool interactPressed = input.Buttons.WasPressed(PreviousButtons, InputButton.Interact);
        bool abilityPressed = input.Buttons.WasPressed(PreviousButtons, InputButton.Ability);

        PreviousButtons = input.Buttons;

        if (IsWallCasting)
        {
            return;
        }

        if (interactPressed)
        {
            _player.Interact(Runner);
        }

        if (abilityPressed)
        {
            _player.UseAbility(Runner);
        }
    }

    public override void Spawned()
    {
        if (Object.HasStateAuthority)
        {
            int usedCharacters = 0;
            foreach (PlayerRef player in Runner.ActivePlayers)
            {
                if (Runner.TryGetPlayerObject(player, out NetworkObject playerObject) &&
                    playerObject != Object &&
                    playerObject.TryGetComponent(out NetworkPlayer character))
                {
                    usedCharacters |= 1 << character.CharacterIndex;
                }
            }

            for (int index = 0; index < _characters.Length; index++)
            {
                if ((usedCharacters & (1 << index)) == 0)
                {
                    CharacterIndex = index;
                    break;
                }
            }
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
        if (CharacterIndex != _displayedIndex)
        {
            ShowCharacter(CharacterIndex);
            return;
        }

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
        _wallWorkBlend = Mathf.MoveTowards(_wallWorkBlend, IsWallCasting ? 1f : 0f, deltaTime / .10f);

        if (IsWallCasting)
        {
            float age = Mathf.Max(0, (int)Runner.Tick - WallCastStartTick) * Runner.DeltaTime;
            float cycleTime = age < WallCastDuration ? Mathf.Repeat(age, WallWorkCycleDuration) : WallWorkCycleDuration;
            _wallWorkPlayable.SetTime(cycleTime);
        }

        UpdateMotionWeights();
        _animationGraph.Evaluate(deltaTime);
    }

    public override void Despawned(NetworkRunner runner, bool hasState)
    {
        if (_camera != null)
        {
            _camera.ClearTarget(transform);
            _camera = null;
        }

        ClearCharacter();
    }

    private void ShowCharacter(int index)
    {
        ClearCharacter();
        _displayedIndex = index;

        Character character = _characters[index];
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
        _runPlayable = ConnectClip(1, extraClips, "GroundedRun", character.RunClip);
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
            Debug.LogWarning($"Animation clip {name} is missing for {_characters[_displayedIndex].Model.name}.", this);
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
    }

    private void OnDestroy()
    {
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
        switch (Role)
        {
            case PlayerRole.Thief:
                _player = gameObject.AddComponent<Thief>();
                break;
            case PlayerRole.Police:
                _player = gameObject.AddComponent<Police>();
                break;
            default:
                return;
        }

        // AddComponent에서 Awake가 실행되어 역할별 스탯이 설정된 뒤 이동에 연결한다.
        _movement.Initialize(_player);
    }
}
