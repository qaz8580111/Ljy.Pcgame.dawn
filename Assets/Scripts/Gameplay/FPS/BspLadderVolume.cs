using System.Collections.Generic;
using UnityEngine;

namespace Dawn.Gameplay.FPS
{
    // Source brush bounds in this object's local space; never registered with physics or NavMesh.
    public sealed class BspLadderVolume : MonoBehaviour
    {
        internal static readonly List<BspLadderVolume> Active = new List<BspLadderVolume>();
        public Vector3 size;

        private void OnEnable() => Active.Add(this);
        private void OnDisable() => Active.Remove(this);

        private Vector3 LocalFoot(CharacterController controller) => transform.InverseTransformPoint(
            controller.transform.TransformPoint(controller.center - Vector3.up * (controller.height * 0.5f)));

        internal bool AtTop(CharacterController controller) => LocalFoot(controller).y >= size.y * 0.5f;

        internal bool TryClimb(CharacterController controller, Vector3 forward, bool attached, float verticalInput)
        {
            Vector3 foot = LocalFoot(controller);
            float reach = controller.radius + controller.skinWidth + 0.15f;
            float top = size.y * 0.5f;
            // +X is the vetted open side. Permit moving inward only during the top dismount.
            float innerEdge = attached && foot.y >= top && verticalInput > 0f ? -size.x * 0.5f - 0.25f : size.x * 0.5f;
            float ceiling = attached && verticalInput > 0f ? top + 0.95f : top + 0.08f;
            return Vector3.Dot(forward, transform.right) < -0.5f &&
                   foot.x >= innerEdge && foot.x <= size.x * 0.5f + reach &&
                   Mathf.Abs(foot.z) <= size.z * 0.5f && foot.y >= -top - 0.08f && foot.y < ceiling &&
                   !(verticalInput < 0f && foot.y <= -top + 0.06f) &&
                   (attached || verticalInput <= 0f || foot.y < top);
        }
    }
}
