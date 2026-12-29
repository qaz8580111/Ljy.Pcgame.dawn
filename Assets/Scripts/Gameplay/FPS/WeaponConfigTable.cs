using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public static class WeaponConfigTable
	{
		public const string ResourcePath = "Dawn/Weapons/Data/weapons";

		public static readonly string[] Columns = new string[47]
		{
			"weaponId", "displayName", "weaponKind", "throwKind", "viewPrefabResourcePath", "animatorControllerPath", "avatarPath", "gunMeshName", "dropModelLength", "baseDamage",
			"fireRate", "magazineSize", "maxReserveAmmo", "reloadTime", "fireMode", "burstCount", "isMelee", "meleeRange", "pelletCount", "spreadDeg",
			"ballisticType", "bulletSpeed", "gravityScale", "baseSpread", "moveSpread", "recoilVertical", "recoilHorizontal", "recoilRecovery", "damageFalloffStart", "damageFalloffEnd",
			"minDamageMultiplier", "headshotMultiplier", "limbMultiplier", "penetrationLevel", "enableADS", "adsFOV", "adsTime", "adsSpreadMultiplier", "adsMoveSpeedPenalty", "knockbackType",
			"knockbackForce", "airBorneMultiplier", "hitStopDuration", "hitSlowFactor", "hitSlowDuration", "cameraShakeDuration", "cameraShakeMagnitude"
		};

		private static Dictionary<string, Dictionary<string, string>> _rows;

		private static bool _loaded;

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetOnPlay()
		{
			Invalidate();
		}

		public static void Invalidate()
		{
			_rows = null;
			_loaded = false;
		}

		public static bool LoadFromCsvText(string csvText)
		{
			_rows = Parse(csvText);
			_loaded = true;
			if (_rows != null)
			{
				return _rows.Count > 0;
			}
			return false;
		}

		private static void EnsureLoaded()
		{
			if (!_loaded)
			{
				_loaded = true;
				TextAsset textAsset = null;
				try
				{
					textAsset = Resources.Load<TextAsset>("Dawn/Weapons/Data/weapons");
				}
				catch (Exception ex)
				{
					Debug.LogWarning("[WeaponConfigTable] 加载武器配置表格失败: " + ex.Message);
				}
				_rows = ((textAsset != null) ? Parse(DecodeCsvBytes(textAsset.bytes)) : null);
			}
		}

		public static string DecodeCsvBytes(byte[] bytes)
		{
			if (bytes == null || bytes.Length == 0)
			{
				return string.Empty;
			}
			int num = ((bytes.Length >= 3 && bytes[0] == 239 && bytes[1] == 187 && bytes[2] == 191) ? 3 : 0);
			try
			{
				return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(bytes, num, bytes.Length - num);
			}
			catch (DecoderFallbackException)
			{
			}
			catch (ArgumentException)
			{
			}
			try
			{
				return Encoding.GetEncoding(936).GetString(bytes);
			}
			catch (Exception)
			{
				return Encoding.UTF8.GetString(bytes, num, bytes.Length - num);
			}
		}

		public static bool TryGetRow(string weaponId, out Dictionary<string, string> row)
		{
			EnsureLoaded();
			row = null;
			if (_rows == null || string.IsNullOrEmpty(weaponId))
			{
				return false;
			}
			return _rows.TryGetValue(weaponId.Trim(), out row);
		}

		public static WeaponData BuildRuntimeData(WeaponData source, string weaponId)
		{
			if (source == null)
			{
				return null;
			}
			WeaponData weaponData = CloneData(source);
			ApplyTo(weaponData, weaponId);
			return weaponData;
		}

		public static void ApplyTo(WeaponData data, string weaponId)
		{
			if (data == null)
			{
				return;
			}
			EnsureLoaded();
			if (_rows == null || string.IsNullOrEmpty(weaponId) || !_rows.TryGetValue(weaponId.Trim(), out var value) || value == null)
			{
				return;
			}
			ApplyString(value, "weaponId", delegate(string v)
			{
				data.weaponId = v;
			});
			ApplyNonEmptyString(value, "displayName", delegate(string v)
			{
				data.displayName = v;
			});
			ApplyEnum(value, "weaponKind", delegate(WeaponKind v)
			{
				data.weaponKind = v;
			});
			ApplyEnum(value, "throwKind", delegate(ThrowableKind v)
			{
				data.throwKind = v;
			});
			ApplyString(value, "viewPrefabResourcePath", delegate(string v)
			{
				data.viewPrefabResourcePath = v;
			});
			ApplyString(value, "animatorControllerPath", delegate(string v)
			{
				data.animatorControllerPath = v;
			});
			ApplyString(value, "avatarPath", delegate(string v)
			{
				data.avatarPath = v;
			});
			ApplyString(value, "gunMeshName", delegate(string v)
			{
				data.gunMeshName = v;
			});
			ApplyFloat(value, "dropModelLength", delegate(float v)
			{
				data.dropModelLength = v;
			});
			ApplyFloat(value, "baseDamage", delegate(float v)
			{
				data.baseDamage = v;
			});
			ApplyFloat(value, "fireRate", delegate(float v)
			{
				data.fireRate = v;
			});
			ApplyInt(value, "magazineSize", delegate(int v)
			{
				data.magazineSize = v;
			});
			ApplyInt(value, "maxReserveAmmo", delegate(int v)
			{
				data.maxReserveAmmo = v;
			});
			ApplyFloat(value, "reloadTime", delegate(float v)
			{
				data.reloadTime = v;
			});
			ApplyEnum(value, "fireMode", delegate(FireMode v)
			{
				data.fireMode = v;
			});
			ApplyInt(value, "burstCount", delegate(int v)
			{
				data.burstCount = v;
			});
			ApplyBool(value, "isMelee", delegate(bool v)
			{
				data.isMelee = v;
			});
			ApplyFloat(value, "meleeRange", delegate(float v)
			{
				data.meleeRange = v;
			});
			ApplyInt(value, "pelletCount", delegate(int v)
			{
				data.pelletCount = v;
			});
			ApplyFloat(value, "spreadDeg", delegate(float v)
			{
				data.spreadDeg = v;
			});
			ApplyEnum(value, "ballisticType", delegate(BallisticType v)
			{
				data.ballisticType = v;
			});
			ApplyFloat(value, "bulletSpeed", delegate(float v)
			{
				data.bulletSpeed = v;
			});
			ApplyFloat(value, "gravityScale", delegate(float v)
			{
				data.gravityScale = v;
			});
			ApplyFloat(value, "baseSpread", delegate(float v)
			{
				data.baseSpread = v;
			});
			ApplyFloat(value, "moveSpread", delegate(float v)
			{
				data.moveSpread = v;
			});
			ApplyFloat(value, "recoilVertical", delegate(float v)
			{
				data.recoilVertical = v;
			});
			ApplyFloat(value, "recoilHorizontal", delegate(float v)
			{
				data.recoilHorizontal = v;
			});
			ApplyFloat(value, "recoilRecovery", delegate(float v)
			{
				data.recoilRecovery = v;
			});
			ApplyFloat(value, "damageFalloffStart", delegate(float v)
			{
				data.damageFalloffStart = v;
			});
			ApplyFloat(value, "damageFalloffEnd", delegate(float v)
			{
				data.damageFalloffEnd = v;
			});
			ApplyFloat(value, "minDamageMultiplier", delegate(float v)
			{
				data.minDamageMultiplier = v;
			});
			ApplyFloat(value, "headshotMultiplier", delegate(float v)
			{
				data.headshotMultiplier = v;
			});
			ApplyFloat(value, "limbMultiplier", delegate(float v)
			{
				data.limbMultiplier = v;
			});
			ApplyInt(value, "penetrationLevel", delegate(int v)
			{
				data.penetrationLevel = v;
			});
			ApplyBool(value, "enableADS", delegate(bool v)
			{
				data.enableADS = v;
			});
			ApplyFloat(value, "adsFOV", delegate(float v)
			{
				data.adsFOV = v;
			});
			ApplyFloat(value, "adsTime", delegate(float v)
			{
				data.adsTime = v;
			});
			ApplyFloat(value, "adsSpreadMultiplier", delegate(float v)
			{
				data.adsSpreadMultiplier = v;
			});
			ApplyFloat(value, "adsMoveSpeedPenalty", delegate(float v)
			{
				data.adsMoveSpeedPenalty = v;
			});
			ApplyEnum(value, "knockbackType", delegate(KnockbackType v)
			{
				data.knockbackType = v;
			});
			ApplyFloat(value, "knockbackForce", delegate(float v)
			{
				data.knockbackForce = v;
			});
			ApplyFloat(value, "airBorneMultiplier", delegate(float v)
			{
				data.airBorneMultiplier = v;
			});
			ApplyFloat(value, "hitStopDuration", delegate(float v)
			{
				data.hitStopDuration = v;
			});
			ApplyFloat(value, "hitSlowFactor", delegate(float v)
			{
				data.hitSlowFactor = v;
			});
			ApplyFloat(value, "hitSlowDuration", delegate(float v)
			{
				data.hitSlowDuration = v;
			});
			ApplyFloat(value, "cameraShakeDuration", delegate(float v)
			{
				if (data.cameraShake == null)
				{
					data.cameraShake = new CameraShakeData();
				}
				data.cameraShake.duration = v;
			});
			ApplyFloat(value, "cameraShakeMagnitude", delegate(float v)
			{
				if (data.cameraShake == null)
				{
					data.cameraShake = new CameraShakeData();
				}
				data.cameraShake.magnitude = v;
			});
		}

		private static Dictionary<string, Dictionary<string, string>> Parse(string text)
		{
			Dictionary<string, Dictionary<string, string>> dictionary = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
			if (string.IsNullOrEmpty(text))
			{
				return dictionary;
			}
			string[] array = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
			string[] array2 = null;
			for (int i = 0; i < array.Length; i++)
			{
				string text2 = array[i];
				if (text2.Length > 0 && text2[0] == '\ufeff')
				{
					text2 = text2.Substring(1);
				}
				if (string.IsNullOrWhiteSpace(text2) || text2.TrimStart().StartsWith("#", StringComparison.Ordinal))
				{
					continue;
				}
				List<string> list = ParseLine(text2);
				if (array2 == null)
				{
					array2 = new string[list.Count];
					for (int j = 0; j < list.Count; j++)
					{
						array2[j] = list[j].Trim();
					}
					continue;
				}
				Dictionary<string, string> dictionary2 = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
				for (int k = 0; k < array2.Length && k < list.Count; k++)
				{
					string text3 = array2[k];
					if (!string.IsNullOrEmpty(text3))
					{
						dictionary2[text3] = list[k].Trim();
					}
				}
				if (dictionary2.TryGetValue("weaponId", out var value) && !string.IsNullOrEmpty(value))
				{
					dictionary[value] = dictionary2;
				}
			}
			return dictionary;
		}

		private static List<string> ParseLine(string line)
		{
			List<string> list = new List<string>(Columns.Length);
			StringBuilder stringBuilder = new StringBuilder(32);
			bool flag = false;
			for (int i = 0; i < line.Length; i++)
			{
				char c = line[i];
				if (flag)
				{
					if (c == '"')
					{
						if (i + 1 < line.Length && line[i + 1] == '"')
						{
							stringBuilder.Append('"');
							i++;
						}
						else
						{
							flag = false;
						}
					}
					else
					{
						stringBuilder.Append(c);
					}
					continue;
				}
				switch (c)
				{
				case '"':
					flag = true;
					break;
				case ',':
					list.Add(stringBuilder.ToString());
					stringBuilder.Length = 0;
					break;
				default:
					stringBuilder.Append(c);
					break;
				}
			}
			list.Add(stringBuilder.ToString());
			return list;
		}

		private static bool TryGetValue(Dictionary<string, string> row, string key, out string value)
		{
			value = null;
			if (row.TryGetValue(key, out value))
			{
				return !string.IsNullOrEmpty(value);
			}
			return false;
		}

		private static void ApplyString(Dictionary<string, string> row, string key, Action<string> setter)
		{
			if (row.TryGetValue(key, out var value))
			{
				setter(value ?? string.Empty);
			}
		}

		private static void ApplyNonEmptyString(Dictionary<string, string> row, string key, Action<string> setter)
		{
			if (TryGetValue(row, key, out var value))
			{
				setter(value);
			}
		}

		private static void ApplyFloat(Dictionary<string, string> row, string key, Action<float> setter)
		{
			if (TryGetValue(row, key, out var value))
			{
				if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var result))
				{
					setter(result);
					return;
				}
				Debug.LogWarning("[WeaponConfigTable] 字段 " + key + " 数值无效: \"" + value + "\"（已保持资产原值）");
			}
		}

		private static void ApplyInt(Dictionary<string, string> row, string key, Action<int> setter)
		{
			if (TryGetValue(row, key, out var value))
			{
				if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
				{
					setter(result);
					return;
				}
				Debug.LogWarning("[WeaponConfigTable] 字段 " + key + " 整数无效: \"" + value + "\"（已保持资产原值）");
			}
		}

		private static void ApplyBool(Dictionary<string, string> row, string key, Action<bool> setter)
		{
			if (TryGetValue(row, key, out var value))
			{
				switch (value.Trim().ToLowerInvariant())
				{
				case "1":
				case "true":
				case "yes":
				case "on":
				case "是":
					setter(obj: true);
					return;
				case "0":
				case "false":
				case "no":
				case "off":
				case "否":
					setter(obj: false);
					return;
				}
				Debug.LogWarning("[WeaponConfigTable] 字段 " + key + " 布尔值无效: \"" + value + "\"（应为 1/0 或 true/false）");
			}
		}

		private static void ApplyEnum<TEnum>(Dictionary<string, string> row, string key, Action<TEnum> setter) where TEnum : struct, Enum
		{
			if (TryGetValue(row, key, out var value))
			{
				if (Enum.TryParse<TEnum>(value, ignoreCase: true, out var result))
				{
					setter(result);
					return;
				}
				Debug.LogWarning("[WeaponConfigTable] 字段 " + key + " 枚举值无效: \"" + value + "\"（可选值: " + string.Join("/", Enum.GetNames(typeof(TEnum))) + "）");
			}
		}

		private static WeaponData CloneData(WeaponData s)
		{
			WeaponData weaponData = ScriptableObject.CreateInstance<WeaponData>();
			weaponData.name = s.name;
			weaponData.weaponId = s.weaponId;
			weaponData.displayName = s.displayName;
			weaponData.weaponKind = s.weaponKind;
			weaponData.throwKind = s.throwKind;
			weaponData.worldPrefab = s.worldPrefab;
			weaponData.viewPrefab = s.viewPrefab;
			weaponData.weaponIcon = s.weaponIcon;
			weaponData.description = s.description;
			weaponData.viewPrefabResourcePath = s.viewPrefabResourcePath;
			weaponData.animatorControllerPath = s.animatorControllerPath;
			weaponData.avatarPath = s.avatarPath;
			weaponData.gunMeshName = s.gunMeshName;
			weaponData.dropModelLength = s.dropModelLength;
			weaponData.baseDamage = s.baseDamage;
			weaponData.fireRate = s.fireRate;
			weaponData.magazineSize = s.magazineSize;
			weaponData.maxReserveAmmo = s.maxReserveAmmo;
			weaponData.reloadTime = s.reloadTime;
			weaponData.fireMode = s.fireMode;
			weaponData.burstCount = s.burstCount;
			weaponData.isMelee = s.isMelee;
			weaponData.meleeRange = s.meleeRange;
			weaponData.pelletCount = s.pelletCount;
			weaponData.spreadDeg = s.spreadDeg;
			weaponData.ballisticType = s.ballisticType;
			weaponData.bulletSpeed = s.bulletSpeed;
			weaponData.gravityScale = s.gravityScale;
			weaponData.baseSpread = s.baseSpread;
			weaponData.moveSpread = s.moveSpread;
			weaponData.recoilVertical = s.recoilVertical;
			weaponData.recoilHorizontal = s.recoilHorizontal;
			weaponData.recoilRecovery = s.recoilRecovery;
			weaponData.damageFalloffStart = s.damageFalloffStart;
			weaponData.damageFalloffEnd = s.damageFalloffEnd;
			weaponData.minDamageMultiplier = s.minDamageMultiplier;
			weaponData.headshotMultiplier = s.headshotMultiplier;
			weaponData.limbMultiplier = s.limbMultiplier;
			weaponData.penetrationLevel = s.penetrationLevel;
			weaponData.enableADS = s.enableADS;
			weaponData.adsFOV = s.adsFOV;
			weaponData.adsTime = s.adsTime;
			weaponData.adsSpreadMultiplier = s.adsSpreadMultiplier;
			weaponData.adsMoveSpeedPenalty = s.adsMoveSpeedPenalty;
			weaponData.knockbackType = s.knockbackType;
			weaponData.knockbackForce = s.knockbackForce;
			weaponData.airBorneMultiplier = s.airBorneMultiplier;
			weaponData.hitStopDuration = s.hitStopDuration;
			weaponData.hitSlowFactor = s.hitSlowFactor;
			weaponData.hitSlowDuration = s.hitSlowDuration;
			weaponData.fireSound = s.fireSound;
			weaponData.reloadSound = s.reloadSound;
			weaponData.muzzleFlashPrefab = s.muzzleFlashPrefab;
			weaponData.hitEffectPrefab = s.hitEffectPrefab;
			if (s.cameraShake != null)
			{
				weaponData.cameraShake = new CameraShakeData
				{
					duration = s.cameraShake.duration,
					magnitude = s.cameraShake.magnitude
				};
			}
			weaponData.bulletEffect = s.bulletEffect;
			weaponData.skillData = s.skillData;
			weaponData.attachments = s.attachments;
			return weaponData;
		}
	}
}
