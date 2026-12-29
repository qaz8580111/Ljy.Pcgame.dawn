using System;
using System.Collections;
using System.Collections.Generic;
using Dawn.Core;
using Dawn.Gameplay.FPS;
using UnityEngine;

namespace Dawn.Story
{
	public class StoryManager : MonoBehaviour
	{
		private static StoryManager _instance;

		private NovelData _currentNovel;

		private int _currentActIndex = -1;

		private int _currentNodeIndex = -1;

		private bool _isPlaying;

		private string _waitingForTrigger;

		private bool _waitingForChoice;

		private int _chosenOptionIndex = -1;

		private int _pendingJumpActIndex = -1;

		private StoryFlags _storyFlags;

		private readonly HashSet<string> _goalMetTriggers = new HashSet<string>();

		private ActNode _activeGoalNode;

		private Action _unsubInteract;

		private Action _unsubTrigger;

		private Action _unsubSceneLoaded;

		private Action _unsubChoiceMade;

		private Action _unsubDocClosed;

		private bool _documentOpen;

		internal bool DialogueAdvanceSignal;

		internal bool PlayerInputSignal;

		internal bool SceneLoadedSignal;

		internal bool CutsceneEndSignal;

		internal bool ChoiceMadeSignal;

		internal bool DocumentClosedSignal;

		public static StoryManager Instance
		{
			get
			{
				if (_instance == null)
				{
					_instance = UnityEngine.Object.FindObjectOfType<StoryManager>();
				}
				return _instance;
			}
		}

		public StoryFlags Flags => _storyFlags ?? (_storyFlags = new StoryFlags());

		public bool IsWaitingForChoice => _waitingForChoice;

		public NovelData CurrentNovel => _currentNovel;

		public int CurrentActIndex => _currentActIndex;

		public int CurrentNodeIndex => _currentNodeIndex;

		public bool IsPlaying => _isPlaying;

		private void Awake()
		{
			if (_instance != null && _instance != this)
			{
				UnityEngine.Object.Destroy(base.gameObject);
				return;
			}
			_instance = this;
			UnityEngine.Object.DontDestroyOnLoad(base.gameObject);
			_unsubInteract = EventBus.Subscribe<OnPlayerInteractEvent>(OnPlayerInteract);
			_unsubTrigger = EventBus.Subscribe<OnPlayerTriggerEvent>(OnTriggerActivated);
			_unsubSceneLoaded = EventBus.Subscribe<OnSceneLoadedEvent>(delegate
			{
				SceneLoadedSignal = true;
			});
			_unsubChoiceMade = EventBus.Subscribe<OnChoiceMadeEvent>(OnChoiceMade);
			_unsubDocClosed = EventBus.Subscribe<OnDocumentClosedEvent>(delegate
			{
				DocumentClosedSignal = true;
			});
		}

		private void OnDestroy()
		{
			_unsubInteract?.Invoke();
			_unsubTrigger?.Invoke();
			_unsubSceneLoaded?.Invoke();
			_unsubChoiceMade?.Invoke();
			_unsubDocClosed?.Invoke();
		}

		public void SetNovel(NovelData novelData)
		{
			_currentNovel = novelData;
			_currentActIndex = -1;
			_currentNodeIndex = -1;
			if (_storyFlags == null)
			{
				_storyFlags = new StoryFlags();
			}
			else
			{
				_storyFlags.ResetAll();
			}
			Debug.Log($"[StoryManager] 载入小说: {novelData.title}，共 {novelData.acts.Count} 幕，{novelData.evidences?.Count ?? 0} 件证物");
		}

		public void StartPlay()
		{
			if (_currentNovel == null || _currentNovel.acts.Count == 0)
			{
				Debug.LogError("[StoryManager] 没有可播放的小说数据");
				return;
			}
			_isPlaying = true;
			StartCoroutine(PlayActRoutine(0));
		}

