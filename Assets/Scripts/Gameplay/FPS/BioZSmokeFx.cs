using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dawn.Gameplay.FPS
{
	internal class BioZSmokeFx : MonoBehaviour
	{
		private const int PuffCount = 28;

		private static Texture2D _smokeTex;

		private static readonly Color SmokeTint = new Color(0.76f, 0.78f, 0.82f, 0.6f);

		private static readonly Color VaccineTint = new Color(0.42f, 0.95f, 0.52f, 0.55f);

		private Transform[] _puffs;

		private Vector3[] _basePos;

		private float[] _phase;

		private float[] _riseSpeed;

		private float[] _driftAngle;

		private float[] _baseSize;

		private Material _material;

		private float _spawnAt;

		private float _animT;

		private float _lifeUntil;

		private float _peakAlpha;

		private float _topY;

		public static void Attach(Transform parent, float radius, bool vaccine, float lifeUntil)
		{
			GameObject obj = new GameObject("SmokeFx");
			obj.transform.SetParent(parent, worldPositionStays: false);
			obj.AddComponent<BioZSmokeFx>().Build(radius, vaccine, lifeUntil);
		}

		private void Build(float radius, bool vaccine, float lifeUntil)
		{
			_spawnAt = Time.time;
			_lifeUntil = lifeUntil;
			_peakAlpha = (vaccine ? VaccineTint.a : SmokeTint.a);
			_topY = (vaccine ? 1.8f : 2.8f);
			if (_material == null)
			{
				_material = new Material(FindSmokeShader());
				_material.mainTexture = GetSmokeTexture();
				_material.renderQueue = 3010;
			}
			Color color = (vaccine ? VaccineTint : SmokeTint);
			_material.color = new Color(color.r, color.g, color.b, 0f);
			int num = LayerMask.NameToLayer("MinimapHidden");
			Mesh builtinResource = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
			_puffs = new Transform[28];
			_basePos = new Vector3[28];
			_phase = new float[28];
			_riseSpeed = new float[28];
			_driftAngle = new float[28];
			_baseSize = new float[28];
			for (int i = 0; i < 28; i++)
			{
				float f = UnityEngine.Random.Range(0f, MathF.PI * 2f);
				float num2 = Mathf.Sqrt(UnityEngine.Random.value) * radius * 0.82f;
				Vector3 vector = new Vector3(Mathf.Cos(f) * num2, UnityEngine.Random.Range(0.12f, _topY), Mathf.Sin(f) * num2);
				float num3 = Mathf.Lerp(radius * 0.34f, radius * 0.62f, UnityEngine.Random.value);
				GameObject gameObject = new GameObject("Puff" + i);
				gameObject.transform.SetParent(base.transform, worldPositionStays: false);
				gameObject.transform.localPosition = vector;
				gameObject.transform.localScale = new Vector3(num3, num3, 1f);
				if (builtinResource != null)
				{
					gameObject.AddComponent<MeshFilter>().sharedMesh = builtinResource;
				}
				else
				{
					gameObject.AddComponent<MeshFilter>().sharedMesh = BuildFallbackQuad();
				}
				MeshRenderer meshRenderer = gameObject.AddComponent<MeshRenderer>();
				meshRenderer.sharedMaterial = _material;
				meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
				meshRenderer.receiveShadows = false;
				if (num >= 0)
				{
					gameObject.layer = num;
				}
				_puffs[i] = gameObject.transform;
				_basePos[i] = vector;
				_phase[i] = UnityEngine.Random.Range(0f, 20f);
				_riseSpeed[i] = UnityEngine.Random.Range(0.18f, 0.36f);
				_driftAngle[i] = UnityEngine.Random.Range(0f, MathF.PI * 2f);
				_baseSize[i] = num3;
			}
		}

		private void Update()
		{
			if (_puffs == null)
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
			float num2 = Mathf.Clamp01((time - _spawnAt) / 0.35f);
			float num3 = Mathf.Clamp01(num / 1f);
			Color color = _material.color;
			color.a = _peakAlpha * num2 * num3;
			_material.color = color;
			Camera main = Camera.main;
			Quaternion quaternion = ((main != null) ? main.transform.rotation : Quaternion.identity);
			_animT += Mathf.Min(Time.deltaTime, 0.08f);
			float animT = _animT;
			for (int i = 0; i < _puffs.Length; i++)
			{
				Transform transform = _puffs[i];
				if (!(transform == null))
				{
					float num4 = animT * _riseSpeed[i] % (2f * _topY);
					float y = _basePos[i].y + ((num4 <= _topY) ? num4 : (2f * _topY - num4));
					float num5 = Mathf.Sin(animT * (0.45f + 0.02f * _phase[i])) * 0.35f;
					transform.localPosition = new Vector3(_basePos[i].x + Mathf.Cos(_driftAngle[i]) * num5, y, _basePos[i].z + Mathf.Sin(_driftAngle[i]) * num5);
					float num6 = 1f + 0.32f * (Mathf.PerlinNoise(_phase[i], animT * 1.7f) - Mathf.PerlinNoise(_phase[i], 0f));
					transform.localScale = new Vector3(_baseSize[i] * num6, _baseSize[i] * num6, 1f);
					transform.rotation = quaternion * Quaternion.Euler(0f, 0f, _phase[i] * 18f + animT * 12f);
				}
			}
		}

		private void OnDestroy()
		{
			if (_material != null)
			{
				UnityEngine.Object.Destroy(_material);
				_material = null;
			}
		}

		private static Shader FindSmokeShader()
		{
			string[] array = new string[5] { "Legacy Shaders/Particles/Alpha Blended", "Mobile/Particles/Alpha Blended", "Unlit/Transparent", "Sprites/Default", "Standard" };
			for (int i = 0; i < array.Length; i++)
			{
				Shader shader = Shader.Find(array[i]);
				if (shader != null)
				{
					return shader;
				}
			}
			return Shader.Find("Standard");
		}

		private static Texture2D GetSmokeTexture()
		{
			if (_smokeTex != null)
			{
				return _smokeTex;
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
					float num5 = 0.52f * Mathf.PerlinNoise((float)j * 0.055f, (float)i * 0.055f) + 0.3f * Mathf.PerlinNoise((float)j * 0.12f + 7f, (float)i * 0.12f + 3f) + 0.18f * Mathf.PerlinNoise((float)j * 0.24f + 13f, (float)i * 0.24f + 19f);
					float a = Mathf.Clamp01(num4 * (0.3f + 1.05f * num5));
					float num6 = 0.68f + 0.32f * num5;
					array[i * 128 + j] = new Color(num6, num6, num6, a);
				}
			}
			texture2D.SetPixels(array);
			texture2D.Apply();
			_smokeTex = texture2D;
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
