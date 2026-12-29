using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;

namespace Dawn.Gameplay.FPS
{
	public static class ZombieFx
	{
		private static ParticleSystem _ps;

		private static ParticleSystem _psRise;

		private static Texture2D _dot;

		public static void Blood(Vector3 point, Vector3 normal, int count = 8, float scale = 1f)
		{
			Ensure();
			if (!(_ps == null))
			{
				Vector3 vector = ((normal.sqrMagnitude > 0.001f) ? normal.normalized : Vector3.up);
				for (int i = 0; i < count; i++)
				{
					ParticleSystem.EmitParams emitParams = default(ParticleSystem.EmitParams);
					emitParams.position = point + UnityEngine.Random.insideUnitSphere * 0.05f;
					emitParams.velocity = (vector * 0.7f + UnityEngine.Random.insideUnitSphere * 0.9f).normalized * UnityEngine.Random.Range(1.6f, 3.6f);
					emitParams.startLifetime = UnityEngine.Random.Range(0.3f, 0.55f);
					emitParams.startSize = UnityEngine.Random.Range(0.05f, 0.11f) * scale;
					emitParams.startColor = new Color(0.5f, 0.03f, 0.02f, 1f);
					ParticleSystem.EmitParams emitParams2 = emitParams;
					_ps.Emit(emitParams2, 1);
				}
			}
		}

