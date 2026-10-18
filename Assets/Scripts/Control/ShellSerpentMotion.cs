using UnityEngine;

namespace MRD.Control
{
    /// <summary>
    /// 현무 등딱지에 감긴 뱀을 살아 움직이게 한다. 모델에 심어 둔 뱀 뼈(SnakeBase -> SnakeMid -> SnakeTip)를
    /// 뿌리부터 머리 쪽으로 한 박자씩 늦게 좌우로 흔들어 물결처럼 꿈틀대고, 머리는 주변을 살피듯 끄덕인다.
    /// 거북이가 걷든 멈춰 있든 항상 움직인다. 뼈 이름이 없으면(다른 모델) 아무것도 하지 않는다.
    /// </summary>
    public class ShellSerpentMotion : MonoBehaviour
    {
        [SerializeField] private float swayPeriod = 3.2f;
        // 마디마다 회전이 누적되므로(뿌리가 돌면 자식도 같이 돈다) 각 마디는 작게 잡는다.
        [SerializeField] private float baseSway = 6f;
        [SerializeField] private float midSway = 9f;
        [SerializeField] private float tipSway = 14f;
        [SerializeField] private float tipNod = 9f;
        [SerializeField] private float lag = 0.8f; // 마디마다 늦게 따라오는 정도 (라디안)

        private Transform _base, _mid, _tip;
        private Quaternion _baseRest, _midRest, _tipRest;
        private float _time;

        /// <summary>뱀 뼈가 있는 모델인지 (있으면 이 컴포넌트를 붙인다).</summary>
        public static bool HasSerpent(Transform visual) => FindDeep(visual, "SnakeBase") != null;

        public void Initialize(Transform visual)
        {
            _base = FindDeep(visual, "SnakeBase");
            _mid = FindDeep(visual, "SnakeMid");
            _tip = FindDeep(visual, "SnakeTip");
            if (_base != null) _baseRest = _base.localRotation;
            if (_mid != null) _midRest = _mid.localRotation;
            if (_tip != null) _tipRest = _tip.localRotation;
            _time = Random.Range(0f, 10f);
        }

        private void LateUpdate() => Tick(Time.deltaTime);

        /// <summary>LateUpdate와 검증 코드에서 같은 계산을 쓴다.</summary>
        public void Tick(float deltaTime)
        {
            if (_base == null) return;
            _time += deltaTime;
            float w = _time * Mathf.PI * 2f / swayPeriod;
            var up = Vector3.up;
            var right = transform.right;

            // 뿌리(부모)부터 돌려야 자식의 회전 축이 맞는다.
            Set(_base, _baseRest, Quaternion.AngleAxis(Mathf.Sin(w) * baseSway, up));
            Set(_mid, _midRest, Quaternion.AngleAxis(Mathf.Sin(w - lag) * midSway, up));
            Set(_tip, _tipRest, Quaternion.AngleAxis(Mathf.Sin(w - lag * 2f) * tipSway, up)
                                * Quaternion.AngleAxis(Mathf.Sin(w * 1.7f) * tipNod, right));
        }

        private static void Set(Transform bone, Quaternion rest, Quaternion worldOffset)
        {
            if (bone == null) return;
            var parentRotation = bone.parent != null ? bone.parent.rotation : Quaternion.identity;
            bone.localRotation = Quaternion.Inverse(parentRotation) * worldOffset * parentRotation * rest;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>())
                if (t.name == name) return t;
            return null;
        }
    }
}
