using Dawn.Core;
using Dawn.Player;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

namespace Dawn.Scene
{
	public static class WhiteboxFactory
	{
		public static Material MakeMaterial(Color color)
		{
			Material material = new Material(Shader.Find((GraphicsSettings.currentRenderPipeline != null) ? "Universal Render Pipeline/Lit" : "Standard"));
			material.color = color;
			if (material.HasProperty("_Smoothness"))
			{
				material.SetFloat("_Smoothness", 0.1f);
			}
			return material;
		}

		public static Material MakeEmissiveMaterial(Color color, float intensity = 1.5f)
		{
			Material material = MakeMaterial(color);
			if (material.HasProperty("_EmissionColor"))
			{
				material.EnableKeyword("_EMISSION");
				material.SetColor("_EmissionColor", color * intensity);
			}
			return material;
		}

		public static GameObject CreateBox(GameObject parent, string name, PrimitiveType type, Vector3 localPos, Vector3 scale, Color color, bool emissive = false, float emissiveIntensity = 1.5f)
		{
			GameObject gameObject = GameObject.CreatePrimitive(type);
			gameObject.name = name;
			gameObject.transform.SetParent(parent.transform, worldPositionStays: false);
			gameObject.transform.localPosition = localPos;
			gameObject.transform.localScale = scale;
			Renderer component = gameObject.GetComponent<Renderer>();
			if (component != null)
			{
				component.material = (emissive ? MakeEmissiveMaterial(color, emissiveIntensity) : MakeMaterial(color));
			}
			return gameObject;
		}

		public static GameObject CreateBox(GameObject parent, string name, PrimitiveType type, Vector3 localPos, Vector3 scale, Material material, Color fallbackColor)
		{
			GameObject gameObject = GameObject.CreatePrimitive(type);
			gameObject.name = name;
			gameObject.transform.SetParent(parent.transform, worldPositionStays: false);
			gameObject.transform.localPosition = localPos;
			gameObject.transform.localScale = scale;
			Renderer component = gameObject.GetComponent<Renderer>();
			if (component != null)
			{
				component.sharedMaterial = ((material != null) ? material : MakeMaterial(fallbackColor));
			}
			return gameObject;
		}

		public static GameObject CreateBox(GameObject parent, string name, PrimitiveType type, Vector3 localPos, Vector3 scale, Vector3 localEuler, Material material, Color fallbackColor)
		{
			GameObject gameObject = CreateBox(parent, name, type, localPos, scale, material, fallbackColor);
			gameObject.transform.localRotation = Quaternion.Euler(localEuler);
			return gameObject;
		}

		public static GameObject CreateTriggerZone(GameObject parent, string triggerId, string hintText, Vector3 localPos, float radius = 2f, SceneTriggerable.TriggerType triggerType = SceneTriggerable.TriggerType.OnInteract, bool autoActivate = false, string flavorText = null)
		{
			GameObject gameObject = new GameObject("Trigger_" + triggerId);
			gameObject.transform.SetParent(parent.transform, worldPositionStays: false);
			gameObject.transform.localPosition = localPos;
			SphereCollider sphereCollider = gameObject.AddComponent<SphereCollider>();
			sphereCollider.isTrigger = true;
			sphereCollider.radius = radius;
			SceneTriggerable sceneTriggerable = gameObject.AddComponent<SceneTriggerable>();
			sceneTriggerable.triggerId = triggerId;
			sceneTriggerable.hintText = hintText;
			sceneTriggerable.triggerType = triggerType;
			sceneTriggerable.autoActivate = autoActivate;
			sceneTriggerable.flavorText = flavorText;
			sceneTriggerable.oneShot = string.IsNullOrEmpty(flavorText);
			return gameObject;
		}

		public static GameObject CreateEvidencePickup(GameObject parent, string evidenceId, string title, string body, string flagId, Vector3 localPos, float radius = 1.6f)
		{
			GameObject gameObject = new GameObject("Evidence_" + evidenceId);
			gameObject.transform.SetParent(parent.transform, worldPositionStays: false);
			gameObject.transform.localPosition = localPos;
			SphereCollider sphereCollider = gameObject.AddComponent<SphereCollider>();
			sphereCollider.isTrigger = true;
			sphereCollider.radius = radius;
			EvidencePickup evidencePickup = gameObject.AddComponent<EvidencePickup>();
			evidencePickup.evidenceId = evidenceId;
			evidencePickup.title = title;
			evidencePickup.body = body;
			evidencePickup.flagId = flagId;
			return gameObject;
		}

