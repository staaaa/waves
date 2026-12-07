using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace OceanFFT
{
    /// <summary>
    /// Lightweight free-fly / orbital-style camera controller powered exclusively by UnityEngine.InputSystem.
    /// Locks camera rotation and scroll zoom while interacting with UI elements.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class OceanCameraController : MonoBehaviour
    {
        [Header("Movement")]
        [SerializeField] private float moveSpeed = 35f;
        [SerializeField] private float sprintMultiplier = 2.5f;
        [SerializeField] private float lookSensitivity = 0.18f;
        [SerializeField] private float zoomSpeed = 0.08f;

        [Header("Reset Pose")]
        [SerializeField] private Vector3 defaultPosition = new Vector3(0f, 34f, -95f);
        [SerializeField] private Vector3 defaultEulerAngles = new Vector3(18f, 0f, 0f);

        private float _yaw;
        private float _pitch;
        private bool _isRotating;

        private void Awake()
        {
            SyncAnglesFromTransform();
        }

        private void OnEnable()
        {
            SyncAnglesFromTransform();
        }

        public void ResetCameraPose()
        {
            transform.position = defaultPosition;
            transform.eulerAngles = defaultEulerAngles;
            SyncAnglesFromTransform();
        }

        private void SyncAnglesFromTransform()
        {
            Vector3 euler = transform.eulerAngles;
            _yaw = euler.y;
            _pitch = euler.x > 180f ? euler.x - 360f : euler.x;
        }

        private void Update()
        {
            Mouse mouse = Mouse.current;
            Keyboard keyboard = Keyboard.current;

            bool pointerOverUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            if (mouse != null)
            {
                if (mouse.rightButton.wasPressedThisFrame && !pointerOverUI)
                    _isRotating = true;

                if (mouse.rightButton.wasReleasedThisFrame || !mouse.rightButton.isPressed)
                    _isRotating = false;

                if (_isRotating)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    _yaw += delta.x * lookSensitivity;
                    _pitch = Mathf.Clamp(_pitch - delta.y * lookSensitivity, -85f, 85f);
                    transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
                }

                if (!pointerOverUI)
                {
                    float scrollY = mouse.scroll.ReadValue().y;
                    if (Mathf.Abs(scrollY) > 0.01f)
                    {
                        transform.position += transform.forward * (scrollY * zoomSpeed);
                    }
                }
            }

            if (keyboard != null && !OceanShowcaseUI.TextInputFocused)
            {
                if (keyboard.rKey.wasPressedThisFrame)
                {
                    ResetCameraPose();
                    return;
                }

                Vector3 move = Vector3.zero;
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) move += transform.forward;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) move -= transform.forward;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) move += transform.right;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) move -= transform.right;
                if (keyboard.eKey.isPressed || keyboard.spaceKey.isPressed) move += Vector3.up;
                if (keyboard.qKey.isPressed || keyboard.cKey.isPressed) move -= Vector3.up;

                if (move.sqrMagnitude > 0.0001f)
                {
                    float speed = moveSpeed;
                    if (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed)
                        speed *= sprintMultiplier;

                    transform.position += move.normalized * (speed * Time.unscaledDeltaTime);
                }
            }
        }
    }
}
