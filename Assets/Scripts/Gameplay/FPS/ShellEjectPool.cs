using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class ShellEjectPool : MonoBehaviour
	{
		private const int Capacity = 20;

		private const float Lifetime = 1.4f;

		private const float FadeSeconds = 0.3f;

		private const float Gravity = 12f;

		private const float ShellHalfHeight = 0.011f;

		private static ShellEjectPool _instance;

		private GameObject[] _slots;

		private bool[] _active;

		private float[] _expireTime;

		private Vector3[] _velocities;

		private Vector3[] _spinAxes;

		private float[] _spinSpeeds;

		private int _cursor;

		private Material _material;

		private int _hiddenLayer;

		private static ShellEjectPool Instance
		{
			get
			{
				if (_instance == null)
				{
					_instance = new GameObject("[ShellEjectPool]").AddComponent<ShellEjectPool>();
					_instance.Init();
				}
				return _instance;
			}
		}

		private void Init()
		{
			_slots = new GameObject[20];
			_active = new bool[20];
			_expireTime = new float[20];
			_velocities = new Vector3[20];
			_spinAxes = new Vector3[20];
			_spinSpeeds = new float[20];
			_cursor = 0;
			Shader shader = Shader.Find("Standard");
			if (shader == null)
			{
				shader = Shader.Find("Unlit/Color");
			}
			_material = new Material(shader)
			{
				color = new Color(0.72f, 0.55f, 0.18f)
			};
			if (_material.HasProperty("_Metallic"))
			{
				_material.SetFloat("_Metallic", 0.8f);
			}
			if (_material.HasProperty("_Glossiness"))
			{
				_material.SetFloat("_Glossiness", 0.6f);
			}
			_hiddenLayer = LayerMask.NameToLayer("MinimapHidden");
			for (int i = 0; i < 20; i++)
			{
				GameObject gameObject = GameObject.CreatePrimitive(PrimitiveType.Cube);
				gameObject.name = $"Shell_{i}";
				Object.Destroy(gameObject.GetComponent<Collider>());
				gameObject.GetComponent<MeshRenderer>().sharedMaterial = _material;
				if (_hiddenLayer >= 0)
				{
					gameObject.layer = _hiddenLayer;
				}
				gameObject.transform.localScale = new Vector3(0.022f, 0.022f, 0.055f);
				gameObject.SetActive(value: false);
				_slots[i] = gameObject;
			}
		}

		public static void Spawn(Vector3 portPos, Transform cameraTransform)
		{
			ShellEjectPool instance = Instance;
			int num = -1;
			for (int i = 0; i < 20; i++)
			{
				if (!instance._active[i])
				{
					num = i;
					break;
				}
			}
			if (num < 0)
			{
				num = instance._cursor;
				instance._cursor = (instance._cursor + 1) % 20;
			}
			GameObject obj = instance._slots[num];
			obj.transform.position = portPos;
			obj.transform.localScale = new Vector3(0.022f, 0.022f, 0.055f);
			obj.SetActive(value: true);
			Vector3 right = cameraTransform.right;
			Vector3 up = cameraTransform.up;
			Vector3 forward = cameraTransform.forward;
			instance._velocities[num] = right * Random.Range(0.7f, 1.3f) + up * Random.Range(0.85f, 1.3f) + forward * Random.Range(-0.12f, 0.18f);
			instance._spinAxes[num] = Random.onUnitSphere;
			instance._spinSpeeds[num] = Random.Range(200f, 420f);
			instance._active[num] = true;
			instance._expireTime[num] = Time.time + 1.4f;
		}

		private void Update()
		{
			float deltaTime = Time.deltaTime;
			for (int i = 0; i < 20; i++)
			{
				if (!_active[i])
				{
					continue;
				}
				float num = _expireTime[i] - Time.time;
				if (num <= 0f)
				{
					_slots[i].SetActive(value: false);
					_active[i] = false;
					continue;
				}
				if (num < 0.3f)
				{
					float num2 = Mathf.Lerp(0.001f, 0.022f, num / 0.3f);
					Vector3 localScale = _slots[i].transform.localScale;
					_slots[i].transform.localScale = new Vector3(num2, num2, localScale.z * Mathf.Clamp01(num / 0.3f));
				}
				Transform transform = _slots[i].transform;
				Vector3 vector = _velocities[i];
				vector.y -= 12f * deltaTime;
				transform.position += vector * deltaTime;
				transform.rotation = Quaternion.AngleAxis(_spinSpeeds[i] * deltaTime, _spinAxes[i]) * transform.rotation;
				if (vector.y < 0f && Physics.Raycast(transform.position, Vector3.down, out var hitInfo, 0.041f))
				{
					transform.position = hitInfo.point + Vector3.up * 0.011f;
					vector.y = (0f - vector.y) * 0.35f;
					vector.x *= 0.6f;
					vector.z *= 0.6f;
					_spinSpeeds[i] *= 0.5f;
					if (Mathf.Abs(vector.y) < 0.4f)
					{
						vector.y = 0f;
					}
				}
				_velocities[i] = vector;
			}
		}
	}
}
