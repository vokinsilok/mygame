using System;
using UnityEngine;

namespace DevGame.Prototype
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class DiagnosticWalker : MonoBehaviour
    {
        public Camera viewCamera;
        public ChunkSceneStreamer terrainStreamer;
        public float walkSpeed = 5;
        public float fastSpeed = 12;
        public float mouseSensitivity = 2;
        public bool acceptPlayerInput = true;
        private CharacterController controller;
        private float verticalSpeed;
        private float pitch;

        public bool IsGrounded => controller != null && controller.isGrounded;
        public CollisionFlags LastCollisionFlags { get; private set; }
        public int LastHitCount { get; private set; }
        public Vector3 LastHitNormal { get; private set; }
        public Vector3 LastDisplacement { get; private set; }

        private void Awake() => controller = GetComponent<CharacterController>();

        private void Update()
        {
#if !UNITY_SERVER
            if (!acceptPlayerInput || (terrainStreamer != null && !terrainStreamer.IsTargetChunkLoaded)) return;
            if (Input.GetKeyDown(KeyCode.Escape)) ReleaseCursor();
            if (Input.GetMouseButtonDown(0))
            {
                Cursor.lockState = CursorLockMode.Locked;
                Cursor.visible = false;
            }
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                transform.Rotate(0, Input.GetAxis("Mouse X") * mouseSensitivity, 0);
                pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * mouseSensitivity, -85, 85);
                if (viewCamera != null) viewCamera.transform.localRotation = Quaternion.Euler(pitch, 0, 0);
            }
            Vector3 direction = Vector3.ClampMagnitude(new Vector3(Input.GetAxisRaw("Horizontal"), 0, Input.GetAxisRaw("Vertical")), 1);
            float speed = Input.GetKey(KeyCode.LeftShift) ? fastSpeed : walkSpeed;
            if (Time.deltaTime > 0)
                MoveForDiagnostics(transform.TransformDirection(direction) * speed, Mathf.Min(Time.deltaTime, 0.1f));
#endif
        }

        // QA использует тот же CharacterController.Move и коллизии, что и ручное прохождение.
        public CollisionFlags MoveForDiagnostics(Vector3 velocity, float deltaTime)
        {
            if (!float.IsFinite(deltaTime) || deltaTime <= 0 || deltaTime > 0.1f ||
                !float.IsFinite(velocity.x) || !float.IsFinite(velocity.y) || !float.IsFinite(velocity.z))
                throw new ArgumentOutOfRangeException(nameof(deltaTime), "MAP_WALK_INVALID_STEP");
            if (controller == null) controller = GetComponent<CharacterController>();
            if (!controller.enabled || !gameObject.activeInHierarchy)
                throw new InvalidOperationException("MAP_WALK_CONTROLLER_DISABLED");
            if (controller.isGrounded && verticalSpeed < 0) verticalSpeed = -2;
            verticalSpeed = Mathf.Max(verticalSpeed + Physics.gravity.y * deltaTime, -50);
            velocity.y += verticalSpeed;
            LastHitCount = 0;
            LastHitNormal = Vector3.zero;
            Vector3 previous = transform.position;
            LastCollisionFlags = controller.Move(velocity * deltaTime);
            LastDisplacement = transform.position - previous;
            return LastCollisionFlags;
        }

        private void OnControllerColliderHit(ControllerColliderHit hit)
        {
            LastHitCount++;
            LastHitNormal = hit.normal;
        }

        private static void ReleaseCursor()
        {
#if !UNITY_SERVER
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
#endif
        }

        private void OnDisable() => ReleaseCursor();
    }
}