		public static GameObject CreatePlayer(GameObject parent, Vector3 spawnPos, float lookYaw = 0f)
		{
			GameObject gameObject = GameObject.FindWithTag("Player");
			bool flag = Camera.main != null;
			GameObject gameObject2;
			Camera camera;
			if (flag)
			{
				gameObject2 = Camera.main.gameObject;
				camera = Camera.main;
			}
			else
			{
				gameObject2 = new GameObject("MainCamera");
				gameObject2.tag = "MainCamera";
				camera = gameObject2.AddComponent<Camera>();
			}
			gameObject2.transform.SetParent(null);
			camera.clearFlags = CameraClearFlags.Color;
			camera.backgroundColor = new Color(0.02f, 0.02f, 0.04f);
			camera.fieldOfView = 60f;
			camera.depth = 0f;
			if (gameObject2.GetComponent<AudioListener>() == null)
			{
				gameObject2.AddComponent<AudioListener>();
			}
			Debug.Log($"[WhiteboxFactory] 玩家相机就位 pos={gameObject2.transform.position}（复用={flag}）");
			GameObject gameObject3 = new GameObject("Player");
			gameObject3.tag = "Player";
			gameObject3.transform.SetParent(parent.transform, worldPositionStays: false);
			gameObject3.transform.position = spawnPos;
			gameObject3.transform.rotation = Quaternion.Euler(0f, lookYaw, 0f);
			CharacterController characterController = gameObject3.AddComponent<CharacterController>();
			characterController.height = 1.8f;
			characterController.radius = 0.35f;
			characterController.center = new Vector3(0f, 0.9f, 0f);
			GameObject gameObject4 = GameObject.CreatePrimitive(PrimitiveType.Capsule);
			gameObject4.name = "Body";
			gameObject4.transform.SetParent(gameObject3.transform, worldPositionStays: false);
			gameObject4.transform.localPosition = new Vector3(0f, 0.9f, 0f);
			gameObject4.transform.localScale = new Vector3(0.8f, 0.9f, 0.8f);
			Renderer component = gameObject4.GetComponent<Renderer>();
			if (component != null)
			{
				component.material = MakeMaterial(new Color(0.35f, 0.35f, 0.4f));
			}
			GameObject gameObject5 = new GameObject("HeadAnchor");
			gameObject5.transform.SetParent(gameObject3.transform, worldPositionStays: false);
			gameObject5.transform.localPosition = new Vector3(0f, 1.65f, 0f);
			GameObject gameObject6 = new GameObject("CameraPivot");
			gameObject6.transform.SetParent(gameObject3.transform, worldPositionStays: false);
			gameObject6.transform.localPosition = new Vector3(0f, 1.2f, 0f);
			PlayerInput playerInput = gameObject3.AddComponent<PlayerInput>();
			InputActionAsset inputActionAsset = Resources.Load<InputActionAsset>("Input/PlayerInputActions");
			if (inputActionAsset != null)
			{
				playerInput.actions = inputActionAsset;
				playerInput.defaultActionMap = "Player";
			}
			else
			{
				Debug.LogWarning("[WhiteboxFactory] Resources/Input/PlayerInputActions 未找到 —— PlayerController 内置默认输入方案兜底");
			}
			if (gameObject != null)
			{
				Object.Destroy(gameObject);
			}
			gameObject3.AddComponent<PlayerController>().thirdPersonDistance = 4.5f;
			gameObject3.AddComponent<PlayerInteractor>();
			bool flag2 = GameConfig.Instance.defaultViewMode == ViewMode.FirstPerson;
			gameObject2.transform.position = (flag2 ? (spawnPos + new Vector3(0f, 1.65f, 0f)) : (spawnPos + new Vector3(0f, 2f, 4.5f)));
			gameObject2.transform.rotation = Quaternion.Euler(8f, lookYaw, 0f);
			return gameObject3;
		}

		public static GameObject CreateFacelessNPC(GameObject parent, Vector3 localPos, Color bodyColor, string name = "FacelessNPC")
		{
			GameObject gameObject = new GameObject(name);
			gameObject.transform.SetParent(parent.transform, worldPositionStays: false);
			gameObject.transform.position = localPos;
			GameObject gameObject2 = GameObject.CreatePrimitive(PrimitiveType.Capsule);
			gameObject2.name = "Body";
			gameObject2.transform.SetParent(gameObject.transform, worldPositionStays: false);
			gameObject2.transform.localPosition = new Vector3(0f, 0.85f, 0f);
			gameObject2.transform.localScale = new Vector3(0.55f, 0.85f, 0.55f);
			Renderer component = gameObject2.GetComponent<Renderer>();
			if (component != null)
			{
				component.material = MakeMaterial(bodyColor);
			}
			GameObject gameObject3 = GameObject.CreatePrimitive(PrimitiveType.Sphere);
			gameObject3.name = "Head";
			gameObject3.transform.SetParent(gameObject.transform, worldPositionStays: false);
			gameObject3.transform.localPosition = new Vector3(0f, 1.62f, 0f);
			gameObject3.transform.localScale = new Vector3(0.42f, 0.46f, 0.42f);
			Renderer component2 = gameObject3.GetComponent<Renderer>();
			if (component2 != null)
			{
				component2.material = MakeMaterial(new Color(0.92f, 0.92f, 0.88f));
			}
			return gameObject;
		}
	}
}
