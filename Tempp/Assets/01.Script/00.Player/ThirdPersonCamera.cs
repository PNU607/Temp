using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// 플레이어를 일정한 높이와 거리에서 따라가며, 마우스로 좌우 회전하는 카메라.
/// GameScene의 Main Camera에 붙여서 사용한다.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Camera))]
public class ThirdPersonCamera : MonoBehaviour
{
    [Header("Follow")]
    [SerializeField] private Transform _target;
    [Tooltip("플레이어와 카메라 사이의 수평 거리")]
    [SerializeField, Min(0.1f)] private float _distance = 5f;
    [Tooltip("플레이어 위치를 기준으로 한 카메라 높이")]
    [SerializeField, Min(0f)] private float _height = 3f;
    [Tooltip("플레이어 위치에서 얼마나 위를 바라볼지 설정")]
    [SerializeField, Min(0f)] private float _lookAtHeight = 1.2f;

    [Header("Mouse")]
    [Tooltip("마우스가 1픽셀 이동할 때 회전할 각도")]
    [SerializeField, Min(0.01f)] private float _mouseSensitivity = 0.15f;

    // 플레이어의 회전과 별개로, 카메라의 좌우 각도만 저장한다.
    private float _yaw;
    private bool _uiInputBlocked;
    private int _uiInputChangedFrame = -1;

    /// <summary>
    /// NetworkPlayer가 자신이 조종하는 플레이어를 카메라에 연결한다.
    /// </summary>
    public void SetTarget(Transform target)
    {
        _target = target;
        _yaw = target.eulerAngles.y;
        UpdateCameraPosition();
        SetUIInputBlocked(false);
    }

    public void ClearTarget(Transform target)
    {
        if (_target != target)
            return;

        _target = null;
        _uiInputBlocked = false;
        SetCursorLocked(false);
    }

    public void SetUIInputBlocked(bool blocked)
    {
        _uiInputBlocked = blocked;
        _uiInputChangedFrame = Time.frameCount;
        SetCursorLocked(!blocked && _target != null && Application.isFocused);
    }

    private void Update()
    {
        if (_target == null || !Application.isFocused)
            return;

        if (_uiInputBlocked)
        {
            SetCursorLocked(false);
            return;
        }

        // 닫기 클릭이나 Escape가 같은 프레임에 카메라 입력으로 재사용되지 않게 한다.
        if (_uiInputChangedFrame == Time.frameCount)
            return;

        Keyboard keyboard = Keyboard.current;

        // UI 버튼을 누르거나 에디터를 조작할 수 있도록 마우스를 풀어준다.
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame)
        {
            SetCursorLocked(false);
            return;
        }

        Mouse mouse = Mouse.current;
        if (mouse == null)
            return;

        if (Cursor.lockState != CursorLockMode.Locked)
        {
            bool isOverUI = EventSystem.current != null &&
                            EventSystem.current.IsPointerOverGameObject();

            // UI 바깥의 게임 화면을 클릭하면 카메라 조작을 다시 시작한다.
            if (mouse.leftButton.wasPressedThisFrame && !isOverUI)
                SetCursorLocked(true);

            return;
        }

        // X(좌우) 입력만 사용한다. 이동량이므로 Time.deltaTime은 곱하지 않는다.
        float mouseX = mouse.delta.ReadValue().x;
        _yaw = Mathf.Repeat(_yaw + mouseX * _mouseSensitivity, 360f);
    }

    private void LateUpdate()
    {
        if (_target == null)
            return;

        // 플레이어 이동이 반영된 뒤에 카메라 위치를 갱신한다.
        UpdateCameraPosition();
    }

    private void UpdateCameraPosition()
    {
        Quaternion horizontalRotation = Quaternion.Euler(0f, _yaw, 0f);
        Vector3 horizontalOffset = horizontalRotation * (Vector3.back * _distance);

        // Y축 회전은 offset의 높이를 바꾸지 않으므로 높이가 일정하게 유지된다.
        Vector3 cameraPosition = _target.position + horizontalOffset + Vector3.up * _height;
        Vector3 lookAtPosition = _target.position + Vector3.up * _lookAtHeight;

        transform.SetPositionAndRotation(cameraPosition,
            Quaternion.LookRotation(lookAtPosition - cameraPosition));
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus && _target != null)
            SetCursorLocked(false);
    }

    private void OnDisable()
    {
        if (_target != null)
            SetCursorLocked(false);
    }

    private static void SetCursorLocked(bool isLocked)
    {
        Cursor.lockState = isLocked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !isLocked;
    }
}
