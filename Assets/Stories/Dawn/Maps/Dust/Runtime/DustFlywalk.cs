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

		private float pitch;

		private float verticalSpeed;

		private bool flying;

		private void Awake()
		{
			body = GetComponent<CharacterController>();
			startPosition = base.transform.position;
			startRotation = base.transform.rotation;
			flying = startFlying;
		}

		private void Start()
		{
			Capture(capture: true);
		}

		private void OnDisable()
		{
			Capture(capture: false);
		}

		private void OnApplicationFocus(bool focused)
		{
			if (!focused)
			{
				Capture(capture: false);
			}
		}

		private static void Capture(bool capture)
		{
			Cursor.lockState = (capture ? CursorLockMode.Locked : CursorLockMode.None);
			Cursor.visible = !capture;
		}

		private void Update()
		{
			if (Input.GetKeyDown(KeyCode.Escape))
			{
				Capture(capture: false);
				return;
			}
			if (Cursor.lockState != CursorLockMode.Locked)
			{
				if (Input.GetMouseButtonDown(0))
				{
					Capture(capture: true);
				}
				return;
			}
			if (Input.GetKeyDown(KeyCode.R))
			{
				ResetView();
				return;
			}
			if (Input.GetKeyDown(KeyCode.F))
			{
				flying = !flying;
				verticalSpeed = 0f;
			}
			base.transform.Rotate(0f, Input.GetAxisRaw("Mouse X") * 2f, 0f);
			pitch = Mathf.Clamp(pitch - Input.GetAxisRaw("Mouse Y") * 2f, -89f, 89f);
			view.localRotation = Quaternion.Euler(pitch, 0f, 0f);
			float num = (Input.GetKey(KeyCode.D) ? 1 : 0) - (Input.GetKey(KeyCode.A) ? 1 : 0);
			float num2 = (Input.GetKey(KeyCode.W) ? 1 : 0) - (Input.GetKey(KeyCode.S) ? 1 : 0);
			float num3 = (Input.GetKey(KeyCode.LeftShift) ? 8f : 4.5f);
			float deltaTime = Time.deltaTime;
			if (flying)
			{
				float num4 = (Input.GetKey(KeyCode.Space) ? 1 : 0) - (Input.GetKey(KeyCode.LeftControl) ? 1 : 0);
				body.Move(Vector3.ClampMagnitude(view.forward * num2 + base.transform.right * num + Vector3.up * num4, 1f) * num3 * deltaTime);
				return;
			}
			if (body.isGrounded && verticalSpeed <= 0f)
			{
				verticalSpeed = (Input.GetKeyDown(KeyCode.Space) ? 4.8f : (-2f));
			}
			verticalSpeed -= 18f * deltaTime;
			Vector3 vector = Vector3.ClampMagnitude(base.transform.forward * num2 + base.transform.right * num, 1f) * num3;
			if ((body.Move((vector + Vector3.up * verticalSpeed) * deltaTime) & CollisionFlags.Above) != 0 && verticalSpeed > 0f)
			{
				verticalSpeed = 0f;
			}
			if (base.transform.position.y < startPosition.y - 150f)
			{
				ResetView();
			}
		}

		private void ResetView()
		{
			body.enabled = false;
			base.transform.SetPositionAndRotation(startPosition, startRotation);
			body.enabled = true;
			verticalSpeed = (pitch = 0f);
			view.localRotation = Quaternion.identity;
			flying = startFlying;
		}

		private void OnGUI()
		{
			GUI.Label(new Rect(12f, 10f, 730f, 28f), (flying ? "FLY" : "WALK") + " | WASD / Mouse | Space jump/up | Ctrl down | Shift fast | F fly | R reset | Esc unlock");
			if (Cursor.lockState != CursorLockMode.Locked)
			{
				GUI.Label(new Rect(12f, 34f, 400f, 25f), "Click to capture mouse");
			}
		}
	}
}
