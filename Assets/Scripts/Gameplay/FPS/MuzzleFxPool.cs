using System;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class MuzzleFxPool : MonoBehaviour
	{
		private const int Capacity = 8;

		private const float LightPeakIntensity = 1.6f;

		private const float LightDecaySpeed = 25f;

		private static MuzzleFxPool _instance;

		private GameObject[] _slots;

		private bool[] _active;

		private float[] _expireTime;

		private int _cursor;

		private Material _material;

		private Light _flashLight;

		private int _hiddenLayer;

		private static MuzzleFxPool Instance
		{
			get
			{
				if (_instance == null)
				{
					GameObject gameObject = new GameObject("[MuzzleFxPool]");
					MuzzleFxPool muzzleFxPool = gameObject.AddComponent<MuzzleFxPool>();
					if (!muzzleFxPool.Init())
					{
						UnityEngine.Object.Destroy(gameObject);
						return null;
					}
					_instance = muzzleFxPool;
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
			_slots = new GameObject[8];
			_active = new bool[8];
			_expireTime = new float[8];
			_cursor = 0;
			Shader shader = Shader.Find("Legacy Shaders/Particles/Additive");
			if (shader == null)
			{
				shader = Shader.Find("Mobile/Particles/Additive");
			}
			if (shader == null)
			{
				shader = Shader.Find("Particles/Additive");
			}
			if (shader == null)
			{
				shader = Shader.Find("Unlit/Transparent");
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
				Debug.LogWarning("[MuzzleFxPool] 找不到可用 shader，枪口火花本次禁用（不影响射击）");
				return false;
			}
			_material = new Material(shader)
			{
				mainTexture = BuildFlashTexture()
			};
			if (_material.HasProperty("_TintColor"))
			{
				_material.SetColor("_TintColor", new Color(1f, 0.92f, 0.72f, 1f));
			}
			else
			{
				_material.color = new Color(1f, 0.92f, 0.72f, 1f);
			}
			_hiddenLayer = LayerMask.NameToLayer("MinimapHidden");
			GameObject gameObject = new GameObject("MuzzleFlashLight");
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			_flashLight = gameObject.AddComponent<Light>();
			_flashLight.type = LightType.Point;
			_flashLight.range = 5f;
			_flashLight.color = new Color(1f, 0.85f, 0.55f);
			_flashLight.shadows = LightShadows.None;
			_flashLight.intensity = 0f;
			gameObject.SetActive(value: true);
			for (int i = 0; i < 8; i++)
			{
				GameObject gameObject2 = GameObject.CreatePrimitive(PrimitiveType.Quad);
				gameObject2.name = $"MuzzleFlash_{i}";
				UnityEngine.Object.Destroy(gameObject2.GetComponent<Collider>());
				gameObject2.GetComponent<MeshRenderer>().sharedMaterial = _material;
				if (_hiddenLayer >= 0)
				{
					gameObject2.layer = _hiddenLayer;
				}
				gameObject2.SetActive(value: false);
				_slots[i] = gameObject2;
			}
			return true;
		}

		public static void Spawn(Vector3 point, Vector3 dir)
		{
			MuzzleFxPool instance = Instance;
			if (instance == null || instance._slots == null || instance._active == null || instance._flashLight == null)
			{
				return;
			}
			int num = -1;
			for (int i = 0; i < 8; i++)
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
				instance._cursor = (instance._cursor + 1) % 8;
			}
			GameObject gameObject = instance._slots[num];
			gameObject.transform.position = point + dir * 0.03f;
			if (Camera.main != null)
			{
				gameObject.transform.rotation = Camera.main.transform.rotation * Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f));
			}
			float num2 = UnityEngine.Random.Range(0.09f, 0.16f);
			gameObject.transform.localScale = new Vector3(num2, num2, num2);
			gameObject.SetActive(value: true);
			instance._active[num] = true;
			instance._expireTime[num] = Time.time + UnityEngine.Random.Range(0.04f, 0.07f);
			instance._flashLight.transform.position = point + dir * 0.15f;
			instance._flashLight.intensity = 1.6f;
		}

		private void Update()
		{
			if (_active == null || _slots == null)
			{
				return;
			}
			for (int i = 0; i < 8; i++)
			{
				if (_active[i] && Time.time >= _expireTime[i])
				{
					_slots[i].SetActive(value: false);
					_active[i] = false;
				}
			}
			if (_flashLight != null && _flashLight.intensity > 0f)
			{
				_flashLight.intensity -= 25f * Time.deltaTime;
				if (_flashLight.intensity <= 0f)
				{
					_flashLight.intensity = 0f;
				}
			}
		}

		private static Texture2D BuildFlashTexture()
		{
			Texture2D texture2D = new Texture2D(128, 128, TextureFormat.RGBA32, mipChain: false);
			Color32[] array = new Color32[16384];
			Vector2 b = new Vector2(63.5f, 63.5f);
			float num = 53.76f;
			int num2 = UnityEngine.Random.Range(5, 9);
			float[] array2 = new float[num2];
			float[] array3 = new float[num2];
			for (int i = 0; i < num2; i++)
			{
				array2[i] = (float)i * (MathF.PI * 2f / (float)num2) + UnityEngine.Random.Range(-0.3f, 0.3f);
				array3[i] = num * UnityEngine.Random.Range(0.8f, 1.25f);
			}
			for (int j = 0; j < 128; j++)
			{
				for (int k = 0; k < 128; k++)
				{
					float num3 = Vector2.Distance(new Vector2(k, j), b);
					float num4 = Mathf.Atan2((float)j - b.y, (float)k - b.x);
					float num5 = Mathf.Clamp01(1f - num3 / num);
					float num6 = Mathf.Pow(num5, 2.4f);
					for (int l = 0; l < num2; l++)
					{
						float num7 = Mathf.Abs((float)Math.IEEERemainder(num4 - array2[l], 6.2831854820251465));
						if (num7 > MathF.PI)
						{
							num7 = MathF.PI * 2f - num7;
						}
						if (num7 < 0.045f && num3 < array3[l])
						{
							float num8 = (1f - num3 / array3[l]) * Mathf.Lerp(0.9f, 1f, num5);
							if (num8 > num6)
							{
								num6 = num8;
							}
						}
					}
					float num9 = Mathf.Pow(num5, 1.5f);
					Color color = ((!(num9 > 0.55f)) ? Color.Lerp(new Color(1f, 0.45f, 0.15f), new Color(1f, 0.85f, 0.4f), num9 / 0.55f) : Color.Lerp(new Color(1f, 0.85f, 0.4f), new Color(1f, 1f, 0.95f), (num9 - 0.55f) / 0.45f));
					array[j * 128 + k] = new Color(color.r, color.g, color.b, num6);
				}
			}
			texture2D.SetPixels32(array);
			texture2D.Apply();
			texture2D.name = "MuzzleFlashTex";
			return texture2D;
		}
	}
}
