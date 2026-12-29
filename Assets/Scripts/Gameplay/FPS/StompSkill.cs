using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
	public class StompSkill : SkillBase
	{
		internal const float StompRadius = 4.5f;

		private const float StompDamage = 35f;

		private readonly ZombieEnemy _mother;

		public StompSkill(ZombieEnemy mother)
			: base("践踏", 8f, 0f)
		{
			_mother = mother;
		}

		protected override bool OnActivate()
		{
			if (_mother == null || _mother.IsHopping)
			{
				return false;
			}
			Vector3 position = _mother.transform.position;
			Collider[] array = Physics.OverlapSphere(position, 4.5f);
			bool flag = false;
			HashSet<IDamageable> hashSet = new HashSet<IDamageable>();
			Collider[] array2 = array;
			foreach (Collider collider in array2)
			{
				IDamageable componentInParent = collider.GetComponentInParent<IDamageable>();
				MercAIController mercAIController = componentInParent as MercAIController;
				Vector3 position2;
				if ((object)mercAIController != null && !mercAIController.IsDead)
				{
					position2 = mercAIController.transform.position;
				}
				else
				{
					FpsPlayerController fpsPlayerController = componentInParent as FpsPlayerController;
					if ((object)fpsPlayerController == null || fpsPlayerController.IsDead || fpsPlayerController.IsZombieForm || fpsPlayerController.IsRespawning)
					{
						continue;
					}
					position2 = fpsPlayerController.transform.position;
				}
				if (!(Vector3.Distance(position, position2) > 4.5f) && !(Mathf.Abs(position2.y - position.y) > 1.5f) && !BotPerception.WorldLineBlocked(position + Vector3.up, position2 + Vector3.up) && hashSet.Add(componentInParent))
				{
					MercAIController mercAIController2 = componentInParent as MercAIController;
					if ((object)mercAIController2 != null)
					{
						mercAIController2.TakeDamage(35f, collider.ClosestPoint(position), _mother);
					}
					else
					{
						componentInParent.TakeDamage(35f, collider.ClosestPoint(position));
					}
					flag = true;
				}
			}
			if (flag)
			{
				_mother.PlayStompShockwave();
			}
			return flag;
		}
	}
}
