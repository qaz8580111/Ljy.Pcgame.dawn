using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dawn.Gameplay.FPS
{
	public class FpsDamagePopup : MonoBehaviour
	{
		public enum DamageKind
		{
			Normal,
			Critical,
			OverTime
		}

		private const float Life = 0.9f;

		private const float Rise = 1.1f;

		private const int MaxPool = 32;

		private TextMesh _text;

		private float _bornAt;

		private float _life = 0.9f;

		private Vector3 _startPos;

		private Color _baseColor;

		private static readonly List<FpsDamagePopup> _pool = new List<FpsDamagePopup>(32);

		private static Font _cachedFont;

		private static Camera _cachedCam;

		private static Font PopupFont
		{
			get
			{
				if (_cachedFont == null)
				{
					_cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
				}
				return _cachedFont;
			}
		}

		private static Camera PopupCamera
		{
			get
			{
				if (_cachedCam == null)
				{
					_cachedCam = Camera.main;
				}
				return _cachedCam;
			}
		}

		public static FpsDamagePopup Spawn(Vector3 worldPos, float amount, DamageKind kind)
		{
			if (amount <= 0.01f)
			{
				return null;
			}
			GameObject go;
			TextMesh t;
			FpsDamagePopup fpsDamagePopup = Rent(out go, out t);
			go.transform.position = worldPos + Vector3.up * 0.25f;
			t.text = Mathf.RoundToInt(amount).ToString();
			t.font = PopupFont;
			switch (kind)
			{
			case DamageKind.Critical:
				t.fontSize = 96;
				t.characterSize = 0.064f;
				t.color = new Color(0.82f, 0.12f, 0.04f, 1f);
				break;
			case DamageKind.OverTime:
				t.fontSize = 76;
				t.characterSize = 0.054f;
				t.color = new Color(1f, 0.78f, 0.12f, 1f);
				break;
			default:
				t.fontSize = 56;
				t.characterSize = 0.04f;
				t.color = Color.white;
				break;
			}
			t.anchor = TextAnchor.MiddleCenter;
			t.alignment = TextAlignment.Center;
			t.fontStyle = FontStyle.Bold;
			EnsurePopupOrder(go);
			fpsDamagePopup._bornAt = Time.time;
			fpsDamagePopup._life = 0.9f;
			fpsDamagePopup._startPos = go.transform.position;
			fpsDamagePopup._baseColor = t.color;
			return fpsDamagePopup;
		}

		public static FpsDamagePopup SpawnLabel(Vector3 worldPos, string text, Color color, float charSize = 0.042f)
		{
			if (string.IsNullOrEmpty(text))
			{
				return null;
			}
			GameObject go;
			TextMesh t;
			FpsDamagePopup fpsDamagePopup = Rent(out go, out t);
			go.transform.position = worldPos;
			t.text = text;
			t.font = PopupFont;
			t.fontSize = 72;
			t.characterSize = charSize;
			t.color = color;
			t.anchor = TextAnchor.MiddleCenter;
			t.alignment = TextAlignment.Center;
			t.fontStyle = FontStyle.Bold;
			EnsurePopupOrder(go);
			fpsDamagePopup._bornAt = Time.time;
			fpsDamagePopup._life = 1.2f;
			fpsDamagePopup._startPos = go.transform.position;
			fpsDamagePopup._baseColor = color;
			return fpsDamagePopup;
		}

		private static FpsDamagePopup Rent(out GameObject go, out TextMesh t)
		{
			FpsDamagePopup fpsDamagePopup = null;
			int num = _pool.Count - 1;
			while (num >= 0)
			{
				if (_pool[num] == null)
				{
					_pool.RemoveAt(num);
					num--;
					continue;
				}
				fpsDamagePopup = _pool[num];
				_pool.RemoveAt(num);
				break;
			}
			if (fpsDamagePopup != null)
			{
				go = fpsDamagePopup.gameObject;
				t = fpsDamagePopup._text;
				go.SetActive(value: true);
				return fpsDamagePopup;
			}
			go = new GameObject("DmgPopup");
			t = go.AddComponent<TextMesh>();
			MeshRenderer component = go.GetComponent<MeshRenderer>();
			if (component != null)
			{
				component.shadowCastingMode = ShadowCastingMode.Off;
			}
			fpsDamagePopup = go.AddComponent<FpsDamagePopup>();
			fpsDamagePopup._text = t;
			return fpsDamagePopup;
		}

		private static void EnsurePopupOrder(GameObject go)
		{
			MeshRenderer component = go.GetComponent<MeshRenderer>();
			if (component != null)
			{
				component.material.renderQueue = 3500;
			}
		}

		public static IEnumerator PrewarmRoutine(Vector3 position)
		{
			FpsDamagePopup normal = Spawn(position, 120f, DamageKind.Normal);
			FpsDamagePopup crit = Spawn(position, 120f, DamageKind.Critical);
			FpsDamagePopup dot = Spawn(position, 120f, DamageKind.OverTime);
			FpsDamagePopup label = SpawnLabel(position, "狂暴疾行践踏", Color.white);
			if (normal != null)
			{
				normal._text.text = "0123456789";
			}
			if (crit != null)
			{
				crit._text.text = "0123456789";
			}
			if (dot != null)
			{
				dot._text.text = "0123456789";
			}
			yield return null;
			RecyclePrewarmed(normal);
			RecyclePrewarmed(crit);
			RecyclePrewarmed(dot);
			if (label != null)
			{
				label.gameObject.SetActive(value: false);
				if (!_pool.Contains(label) && _pool.Count < 32)
				{
					_pool.Add(label);
				}
			}
		}

		private static void RecyclePrewarmed(FpsDamagePopup p)
		{
			if (!(p == null))
			{
				p.gameObject.SetActive(value: false);
				if (!_pool.Contains(p) && _pool.Count < 32)
				{
					_pool.Add(p);
				}
			}
		}

		private void Update()
		{
			float num = (Time.time - _bornAt) / Mathf.Max(0.01f, _life);
			if (num >= 1f)
			{
				if (_pool.Count < 32)
				{
					base.gameObject.SetActive(value: false);
					_pool.Add(this);
				}
				else
				{
					Object.Destroy(base.gameObject);
				}
				return;
			}
			base.transform.position = _startPos + Vector3.up * (1.1f * Mathf.Sqrt(num));
			Camera popupCamera = PopupCamera;
			if (popupCamera != null)
			{
				base.transform.rotation = Quaternion.LookRotation(base.transform.position - popupCamera.transform.position, Vector3.up);
			}
			if (_text != null)
			{
				Color baseColor = _baseColor;
				baseColor.a = 1f - Mathf.Clamp01((num - 0.55f) / 0.45f);
				_text.color = baseColor;
			}
		}
	}
}