		public static void Stomp(Vector3 center, int count = 90)
		{
			Ensure();
			if (!(_ps == null))
			{
				for (int i = 0; i < count; i++)
				{
					float f = (float)i * MathF.PI * 2f / (float)count + UnityEngine.Random.Range(-0.05f, 0.05f);
					Vector3 vector = new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f));
					ParticleSystem.EmitParams emitParams = default(ParticleSystem.EmitParams);
					emitParams.position = center + vector * 0.35f + Vector3.up * 0.08f;
					emitParams.velocity = vector * UnityEngine.Random.Range(5.5f, 9f) + Vector3.up * UnityEngine.Random.Range(0.5f, 1.4f);
					emitParams.startLifetime = UnityEngine.Random.Range(0.35f, 0.6f);
					emitParams.startSize = UnityEngine.Random.Range(0.2f, 0.38f);
					emitParams.startColor = new Color(0.72f, 0.4f, 0.22f, 0.92f);
					ParticleSystem.EmitParams emitParams2 = emitParams;
					_ps.Emit(emitParams2, 1);
				}
			}
		}

		public static void SkillBurst(Vector3 center, Color color, int count = 20, float scale = 1f)
		{
			Ensure();
			if (!(_psRise == null))
			{
				count = Mathf.Max(1, count);
				for (int i = 0; i < count; i++)
				{
					float f = (float)i * MathF.PI * 2f / (float)count + UnityEngine.Random.Range(-0.15f, 0.15f);
					Vector3 vector = new Vector3(Mathf.Cos(f), 0f, Mathf.Sin(f));
					ParticleSystem.EmitParams emitParams = default(ParticleSystem.EmitParams);
					emitParams.position = center + vector * 0.28f * scale + Vector3.up * 0.2f;
					emitParams.velocity = vector * UnityEngine.Random.Range(1.6f, 3.4f) * scale + Vector3.up * UnityEngine.Random.Range(1.8f, 3.6f) * scale;
					emitParams.startLifetime = UnityEngine.Random.Range(0.32f, 0.55f);
					emitParams.startSize = UnityEngine.Random.Range(0.1f, 0.22f) * scale;
					emitParams.startColor = color;
					ParticleSystem.EmitParams emitParams2 = emitParams;
					_psRise.Emit(emitParams2, 1);
				}
			}
		}

		public static void Explosion(Vector3 center, float scale = 1f)
		{
			Ensure();
			if (!(_ps == null))
			{
				for (int i = 0; i < 28; i++)
				{
					Vector3 onUnitSphere = UnityEngine.Random.onUnitSphere;
					onUnitSphere.y = Mathf.Abs(onUnitSphere.y) * 0.8f + 0.3f;
					ParticleSystem.EmitParams emitParams = default(ParticleSystem.EmitParams);
					emitParams.position = center + UnityEngine.Random.insideUnitSphere * 0.12f * scale;
					emitParams.velocity = onUnitSphere.normalized * UnityEngine.Random.Range(3.5f, 8f) * scale;
					emitParams.startLifetime = UnityEngine.Random.Range(0.15f, 0.35f);
					emitParams.startSize = UnityEngine.Random.Range(0.22f, 0.5f) * scale;
					emitParams.startColor = new Color(1f, UnityEngine.Random.Range(0.45f, 0.65f), 0.06f, 1f);
					ParticleSystem.EmitParams emitParams2 = emitParams;
					_ps.Emit(emitParams2, 1);
				}
				for (int j = 0; j < 14; j++)
				{
					Vector3 onUnitSphere2 = UnityEngine.Random.onUnitSphere;
					onUnitSphere2.y = Mathf.Abs(onUnitSphere2.y) + 0.4f;
					ParticleSystem.EmitParams emitParams = default(ParticleSystem.EmitParams);
					emitParams.position = center + UnityEngine.Random.insideUnitSphere * 0.2f * scale;
					emitParams.velocity = onUnitSphere2.normalized * UnityEngine.Random.Range(1f, 2.6f) * scale;
					emitParams.startLifetime = UnityEngine.Random.Range(0.6f, 1.1f);
					emitParams.startSize = UnityEngine.Random.Range(0.3f, 0.6f) * scale;
					emitParams.startColor = new Color(0.24f, 0.22f, 0.2f, 0.75f);
					ParticleSystem.EmitParams emitParams3 = emitParams;
					_ps.Emit(emitParams3, 1);
				}
				Stomp(center, Mathf.RoundToInt(44f * scale));
			}
		}

		public static void Flame(Vector3 center, float radius, Color c, int count = 10, bool lowProfile = false)
		{
			Ensure();
			if (!(_psRise == null))
			{
				for (int i = 0; i < count; i++)
				{
					Vector2 vector = UnityEngine.Random.insideUnitCircle * radius;
					ParticleSystem.EmitParams emitParams = default(ParticleSystem.EmitParams);
					emitParams.position = center + new Vector3(vector.x, lowProfile ? 0.05f : 0.15f, vector.y);
					emitParams.velocity = new Vector3(UnityEngine.Random.Range(-0.3f, 0.3f), lowProfile ? UnityEngine.Random.Range(0.2f, 0.45f) : UnityEngine.Random.Range(2f, 3.8f), UnityEngine.Random.Range(-0.3f, 0.3f));
					emitParams.startLifetime = UnityEngine.Random.Range(0.55f, 1f);
					emitParams.startSize = (lowProfile ? UnityEngine.Random.Range(0.2f, 0.35f) : UnityEngine.Random.Range(0.3f, 0.7f));
					emitParams.startColor = c;
					ParticleSystem.EmitParams emitParams2 = emitParams;
					_psRise.Emit(emitParams2, 1);
				}
			}
		}

		public static IEnumerator PrewarmRoutine(Vector3 position)
		{
			Ensure();
			if (!(_ps == null))
			{
				Blood(position, Vector3.up, 2, 0.5f);
				Flame(position, 0.25f, new Color(1f, 0.55f, 0.15f, 1f), 2);
				yield return null;
				yield return null;
				if (_ps != null)
				{
					_ps.Clear();
				}
				if (_psRise != null)
				{
					_psRise.Clear();
				}
			}
		}

		private static void Ensure()
		{
			if (!(_ps != null))
			{
				GameObject gameObject = new GameObject("[ZombieFx]");
				UnityEngine.Object.DontDestroyOnLoad(gameObject);
				_ps = gameObject.AddComponent<ParticleSystem>();
				ParticleSystem.MainModule main = _ps.main;
				main.playOnAwake = false;
				main.simulationSpace = ParticleSystemSimulationSpace.World;
				main.startLifetime = 0.45f;
				main.startSpeed = 0f;
				main.startSize = 0.09f;
				main.gravityModifier = 1.4f;
				main.maxParticles = 600;
				ParticleSystem.EmissionModule emission = _ps.emission;
				emission.enabled = false;
				ParticleSystem.ShapeModule shape = _ps.shape;
				shape.enabled = false;
				ParticleSystemRenderer component = gameObject.GetComponent<ParticleSystemRenderer>();
				component.renderMode = ParticleSystemRenderMode.Billboard;
				component.material = CreateMaterial();
				_ps.Play();
				GameObject gameObject2 = new GameObject("[ZombieFx_Rise]");
				gameObject2.transform.SetParent(gameObject.transform, worldPositionStays: false);
				_psRise = gameObject2.AddComponent<ParticleSystem>();
				ParticleSystem.MainModule main2 = _psRise.main;
				main2.playOnAwake = false;
				main2.simulationSpace = ParticleSystemSimulationSpace.World;
				main2.startLifetime = 0.7f;
				main2.startSpeed = 0f;
				main2.startSize = 0.2f;
				main2.gravityModifier = 0f;
				main2.maxParticles = 500;
				ParticleSystem.EmissionModule emission2 = _psRise.emission;
				emission2.enabled = false;
				ParticleSystem.ShapeModule shape2 = _psRise.shape;
				shape2.enabled = false;
				ParticleSystemRenderer component2 = gameObject2.GetComponent<ParticleSystemRenderer>();
				component2.renderMode = ParticleSystemRenderMode.Billboard;
				component2.material = CreateFireMaterial();
				_psRise.Play();
			}
		}

		private static Material CreateFireMaterial()
		{
			Shader shader = null;
			if (GraphicsSettings.currentRenderPipeline != null)
			{
				shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
				if (shader == null)
				{
					shader = Shader.Find("Universal Render Pipeline/Unlit");
				}
			}
			if (shader == null)
			{
				shader = Shader.Find("Legacy Shaders/Particles/Additive");
			}
			if (shader == null)
			{
				shader = Shader.Find("Particles/Additive");
			}
			if (shader == null)
			{
				return CreateMaterial();
			}
			Material material = new Material(shader);
			Texture2D value = (Texture2D)(material.mainTexture = DotTexture());
			if (material.HasProperty("_BaseMap"))
			{
				material.SetTexture("_BaseMap", value);
			}
			if (material.HasProperty("_TintColor"))
			{
				material.SetColor("_TintColor", Color.white);
			}
			if (material.HasProperty("_BaseColor"))
			{
				material.SetColor("_BaseColor", Color.white);
			}
			return material;
		}

		private static Material CreateMaterial()
		{
			Shader shader = null;
			if (GraphicsSettings.currentRenderPipeline != null)
			{
				shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
				if (shader == null)
				{
					shader = Shader.Find("Universal Render Pipeline/Unlit");
				}
			}
			if (shader == null)
			{
				shader = Shader.Find("Legacy Shaders/Particles/Alpha Blended");
			}
			if (shader == null)
			{
				shader = Shader.Find("Sprites/Default");
			}
			if (shader == null)
			{
				shader = Shader.Find("Unlit/Color");
			}
			if (shader == null)
			{
				shader = Shader.Find("Standard");
			}
			if (shader == null)
			{
				return null;
			}
			Material material = new Material(shader);
			Texture2D value = (Texture2D)(material.mainTexture = DotTexture());
			if (material.HasProperty("_BaseMap"))
			{
				material.SetTexture("_BaseMap", value);
			}
			if (material.HasProperty("_TintColor"))
			{
				material.SetColor("_TintColor", Color.white);
			}
			if (material.HasProperty("_BaseColor"))
			{
				material.SetColor("_BaseColor", Color.white);
			}
			return material;
		}

		private static Texture2D DotTexture()
		{
			if (_dot != null)
			{
				return _dot;
			}
			_dot = new Texture2D(32, 32, TextureFormat.RGBA32, mipChain: false);
			Color32[] array = new Color32[1024];
			for (int i = 0; i < 32; i++)
			{
				for (int j = 0; j < 32; j++)
				{
					float num = ((float)j + 0.5f) / 32f * 2f - 1f;
					float num2 = ((float)i + 0.5f) / 32f * 2f - 1f;
					float num3 = Mathf.Clamp01(1f - Mathf.Sqrt(num * num + num2 * num2));
					num3 *= num3;
					array[i * 32 + j] = new Color32(byte.MaxValue, byte.MaxValue, byte.MaxValue, (byte)(num3 * 255f));
				}
			}
			_dot.SetPixels32(array);
			_dot.Apply();
			return _dot;
		}
	}
}
