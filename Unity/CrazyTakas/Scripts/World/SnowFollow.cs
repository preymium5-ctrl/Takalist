using UnityEngine;

namespace CrazyTakas
{
    /// <summary>Keeps the snow particle volume centred on the camera.</summary>
    public class SnowFollow : MonoBehaviour
    {
        public Transform target;
        public Vector3 offset = new Vector3(0, 6f, 0);
        void LateUpdate()
        {
            if (target == null && Camera.main) target = Camera.main.transform;
            if (target) transform.position = target.position + offset;
        }
    }
}
