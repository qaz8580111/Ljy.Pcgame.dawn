using Dawn.Core;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Dawn.InputAdapter
{
	public class InputProvider : MonoBehaviour
	{
		public static InputProvider Instance { get; private set; }

		public InputDeviceType CurrentDevice { get; private set; }

		public bool IsGamepadConnected => Gamepad.current != null;

		public bool IsMouseActive { get; private set; }

		public bool IsKeyboardActive { get; private set; }

		public bool IsGamepadActive { get; private set; }

		private void Awake()
		{
			if (Instance != null && Instance != this)
			{
				Object.Destroy(base.gameObject);
				return;
			}
			Instance = this;
			Object.DontDestroyOnLoad(base.gameObject);
		}

		private void Update()
		{
			IsMouseActive = Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 0.01f;
			IsKeyboardActive = Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame;
			IsGamepadActive = IsGamepadConnected && (Gamepad.current.leftStick.ReadValue().sqrMagnitude > 0.01f || Gamepad.current.rightStick.ReadValue().sqrMagnitude > 0.01f || Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.buttonNorth.wasPressedThisFrame || Gamepad.current.buttonEast.wasPressedThisFrame || Gamepad.current.buttonWest.wasPressedThisFrame || Gamepad.current.dpad.up.wasPressedThisFrame || Gamepad.current.dpad.down.wasPressedThisFrame || Gamepad.current.dpad.left.wasPressedThisFrame || Gamepad.current.dpad.right.wasPressedThisFrame);
			InputDeviceType inputDeviceType;
			if (IsGamepadActive)
			{
				inputDeviceType = InputDeviceType.Gamepad;
			}
			else
			{
				if (!IsMouseActive && !IsKeyboardActive)
				{
					return;
				}
				inputDeviceType = InputDeviceType.MouseKeyboard;
			}
			if (inputDeviceType != CurrentDevice)
			{
				InputDeviceType currentDevice = CurrentDevice;
				CurrentDevice = inputDeviceType;
				OnDeviceChanged(currentDevice, inputDeviceType);
			}
		}

		private void OnDeviceChanged(InputDeviceType from, InputDeviceType to)
		{
			Debug.Log($"[InputProvider] 输入设备: {from} → {to}");
			EventBus.Publish(new OnInputDeviceChangedEvent
			{
				previous = from,
				current = to
			});
		}

		public bool ConfirmPressed()
		{
			return Input.GetButtonDown("Submit");
		}

		public bool CancelPressed()
		{
			return Input.GetButtonDown("Cancel");
		}

		public bool StartPressed()
		{
			return Input.GetKeyDown(KeyCode.Escape);
		}
	}
}
