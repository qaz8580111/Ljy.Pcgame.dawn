using System.Collections.Generic;
using Dawn.Core;
using UnityEngine;

namespace Dawn.Story
{
	public class StoryFlags
	{
		private readonly HashSet<string> _flags = new HashSet<string>();

		public static StoryFlags Instance { get; private set; }

		public int Count => _flags.Count;

		public StoryFlags()
		{
			Instance = this;
		}

		public void ResetAll()
		{
			_flags.Clear();
			Debug.Log("[StoryFlags] 全部 flag 已重置");
		}

		public void SetFlag(string id)
		{
			if (!string.IsNullOrEmpty(id) && _flags.Add(id))
			{
				Debug.Log("[StoryFlags] + " + id);
				EventBus.Publish(new OnFlagSetEvent
				{
					flagId = id
				});
			}
		}

		public bool Has(string id)
		{
			if (!string.IsNullOrEmpty(id))
			{
				return _flags.Contains(id);
			}
			return false;
		}

		public bool HasAll(List<string> ids)
		{
			if (ids == null || ids.Count == 0)
			{
				return true;
			}
			foreach (string id in ids)
			{
				if (!_flags.Contains(id))
				{
					return false;
				}
			}
			return true;
		}
	}
}