		public void SkipCurrentNode()
		{
			StopAllCoroutines();
			_currentNodeIndex++;
			ActData actData = _currentNovel?.acts[_currentActIndex];
			if (actData != null && _currentNodeIndex < actData.nodes.Count)
			{
				StartCoroutine(ExecuteNodeRoutine(actData.nodes[_currentNodeIndex]));
			}
		}

		public void ActivateTrigger(string triggerId)
		{
			EventBus.Publish(new OnPlayerTriggerEvent
			{
				triggerId = triggerId
			});
		}

		private IEnumerator PlayActRoutine(int actIndex)
		{
			if (_currentNovel == null || actIndex >= _currentNovel.acts.Count)
			{
				_isPlaying = false;
				EventBus.Publish(new OnStoryEndEvent());
				yield break;
			}
			_currentActIndex = actIndex;
			ActData act = _currentNovel.acts[actIndex];
			EventBus.Publish(new OnActChangedEvent
			{
				actIndex = actIndex,
				actId = act.id,
				actTitle = act.title
			});
			Debug.Log($"[StoryManager] 开始第 {actIndex + 1} 幕: {act.title}");
			if (!string.IsNullOrEmpty(act.targetSceneName))
			{
				string sceneName = act.targetSceneName;
				string text = FpsRoomConfig.ResolveSceneOverride(act.targetSceneName);
				if (!string.IsNullOrEmpty(text))
				{
					sceneName = text;
				}
				OnSceneLoadRequestEvent onSceneLoadRequestEvent = new OnSceneLoadRequestEvent
				{
					sceneName = sceneName
				};
				if (act.spawn != null)
				{
					onSceneLoadRequestEvent.useSpawn = true;
					onSceneLoadRequestEvent.spawnX = act.spawn.x;
					onSceneLoadRequestEvent.spawnY = act.spawn.y;
					onSceneLoadRequestEvent.spawnZ = act.spawn.z;
					onSceneLoadRequestEvent.spawnYaw = act.spawn.yaw;
				}
				EventBus.Publish(onSceneLoadRequestEvent);
				yield return new WaitUntil(() => SceneLoadedSignal);
				SceneLoadedSignal = false;
			}
			_currentNodeIndex = -1;
			foreach (ActNode node in act.nodes)
			{
				_currentNodeIndex++;
				yield return ExecuteNodeRoutine(node);
				if (!string.IsNullOrEmpty(node.waitForTriggerAfter))
				{
					_waitingForTrigger = node.waitForTriggerAfter;
					yield return new WaitUntil(() => _waitingForTrigger == null);
				}
			}
			EventBus.Publish(new OnActCompletedEvent
			{
				actIndex = actIndex,
				actId = act.id
			});
			if (_pendingJumpActIndex >= 0)
			{
				int target = _pendingJumpActIndex;
				_pendingJumpActIndex = -1;
				Debug.Log($"[StoryManager] 分支跳转 → 第 {target + 1} 幕");
				yield return new WaitForSeconds(0.5f);
				StartCoroutine(PlayActRoutine(target));
			}
			else
			{
				yield return new WaitForSeconds(0.5f);
				StartCoroutine(PlayActRoutine(actIndex + 1));
			}
		}

