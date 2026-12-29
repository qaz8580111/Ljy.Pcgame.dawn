using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class FpsMinimapRenderer : MonoBehaviour
	{
		private const float RenderInterval = 0.1f;

		private const float FollowHeight = 40f;

		private Camera _cam;

		private Bounds _mapBounds;

		private float _timer;

		public RenderTexture Texture { get; private set; }

		public static FpsMinimapRenderer Create(Transform parent, Bounds mapBounds)
		{
			GameObject obj = new GameObject("[MinimapCamera]");
			obj.transform.SetParent(parent, worldPositionStays: false);
			FpsMinimapRenderer fpsMinimapRenderer = obj.AddComponent<FpsMinimapRenderer>();
			fpsMinimapRenderer._mapBounds = mapBounds;
			fpsMinimapRenderer.Texture = new RenderTexture(256, 256, 16, RenderTextureFormat.ARGB32);
			fpsMinimapRenderer.Texture.name = "MinimapRT";
			Camera camera = obj.AddComponent<Camera>();
			camera.orthographic = true;
			camera.orthographicSize = 25f;
			obj.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
			camera.clearFlags = CameraClearFlags.Color;
			camera.backgroundColor = new Color(0.1f, 0.11f, 0.13f);
			camera.targetTexture = fpsMinimapRenderer.Texture;
			camera.useOcclusionCulling = false;
			camera.depth = 10f;
			camera.enabled = false;
			int num = LayerMask.NameToLayer("MinimapHidden");
			int num2 = LayerMask.NameToLayer("ViewModel");
			int num3 = -1;
			if (num >= 0)
			{
				num3 &= ~(1 << num);
			}
			if (num2 >= 0)
			{
				num3 &= ~(1 << num2);
			}
			camera.cullingMask = num3;
			fpsMinimapRenderer._cam = camera;
			Debug.Log($"[FpsMinimap] 小地图相机已创建（layer hidden={num}）");
			return fpsMinimapRenderer;
		}

		private void Update()
		{
			if (_cam == null)
			{
				return;
			}
			FpsPlayerController instance = FpsPlayerController.Instance;
			if (!(instance == null))
			{
				Vector3 position = instance.transform.position;
				_cam.transform.position = new Vector3(position.x, _mapBounds.max.y + 40f, position.z);
				_timer -= Time.unscaledDeltaTime;
				if (_timer <= 0f)
				{
					_timer = 0.1f;
					_cam.Render();
				}
			}
		}

		private void OnDestroy()
		{
			if (_cam != null)
			{
				_cam.targetTexture = null;
			}
			if (Texture != null)
			{
				Texture.Release();
				Object.Destroy(Texture);
			}
		}
	}
}
