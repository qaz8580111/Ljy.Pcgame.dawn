using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class SquadCoordinator : MonoBehaviour
	{
		public enum Role
		{
			Assault,
			Guardian,
			Scout
		}

		private BiochemicalMatchBase _match;

		private readonly Dictionary<MercAIController, Role> _roles = new Dictionary<MercAIController, Role>();

		private bool _wasInfected;

		private float _tickTimer;

		private const float RetickInterval = 0.5f;

		public ZombieEnemy FocusTarget { get; private set; }

		public bool RegroupActive { get; private set; }

		public Vector3 RegroupPoint { get; private set; }

		public bool InfectionStarted { get; private set; }

		public Vector3 GuardAnchor { get; private set; }

		public void Init(BiochemicalMatchBase match)
		{
			_match = match;
		}

		public void AssignRole(MercAIController merc, int serial)
		{
			int num = serial % 10;
			Role value = ((num >= 5) ? ((num < 8) ? Role.Guardian : Role.Scout) : Role.Assault);
			_roles[merc] = value;
		}

		public Role GetRole(MercAIController merc)
		{
			if (!_roles.TryGetValue(merc, out var value))
			{
				return Role.Assault;
			}
			return value;
		}

		public void Unassign(MercAIController merc)
		{
			_roles.Remove(merc);
		}

		private void ReshuffleRolesAfterInfection()
		{
			List<MercAIController> list = new List<MercAIController>();
			if (_match != null)
			{
				IReadOnlyList<MercAIController> mercs = _match.Mercs;
				for (int i = 0; i < mercs.Count; i++)
				{
					MercAIController mercAIController = mercs[i];
					if (!(mercAIController == null) && !mercAIController.IsDead)
					{
						list.Add(mercAIController);
					}
				}
			}
			_roles.Clear();
			for (int num = list.Count - 1; num > 0; num--)
			{
				int num2 = Random.Range(0, num + 1);
				int index = num;
				List<MercAIController> list2 = list;
				int index2 = num2;
				MercAIController mercAIController2 = list[num2];
				MercAIController mercAIController3 = list[num];
				MercAIController mercAIController5 = (list[index] = mercAIController2);
				mercAIController5 = (list2[index2] = mercAIController3);
			}
			for (int j = 0; j < list.Count; j++)
			{
				int num3 = j % 10;
				_roles[list[j]] = ((num3 >= 5) ? ((num3 < 8) ? Role.Guardian : Role.Scout) : Role.Assault);
			}
		}

		private void Update()
		{
			_tickTimer -= Time.deltaTime;
			if (_tickTimer > 0f)
			{
				return;
			}
			_tickTimer = 0.5f;
			if (_match == null)
			{
				return;
			}
			IReadOnlyList<ZombieEnemy> zombies = _match.Zombies;
			FpsPlayerController instance = FpsPlayerController.Instance;
			InfectionStarted = !_match.InWarmup && !_match.IsEnded;
			if (InfectionStarted && !_wasInfected)
			{
				ReshuffleRolesAfterInfection();
			}
			_wasInfected = InfectionStarted;
			if (instance != null && !instance.IsDead)
			{
				GuardAnchor = instance.transform.position;
			}
			ZombieEnemy focusTarget = null;
			float num = float.MaxValue;
			float num2 = -1f;
			for (int i = 0; i < zombies.Count; i++)
			{
				ZombieEnemy zombieEnemy = zombies[i];
				if (!(zombieEnemy == null) && !zombieEnemy.IsDead)
				{
					float num3 = ((instance != null) ? Vector3.Distance(zombieEnemy.transform.position, instance.transform.position) : Vector3.Distance(zombieEnemy.transform.position, base.transform.position));
					float num4 = (float)zombieEnemy.MercKills * 100f + zombieEnemy.PlayerDamageDealt;
					if (num3 < num - 2f || (Mathf.Abs(num3 - num) <= 2f && num4 > num2))
					{
						num = num3;
						num2 = num4;
						focusTarget = zombieEnemy;
					}
				}
			}
			FocusTarget = focusTarget;
			int aliveMercs = _match.AliveMercs;
			RegroupActive = InfectionStarted && aliveMercs <= 4 && instance != null && !instance.IsDead;
			if (RegroupActive)
			{
				RegroupPoint = instance.transform.position;
			}
		}
	}
}
