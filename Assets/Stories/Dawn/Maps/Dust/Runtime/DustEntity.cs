using UnityEngine;

namespace DustPreview
{
    // 保留原始实体信息；不模拟原游戏的目标、门或脚本逻辑。
    [DisallowMultipleComponent]
    public sealed class DustEntity : MonoBehaviour
    {
        public string sourceClass;
        public string sourceModel;
        public Vector3 sourceOrigin;
        public bool hasSourceOrigin;
        public float sourceYaw;
        public string[] keys;
        public string[] values;
        public bool approximateTrigger;

        private void OnTriggerEnter(Collider other)
        {
            if (other.GetComponent<DustFlywalk>() != null)
                Debug.Log($"[Dust] 进入 {sourceClass}{(approximateTrigger ? "（占位范围）" : "")}", this);
        }

        private void OnDrawGizmosSelected()
        {
            var box = GetComponent<BoxCollider>();
            if (box == null || !box.isTrigger) return;
            var previous = Gizmos.matrix;
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = Color.yellow;
            Gizmos.DrawWireCube(box.center, box.size);
            Gizmos.matrix = previous;
        }
    }
}
