using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dawn.Gameplay.FPS
{
	internal class BioZZoneFlame : MonoBehaviour
	{
		private const int TongueCount = 28;

		private static Texture2D _flameTex;

		private static Texture2D _bedTex;

		private static Shader _flameShader;

		private Material _flameMat;

		private Material _bedMat;

		private Transform[] _tongues;

		private Vector3[] _basePos;

		private float[] _phase;

		private float[] _riseSpeed;

		private float[] _size;

		private Transform _bed;

		private float _bedSize;

		private float _spawnAt;

		private float _lifeUntil;

		private float _animT;

		private float _topY;

		public static void Attach(Transform parent, float radius, Color c, float heightScale, float lifeUntil)
		{
			GameObject obj = new GameObject("FlameFx");
			obj.transform.SetParent(parent, worldPositionStays: false);
			obj.AddComponent<BioZZoneFlame>().Build(radius, c, heightScale, lifeUntil);
		}

		private void Build(float radius, Color c, float heightScale, float lifeUntil)
		{
			_spawnAt = Time.time;
			_lifeUntil = lifeUntil;
			_topY = 1.5f * Mathf.Max(0.8f, heightScale / 0.55f);
			Shader shader = FindFlameShader();
			_flameMat = new Material(shader)
			{
				renderQueue = 3015
			};
			_flameMat.mainTexture = GetFlameTexture();
			SetTint(_flameMat, new Color(1f, 0.92f, 0.72f, 1f));
			_bedMat = new Material(shader)
			{
				renderQueue = 3012
			};
			_bedMat.mainTexture = GetBedTexture();
			SetTint(_bedMat, new Color(1f, 0.62f, 0.22f, 0.9f));
			int num = LayerMask.NameToLayer("MinimapHidden");
			Mesh mesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
			if (mesh == null)
			{
				mesh = BuildFallbackQuad();
			}
			GameObject gameObject = new GameObject("FireBed");
			gameObject.transform.SetParent(base.transform, worldPositionStays: false);
			_bedSize = radius * 2.15f;
			gameObject.transform.localScale = new Vector3(_bedSize, _bedSize, 1f);
			gameObject.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
			gameObject.transform.localPosition = new Vector3(0f, 0.04f, 0f);
			gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
			MeshRenderer meshRenderer = gameObject.AddComponent<MeshRenderer>();
			meshRenderer.sharedMaterial = _bedMat;
			meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
			meshRenderer.receiveShadows = false;
			if (num >= 0)
			{
				gameObject.layer = num;
			}
			_bed = gameObject.transform;
			_tongues = new Transform[28];
			_basePos = new Vector3[28];
			_phase = new float[28];
			_riseSpeed = new float[28];
			_size = new float[28];
			for (int i = 0; i < 28; i++)
			{
				float f = UnityEngine.Random.Range(0f, MathF.PI * 2f);
				float num2 = Mathf.Sqrt(UnityEngine.Random.value) * radius * 0.85f;
				GameObject gameObject2 = new GameObject("Tongue" + i);
				gameObject2.transform.SetParent(base.transform, worldPositionStays: false);
				gameObject2.AddComponent<MeshFilter>().sharedMesh = mesh;
				MeshRenderer meshRenderer2 = gameObject2.AddComponent<MeshRenderer>();
				meshRenderer2.sharedMaterial = _flameMat;
				meshRenderer2.shadowCastingMode = ShadowCastingMode.Off;
				meshRenderer2.receiveShadows = false;
				if (num >= 0)
				{
					gameObject2.layer = num;
				}
				_tongues[i] = gameObject2.transform;
				_basePos[i] = new Vector3(Mathf.Cos(f) * num2, 0.05f, Mathf.Sin(f) * num2);
				_phase[i] = UnityEngine.Random.value;
				_riseSpeed[i] = UnityEngine.Random.Range(0.55f, 1.05f);
				_size[i] = Mathf.Lerp(radius * 0.26f, radius * 0.48f, UnityEngine.Random.value);
			}
		}

		private void Update()
		{
			if (_tongues == null)
			{
				return;
			}
			float time = Time.time;
			float num = _lifeUntil - time;
			if (num <= 0f)
			{
				UnityEngine.Object.Destroy(base.gameObject);
				return;
			}
			float num2 = Mathf.Clamp01((time - _spawnAt) / 0.25f) * Mathf.Clamp01(num / 0.8f);
			Color c = Tint(_flameMat);
			c.a = num2;
			SetTint(_flameMat, c);
			Color c2 = Tint(_bedMat);
			c2.a = 0.9f * num2 * (0.92f + 0.08f * Mathf.Sin(time * 9f));
			SetTint(_bedMat, c2);
			_animT += Mathf.Min(Time.deltaTime, 0.08f);
			float animT = _animT;
			_bed.Rotate(0f, 0f, 14f * Time.deltaTime, Space.Self);
			float num3 = _bedSize * (1f + 0.05f * Mathf.Sin(animT * 7f));
			_bed.localScale = new Vector3(num3, num3, 1f);
			Camera main = Camera.main;
			Quaternion quaternion = ((main != null) ? Quaternion.Euler(0f, main.transform.eulerAngles.y, 0f) : Quaternion.identity);
			for (int i = 0; i < _tongues.Length; i++)
			{
				Transform transform = _tongues[i];
				if (!(transform == null))
				{
					float num4 = (animT * _riseSpeed[i] + _phase[i]) % 1f;
					float num5 = Mathf.Sin(MathF.PI * Mathf.Pow(num4, 0.7f));
					float num6 = Mathf.PerlinNoise(_phase[i] * 20f, animT * 3.2f);
					float y = _size[i] * (1.25f + 0.55f * num6);
					float num7 = Mathf.Sin(animT * (3.5f + 2f * _phase[i]) + _phase[i] * 12f) * (0.12f + 0.18f * num4);
					transform.localPosition = new Vector3(_basePos[i].x + num7, _basePos[i].y + num4 * _topY * 0.45f, _basePos[i].z + num7 * 0.6f);
					transform.localScale = new Vector3(_size[i] * (0.55f + 0.45f * num5), y, 1f);
					transform.rotation = quaternion * Quaternion.Euler(0f, 0f, Mathf.Sin(animT * 4f + _phase[i] * 10f) * 10f);
				}
			}
		}

		private void OnDestroy()
		{
			if (_flameMat != null)
			{
				UnityEngine.Object.Destroy(_flameMat);
				_flameMat = null;
			}
			if (_bedMat != null)
			{
				UnityEngine.Object.Destroy(_bedMat);
				_bedMat = null;
			}
		}

		private static void SetTint(Material mat, Color c)
		{
			if (mat.HasProperty("_TintColor"))
			{
				mat.SetColor("_TintColor", c);
			}
			else
			{
				mat.color = c;
			}
		}

		private static Color Tint(Material mat)
		{
			if (!mat.HasProperty("_TintColor"))
			{
				return mat.color;
			}
			return mat.GetColor("_TintColor");
		}

		private static Shader FindFlameShader()
		{
			if (_flameShader != null)
			{
				return _flameShader;
			}
			string[] array = new string[5] { "Legacy Shaders/Particles/Additive", "Mobile/Particles/Additive", "Legacy Shaders/Particles/Alpha Blended", "Unlit/Transparent", "Sprites/Default" };
			for (int i = 0; i < array.Length; i++)
			{
				Shader shader = Shader.Find(array[i]);
				if (shader != null)
				{
					_flameShader = shader;
					return shader;
				}
			}
			return _flameShader = Shader.Find("Standard");
		}

		private static Texture2D GetFlameTexture()
		{
			if (_flameTex != null)
			{
				return _flameTex;
			}
			Texture2D texture2D = new Texture2D(128, 128, TextureFormat.RGBA32, mipChain: false);
			texture2D.wrapMode = TextureWrapMode.Clamp;
			texture2D.filterMode = FilterMode.Bilinear;
			Color[] array = new Color[16384];
			for (int i = 0; i < 128; i++)
			{
				float num = ((float)i + 0.5f) / 128f;
				for (int j = 0; j < 128; j++)
				{
					float num2 = ((float)j + 0.5f) / 128f * 2f - 1f;
					float num3 = Mathf.PerlinNoise((float)j * 0.055f + 3f, (float)i * 0.055f + 7f);
					float num4 = Mathf.PerlinNoise((float)j * 0.13f + 11f, (float)i * 0.13f + 19f);
					float num5 = 0.65f * num3 + 0.35f * num4;
					float b = Mathf.Lerp(0.92f, 0.12f, Mathf.Pow(num, 0.75f)) * (0.7f + 0.6f * num5);
					float num6 = Mathf.Abs(num2 + (num5 - 0.5f) * 0.28f) / Mathf.Max(0.05f, b);
					float a = Mathf.Clamp01(Mathf.Clamp01(1f - num6) * Mathf.Clamp01(1f - num * 0.75f) * (0.55f + 0.85f * num5)) * Mathf.Clamp01((1f - num) * 3f) * Mathf.Clamp01(num * 6f);
					float num7 = Mathf.Clamp01(1f - num6) * (1f - num);
					Color a2 = ((!(num < 0.35f)) ? Color.Lerp(new Color(1f, 0.55f, 0.1f), new Color(0.85f, 0.12f, 0.02f), (num - 0.35f) / 0.65f) : Color.Lerp(new Color(1f, 0.95f, 0.55f), new Color(1f, 0.55f, 0.1f), num / 0.35f));
					a2 = Color.Lerp(a2, new Color(1f, 1f, 0.78f), num7 * 0.45f);
					array[i * 128 + j] = new Color(a2.r, a2.g, a2.b, a);
				}
			}
			texture2D.SetPixels(array);
			texture2D.Apply();
			_flameTex = texture2D;
			return texture2D;
		}

		private static Texture2D GetBedTexture()
		{
			if (_bedTex != null)
			{
				return _bedTex;
			}
			Texture2D texture2D = new Texture2D(128, 128, TextureFormat.RGBA32, mipChain: false);
			texture2D.wrapMode = TextureWrapMode.Clamp;
			texture2D.filterMode = FilterMode.Bilinear;
			Color[] array = new Color[16384];
			for (int i = 0; i < 128; i++)
			{
				for (int j = 0; j < 128; j++)
				{
					float num = ((float)j + 0.5f) / 128f * 2f - 1f;
					float num2 = ((float)i + 0.5f) / 128f * 2f - 1f;
					float num3 = Mathf.Sqrt(num * num + num2 * num2);
					float num4 = Mathf.Clamp01(1f - num3);
					num4 = num4 * num4 * (3f - 2f * num4);
					float num5 = 0.6f * Mathf.PerlinNoise((float)j * 0.08f + 21f, (float)i * 0.08f + 13f) + 0.4f * Mathf.PerlinNoise((float)j * 0.19f + 5f, (float)i * 0.19f + 29f);
					float a = Mathf.Clamp01(num4 * (0.45f + 0.9f * num5));
					Color color = Color.Lerp(new Color(1f, 0.18f, 0.02f), new Color(1f, 0.78f, 0.22f), Mathf.Clamp01(num5 * 1.3f));
					array[i * 128 + j] = new Color(color.r, color.g, color.b, a);
				}
			}
			texture2D.SetPixels(array);
			texture2D.Apply();
			_bedTex = texture2D;
			return texture2D;
		}

		private static Mesh BuildFallbackQuad()
		{
			Mesh mesh = new Mesh();
			mesh.vertices = new Vector3[4]
			{
				new Vector3(-0.5f, -0.5f, 0f),
				new Vector3(0.5f, -0.5f, 0f),
				new Vector3(0.5f, 0.5f, 0f),
				new Vector3(-0.5f, 0.5f, 0f)
			};
			mesh.uv = new Vector2[4]
			{
				new Vector2(0f, 0f),
				new Vector2(1f, 0f),
				new Vector2(1f, 1f),
				new Vector2(0f, 1f)
			};
			mesh.triangles = new int[6] { 0, 2, 1, 0, 3, 2 };
			mesh.RecalculateNormals();
			return mesh;
		}
	}
}
