using UnityEngine;

namespace Dawn.UI
{
	public class ChoicePanelReopenRunner : MonoBehaviour
	{
		private bool _pending;

		public void Reopen()
		{
			_pending = true;
		}

		private void Update()
		{
			if (_pending)
			{
				_pending = false;
				UIManager.Instance.OpenPanel<ChoicePanel>();
			}
		}
	}
}
