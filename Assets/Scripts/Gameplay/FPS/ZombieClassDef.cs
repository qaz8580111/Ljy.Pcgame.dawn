using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public readonly struct ZombieClassDef
	{
		public readonly ZombieClassId id;

		public readonly string name;

		public readonly string modelPath;

		public readonly float hpMul;

		public readonly float speedMul;

		public readonly float damageMul;

		public readonly float jumpMul;

		public readonly float defenseMul;

		public readonly float scale;

		public readonly Color tint;

		public readonly int weight;

		public ZombieClassDef(ZombieClassId id, string name, float hpMul, float speedMul, float damageMul, float scale, Color tint, int weight, string modelPath = "", float jumpMul = 1f, float defenseMul = 1f)
		{
			this.modelPath = modelPath;
			this.id = id;
			this.name = name;
			this.hpMul = hpMul;
			this.speedMul = speedMul;
			this.damageMul = damageMul;
			this.jumpMul = jumpMul;
			this.defenseMul = defenseMul;
			this.scale = scale;
			this.tint = tint;
			this.weight = weight;
		}
	}
}