		private IEnumerator ExecuteNodeRoutine(ActNode node)
		{
			if (node.requireFlags != null && node.requireFlags.Count > 0 && !Flags.HasAll(node.requireFlags))
			{
				Debug.Log($"[StoryManager] 节点 {node.nodeType} requireFlags 未满足 —— 静默跳过");
				yield break;
			}
			EventBus.Publish(new OnNodeStartEvent
			{
				nodeType = node.nodeType,
				nodeIndex = _currentNodeIndex
			});
			switch (node.nodeType)
			{
			case NodeType.Dialogue:
			{
				float duration = ((!(node.waitDuration > 0f)) ? (string.IsNullOrEmpty(node.text) ? 0f : ((float)node.text.Length / Mathf.Max(GameConfig.Instance.dialogueTypingSpeed, 1f) + 0.5f)) : node.waitDuration);
				EventBus.Publish(new OnDialogueStartEvent
				{
					speakerId = node.speakerId,
					speakerName = node.speakerName,
					text = node.text,
					duration = duration,
					style = node.style
				});
				if (node.style == "document")
				{
					_documentOpen = true;
					yield return new WaitUntil(() => DocumentClosedSignal);
					DocumentClosedSignal = false;
					_documentOpen = false;
				}
				else
				{
					yield return new WaitUntil(() => DialogueAdvanceSignal);
					DialogueAdvanceSignal = false;
				}
				break;
			}
			case NodeType.Narration:
			{
				float num = ((!(node.waitDuration > 0f)) ? (string.IsNullOrEmpty(node.text) ? 2f : ((float)node.text.Length / Mathf.Max(GameConfig.Instance.narrationTypingSpeed, 1f) + 1.5f)) : node.waitDuration);
				EventBus.Publish(new OnNarrationEvent
				{
					text = node.text,
					duration = num,
					isClosing = false,
					style = node.style
				});
				if (node.style == "document")
				{
					_documentOpen = true;
					yield return new WaitUntil(() => DocumentClosedSignal);
					DocumentClosedSignal = false;
					_documentOpen = false;
				}
				else
				{
					yield return new WaitForSeconds(num);
				}
				break;
			}
			case NodeType.Trigger:
				_waitingForTrigger = node.triggerId;
				EventBus.Publish(new OnTriggerActivationEvent
				{
					triggerId = node.triggerId,
					parameters = node.triggerParams
				});
				yield return new WaitUntil(() => _waitingForTrigger == null);
				break;
			case NodeType.Cutscene:
				EventBus.Publish(new OnCutsceneStartEvent
				{
					assetName = node.cutsceneAssetName
				});
				yield return new WaitUntil(() => CutsceneEndSignal);
				CutsceneEndSignal = false;
				break;
			case NodeType.Wait:
				yield return new WaitForSeconds(Mathf.Max(0f, node.waitDuration));
				break;
			case NodeType.WaitInput:
				EventBus.Publish(new OnNarrationEvent
				{
					text = "按 E 继续...",
					duration = 999f
				});
				yield return new WaitUntil(() => PlayerInputSignal);
				PlayerInputSignal = false;
				break;
			case NodeType.Choice:
			{
				_waitingForChoice = true;
				_chosenOptionIndex = -1;
				EventBus.Publish(new OnChoiceStartEvent
				{
					prompt = node.prompt,
					options = (node.choices ?? new List<ChoiceOption>())
				});
				yield return new WaitUntil(() => !_waitingForChoice);
				ChoiceMadeSignal = false;
				if (_chosenOptionIndex < 0 || node.choices == null || _chosenOptionIndex >= node.choices.Count)
				{
					break;
				}
				string gotoActId = node.choices[_chosenOptionIndex].gotoActId;
				if (!string.IsNullOrEmpty(gotoActId))
				{
					_pendingJumpActIndex = FindActIndex(gotoActId);
					if (_pendingJumpActIndex < 0)
					{
						Debug.LogError("[StoryManager] Choice 跳转目标幕 '" + gotoActId + "' 不存在 —— 顺序继续");
					}
				}
				break;
			}
			case NodeType.Goal:
				yield return GoalWaitRoutine(node);
				break;
			}
			EventBus.Publish(new OnNodeEndEvent
			{
				nodeType = node.nodeType,
				nodeIndex = _currentNodeIndex
			});
		}

