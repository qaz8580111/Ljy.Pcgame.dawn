using System;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class BulletHolePool : MonoBehaviour
	{
		private const int Capacity = 64;

		private const float CharacterHoleLifetime = 3f;

		private static BulletHolePool _instance;

		private GameObject[] _slots;

		private bool[] _active;

		private float[] _expireTime;

		private int _cursor;

		private Material _material;

		private int _hiddenLayer;

		private static BulletHolePool Instance
		{
			get
			{
				if (_instance == null)
				{
					GameObject gameObject = new GameObject("[BulletHolePool]");
					BulletHolePool bulletHolePool = gameObject.AddComponent<BulletHolePool>();
					if (!bulletHolePool.Init())
					{
						UnityEngine.Object.Destroy(gameObject);
						return null;
					}
					_instance = bulletHolePool;
				}
				return _instance;
			}
		}

		public static void Prewarm()
		{
			_ = Instance;
		}

		private bool Init()
		{
			_slots = new GameObject[64];
			_active = new bool[64];
			_expireTime = new float[64];
			_cursor = 0;
			Shader shader = Shader.Find("Unlit/Transparent");
			if (shader == null)
			{
				shader = Shader.Find("Unlit/Color");
			}
			if (shader == null)
			{
				shader = Shader.Find("Sprites/Default");
			}
			if (shader == null)
			{
				shader = Shader.Find("Standard");
			}
			if (shader == null)
			{
				Debug.LogWarning("[BulletHolePool] 找不到可用 shader，弹痕本次禁用（不影响射击）");
				return false;
			}
			_material = new Material(shader)
			{
				mainTexture = BuildHoleTexture()
			};
			_hiddenLayer = LayerMask.NameToLayer("MinimapHidden");
			for (int i = 0; i < 64; i++)
			{
				GameObject gameObject = GameObject.CreatePrimitive(PrimitiveType.Quad);
				gameObject.name = $"BulletHole_{i}";
				UnityEngine.Object.Destroy(gameObject.GetComponent<Collider>());
				gameObject.GetComponent<MeshRenderer>().sharedMaterial = _material;
				if (_hiddenLayer >= 0)
				{
					gameObject.layer = _hiddenLayer;
				}
				gameObject.SetActive(value: false);
				_slots[i] = gameObject;
			}
			return true;
		}

		public static void Spawn(Vector3 point, Vector3 normal, bool onCharacter)
		{
			BulletHolePool instance = Instance;
			if (instance == null || instance._slots == null || instance._active == null)
			{
				return;
			}
			int num = -1;
			for (int i = 0; i < 64; i++)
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
				instance._cursor = (instance._cursor + 1) % 64;
			}
			GameObject obj = instance._slots[num];
			obj.transform.position = point + normal * 0.015f;
			obj.transform.rotation = Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
			float num2 = UnityEngine.Random.Range(0.12f, 0.18f);
			obj.transform.localScale = new Vector3(num2, num2, num2);
			obj.SetActive(value: true);
			instance._active[num] = true;
			instance._expireTime[num] = (onCharacter ? (Time.time + 3f) : 0f);
		}

		private void Update()
		{
			if (_active == null || _slots == null)
			{
				return;
			}
			for (int i = 0; i < 64; i++)
			{
				if (_active[i] && _expireTime[i] > 0f && Time.time >= _expireTime[i])
				{
					_slots[i].SetActive(value: false);
					_active[i] = false;
					_expireTime[i] = 0f;
				}
			}
		}

		private static Texture2D BuildHoleTexture()
		{
			Texture2D texture2D = new Texture2D(128, 128, TextureFormat.RGBA32, mipChain: false);
			Color32[] array = new Color32[16384];
			Vector2 b = new Vector2(63.5f, 63.5f);
			float num = 57.6f;
			int num2 = UnityEngine.Random.Range(6, 11);
			float[] array2 = new float[num2];
			for (int i = 0; i < num2; i++)
			{
				array2[i] = UnityEngine.Random.value * MathF.PI * 2f;
			}
			for (int j = 0; j < 128; j++)
			{
				for (int k = 0; k < 128; k++)
				{
					float num3 = Vector2.Distance(new Vector2(k, j), b);
					float num4 = Mathf.Atan2((float)j - b.y, (float)k - b.x);
					float num5 = Mathf.Pow(Mathf.Clamp01(1f - num3 / num), 1.6f);
					if (num3 < num * 1.15f)
					{
						for (int l = 0; l < num2; l++)
						{
							if (Mathf.Abs(Mathf.DeltaAngle(num4 * 57.29578f, array2[l] * 57.29578f)) * (MathF.PI / 180f) < 0.05f && num3 > num * 0.25f)
							{
								float num6 = Mathf.Clamp01(1f - num3 / (num * 1.15f)) * 0.8f;
								if (num6 > num5)
								{
									num5 = num6;
								}
							}
						}
					}
					float num7 = Mathf.PerlinNoise((float)k * 0.35f, (float)j * 0.35f);
					num5 *= Mathf.Lerp(0.75f, 1f, num7);
					if (num5 < 0.03f)
					{
						num5 = 0f;
					}
					byte b2 = (byte)Mathf.Clamp(25f + (1f - num5) * 45f + num7 * 15f, 0f, 255f);
					array[j * 128 + k] = new Color32(b2, b2, (byte)Mathf.Max(0, b2 - 4), (byte)(num5 * 235f));
				}
			}
			texture2D.SetPixels32(array);
			texture2D.Apply();
			texture2D.name = "BulletHoleTex";
			return texture2D;
		}
	}
}
