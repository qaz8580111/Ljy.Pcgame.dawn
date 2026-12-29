using UnityEngine;
using UnityEngine.UI;

namespace Dawn.Gameplay.FPS
{
	public class SniperScopeOverlay : MonoBehaviour
	{
		private static SniperScopeOverlay _inst;

		private Canvas _canvas;

		private RawImage _image;

		private Texture2D _tex;

		private float _texAspect = -1f;

		private const int TexHeight = 512;

		public static bool IsVisible { get; private set; }

		public static void SetVisible(bool on)
		{
			if (on)
			{
				if (_inst == null)
				{
					_inst = CreateInstance();
				}
				_inst.Show();
			}
			else if (_inst != null)
			{
				_inst.Hide();
			}
		}

		private static SniperScopeOverlay CreateInstance()
		{
			return new GameObject("SniperScopeOverlay").AddComponent<SniperScopeOverlay>();
		}

		public static void Prewarm()
		{
			if (_inst == null)
			{
				_inst = CreateInstance();
			}
			_inst.EnsureCanvas();
			_inst.EnsureTexture();
		}

		private void EnsureCanvas()
		{
			if (!(_canvas != null))
			{
				GameObject gameObject = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
				gameObject.transform.SetParent(base.transform, worldPositionStays: false);
				_canvas = gameObject.GetComponent<Canvas>();
				_canvas.renderMode = RenderMode.ScreenSpaceOverlay;
				_canvas.sortingOrder = -1;
				CanvasScaler component = gameObject.GetComponent<CanvasScaler>();
				component.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
				component.referenceResolution = new Vector2(1920f, 1080f);
				component.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
				RectTransform component2 = new GameObject("Scope", typeof(RectTransform)).GetComponent<RectTransform>();
				component2.SetParent(gameObject.transform, worldPositionStays: false);
				component2.anchorMin = Vector2.zero;
				component2.anchorMax = Vector2.one;
				component2.offsetMin = Vector2.zero;
				component2.offsetMax = Vector2.zero;
				_image = component2.gameObject.AddComponent<RawImage>();
				_image.raycastTarget = false;
				_image.enabled = false;
			}
		}

		private void Show()
		{
			if (!IsVisible)
			{
				EnsureCanvas();
				EnsureTexture();
				_image.enabled = true;
				IsVisible = true;
			}
		}

		private void Hide()
		{
			if (IsVisible)
			{
				if (_image != null)
				{
					_image.enabled = false;
				}
				IsVisible = false;
			}
		}

		private void OnDestroy()
		{
			if (_inst == this)
			{
				_inst = null;
			}
			IsVisible = false;
			if (_tex != null)
			{
				Object.Destroy(_tex);
			}
		}

		private void EnsureTexture()
		{
			float num = ((Screen.height > 0) ? ((float)Screen.width / (float)Screen.height) : 1.7777778f);
			if (_tex != null && Mathf.Abs(num - _texAspect) < 0.01f)
			{
				return;
			}
			_texAspect = num;
			int num2 = 512;
			int num3 = Mathf.Max(64, Mathf.RoundToInt((float)num2 * num));
			if (_tex != null)
			{
				Object.Destroy(_tex);
			}
			_tex = new Texture2D(num3, num2, TextureFormat.RGBA32, mipChain: false);
			_tex.wrapMode = TextureWrapMode.Clamp;
			_tex.filterMode = FilterMode.Bilinear;
			float num4 = (float)num3 * 0.5f;
			float num5 = (float)num2 * 0.5f;
			float num6 = (float)num2 * 0.485f;
			float num7 = Mathf.Max(1.2f, (float)num2 * 0.0035f);
			float num8 = Mathf.Max(1f, (float)num2 * 0.0022f);
			float num9 = num6 * 0.05f;
			float num10 = num8 * 1.4f;
			Color32[] array = new Color32[num3 * num2];
			Color32 color = new Color32(0, 0, 0, byte.MaxValue);
			for (int i = 0; i < num2; i++)
			{
				int num11 = i * num3;
				for (int j = 0; j < num3; j++)
				{
					float num12 = (float)j + 0.5f - num4;
					float num13 = (float)i + 0.5f - num5;
					float num14 = Mathf.Sqrt(num12 * num12 + num13 * num13);
					float num15 = Mathf.Clamp01((num14 - num6) / num7 + 0.5f);
					if (num15 >= 0.999f)
					{
						array[num11 + j] = color;
					}
					else if (((Mathf.Abs(num12) <= num8 && Mathf.Abs(num13) >= num9) || (Mathf.Abs(num13) <= num8 && Mathf.Abs(num12) >= num9) || num14 <= num10) && num14 <= num6 - num7)
					{
						array[num11 + j] = color;
					}
					else
					{
						array[num11 + j] = new Color32(0, 0, 0, (byte)(num15 * 255f));
					}
				}
			}
			_tex.SetPixels32(array);
			_tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
			_image.texture = _tex;
		}
	}
}