		private IEnumerator GoalWaitRoutine(ActNode node)
		{
			if (node.requiredTriggers == null || node.requiredTriggers.Count == 0)
			{
				Debug.LogWarning("[StoryManager] Goal 节点没有 requiredTriggers —— 直接跳过");
				yield break;
			}
			int num = ((node.minCount > 0) ? Mathf.Min(node.minCount, node.requiredTriggers.Count) : node.requiredTriggers.Count);
			_goalMetTriggers.Clear();
			_activeGoalNode = node;
			if (_currentNovel?.evidences != null && StoryFlags.Instance != null)
			{
				foreach (EvidenceData evidence in _currentNovel.evidences)
				{
					if (evidence != null && node.requiredTriggers.Contains(evidence.id) && !string.IsNullOrEmpty(evidence.flagId) && StoryFlags.Instance.Has(evidence.flagId))
					{
						_goalMetTriggers.Add(evidence.id);
					}
				}
				if (_goalMetTriggers.Count > 0)
				{
					Debug.Log($"[StoryManager] Goal 预填 {_goalMetTriggers.Count} 个跨幕已收集证物");
				}
			}
			foreach (string requiredTrigger in node.requiredTriggers)
			{
				EventBus.Publish(new OnTriggerActivationEvent
				{
					triggerId = requiredTrigger,
					parameters = "goal"
				});
			}
			bool flag = _goalMetTriggers.Count >= num;
			EventBus.Publish(new OnGoalProgressEvent
			{
				met = _goalMetTriggers.Count,
				required = num,
				hintText = node.hintText,
				completed = flag
			});
			if (flag)
			{
				Debug.Log("[StoryManager] Goal 预填后即达标 ✓ —— 剧情继续推进");
				_activeGoalNode = null;
				yield break;
			}
			Debug.Log(string.Format("[StoryManager] Goal 挂起：等待 {0}/{1} 个触发器（{2}）", num, node.requiredTriggers.Count, string.Join(", ", node.requiredTriggers)));
			yield return new WaitUntil(() => _activeGoalNode == null);
		}

		private void CountGoalTrigger(string triggerId)
		{
			if (_activeGoalNode != null && _activeGoalNode.requiredTriggers != null && _activeGoalNode.requiredTriggers.Contains(triggerId) && _goalMetTriggers.Add(triggerId))
			{
				int num = ((_activeGoalNode.minCount > 0) ? Mathf.Min(_activeGoalNode.minCount, _activeGoalNode.requiredTriggers.Count) : _activeGoalNode.requiredTriggers.Count);
				bool flag = _goalMetTriggers.Count >= num;
				EventBus.Publish(new OnGoalProgressEvent
				{
					met = _goalMetTriggers.Count,
					required = num,
					hintText = _activeGoalNode.hintText,
					completed = flag
				});
				Debug.Log($"[StoryManager] Goal 进度 {_goalMetTriggers.Count}/{num}（+{triggerId}）");
				if (flag)
				{
					Debug.Log("[StoryManager] Goal 达成 ✓ —— 剧情继续推进");
					_activeGoalNode = null;
				}
			}
		}

		private void OnChoiceMade(OnChoiceMadeEvent e)
		{
			_chosenOptionIndex = e.optionIndex;
			_waitingForChoice = false;
		}

		private int FindActIndex(string actId)
		{
			if (_currentNovel == null || string.IsNullOrEmpty(actId))
			{
				return -1;
			}
			for (int i = 0; i < _currentNovel.acts.Count; i++)
			{
				if (_currentNovel.acts[i].id == actId)
				{
					return i;
				}
			}
			return -1;
		}

		private void OnPlayerInteract(OnPlayerInteractEvent e)
		{
			if (!_documentOpen)
			{
				PlayerInputSignal = true;
				DialogueAdvanceSignal = true;
			}
		}

		private void OnTriggerActivated(OnPlayerTriggerEvent e)
		{
			if (_waitingForTrigger == e.triggerId)
			{
				_waitingForTrigger = null;
			}
			CountGoalTrigger(e.triggerId);
		}
	}
}
