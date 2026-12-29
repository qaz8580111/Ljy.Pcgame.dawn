using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public static class FpsWeaponFactory
	{
		private const string DataResourceRoot = "Dawn/Weapons/Data/";

		private static readonly Dictionary<string, WeaponData> RuntimeDataCache = new Dictionary<string, WeaponData>(16);

		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetRuntimeDataCache()
		{
			RuntimeDataCache.Clear();
			WeaponConfigTable.Invalidate();
		}

		public static void ClearRuntimeCache()
		{
			RuntimeDataCache.Clear();
			WeaponConfigTable.Invalidate();
		}

		public static WeaponData LoadData(string id)
		{
			if (RuntimeDataCache.TryGetValue(id, out var value) && value != null)
			{
				return value;
			}
			WeaponData weaponData = null;
			try
			{
				weaponData = Resources.Load<WeaponData>("Dawn/Weapons/Data/" + id);
			}
			catch (Exception ex)
			{
				Debug.LogWarning("[FpsWeaponFactory] 加载武器数据失败: " + id + " / " + ex.Message);
			}
			if (weaponData == null)
			{
				weaponData = WeaponDefaults.Create(id);
			}
			WeaponData weaponData2 = WeaponConfigTable.BuildRuntimeData(weaponData, id);
			RuntimeDataCache[id] = weaponData2;
			return weaponData2;
		}

		public static WeaponBase CreateById(string id)
		{
			return new WeaponBase(LoadData(id));
		}

		public static WeaponBase CreateAk47()
		{
			return CreateById("AK47");
		}

		public static WeaponBase CreateDesert()
		{
			return CreateById("DESERT");
		}

		public static WeaponBase CreateMp5()
		{
			return CreateById("MP5");
		}

		public static WeaponBase CreateM3()
		{
			return CreateById("M3");
		}

		public static WeaponBase CreateAwp()
		{
			return CreateById("AWP");
		}

		public static WeaponBase CreateM60()
		{
			return CreateById("M60");
		}

		public static WeaponBase CreateKnife()
		{
			return CreateById("Knife");
		}

		public static WeaponBase CreateRandomPrimary(string excludeName)
		{
			string[] array = new string[5] { "AK47", "MP5", "M3", "AWP", "M60" };
			List<WeaponBase> list = new List<WeaponBase>(array.Length);
			for (int i = 0; i < array.Length; i++)
			{
				WeaponBase weaponBase = CreateById(array[i]);
				if (weaponBase.Name != excludeName)
				{
					list.Add(weaponBase);
				}
			}
			if (list.Count == 0)
			{
				return CreateAk47();
			}
			return list[UnityEngine.Random.Range(0, list.Count)];
		}

		public static WeaponBase CreateFrag(int count)
		{
			return new WeaponBase(LoadData("Throwable_Frag"), count);
		}

		public static WeaponBase CreateFlash(int count)
		{
			return new WeaponBase(LoadData("Throwable_Flash"), count);
		}

		public static WeaponBase CreateSmoke(int count)
		{
			return new WeaponBase(LoadData("Throwable_Smoke"), count);
		}

		public static WeaponBase CreateMolotov(int count)
		{
			return new WeaponBase(LoadData("Throwable_Molotov"), count);
		}
	}
}
