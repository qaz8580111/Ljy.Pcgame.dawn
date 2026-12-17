using UnityEngine;

namespace DustPreview
{
    [RequireComponent(typeof(CharacterController))]
    public sealed class DustFlywalk : MonoBehaviour
    {
        public Transform view;
        public bool startFlying;
        private CharacterController body;
        private Vector3 startPosition;
        private Quaternion startRotation;
        private float pitch, verticalSpeed;
        private bool flying;

        private void Awake()
        {
            body = GetComponent<CharacterController>();
            startPosition = transform.position;
            startRotation = transform.rotation;
            flying = startFlying;
        }

        private void Start() => Capture(true);
        private void OnDisable() => Capture(false);
        private void OnApplicationFocus(bool focused) { if (!focused) Capture(false); }

        private static void Capture(bool capture)
        {
            Cursor.lockState = capture ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !capture;
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape)) { Capture(false); return; }
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                if (Input.GetMouseButtonDown(0)) Capture(true);
                return;
            }
            if (Input.GetKeyDown(KeyCode.R)) { ResetView(); return; }
            if (Input.GetKeyDown(KeyCode.F)) { flying = !flying; verticalSpeed = 0; }
            transform.Rotate(0, Input.GetAxisRaw("Mouse X") * 2f, 0);
            pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 2f, -89, 89);
            view.localRotation = Quaternion.Euler(pitch, 0, 0);
            float x = (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0);
            float z = (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0);
            float speed = Input.GetKey(KeyCode.LeftShift) ? 8f : 4.5f;
            float dt = Time.deltaTime;
            if (flying)
            {
                float y = (Input.GetKey(KeyCode.Space) ? 1 : 0) - (Input.GetKey(KeyCode.LeftControl) ? 1 : 0);
                // 飞行也保留碰撞，便于检查 clip 与普通表面。
                body.Move(Vector3.ClampMagnitude(view.forward * z + transform.right * x + Vector3.up * y, 1) * speed * dt);
                return;
            }
            if (body.isGrounded && verticalSpeed <= 0) verticalSpeed = Input.GetKeyDown(KeyCode.Space) ? 4.8f : -2f;
            verticalSpeed -= 18f * dt;
            var movement = Vector3.ClampMagnitude(transform.forward * z + transform.right * x, 1) * speed;
            var hit = body.Move((movement + Vector3.up * verticalSpeed) * dt);
            if ((hit & CollisionFlags.Above) != 0 && verticalSpeed > 0) verticalSpeed = 0;
            if (transform.position.y < startPosition.y - 150f) ResetView();
        }

        private void ResetView()
        {
            body.enabled = false;
            transform.SetPositionAndRotation(startPosition, startRotation);
            body.enabled = true;
            verticalSpeed = pitch = 0;
            view.localRotation = Quaternion.identity;
            flying = startFlying;
        }

        private void OnGUI()
        {
            GUI.Label(new Rect(12, 10, 730, 28), (flying ? "FLY" : "WALK") + " | WASD / Mouse | Space jump/up | Ctrl down | Shift fast | F fly | R reset | Esc unlock");
            if (Cursor.lockState != CursorLockMode.Locked)
                GUI.Label(new Rect(12, 34, 400, 25), "Click to capture mouse");
        }
    }
}
