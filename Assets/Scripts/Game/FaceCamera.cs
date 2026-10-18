using UnityEngine;

namespace MRD.Game
{
    /// <summary>오오라의 빛 구슬 같은 평면이 항상 카메라를 바라보게 한다.</summary>
    public class FaceCamera : MonoBehaviour
    {
        private void LateUpdate()
        {
            var cam = Camera.main;
            if (cam != null) transform.rotation = cam.transform.rotation;
        }
    }
}
