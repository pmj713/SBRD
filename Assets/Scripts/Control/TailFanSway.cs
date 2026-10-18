using System.Collections.Generic;
using UnityEngine;

namespace MRD.Control
{
    /// <summary>
    /// 구미호처럼 따로 붙인 꼬리 여러 개를 하나씩 살랑이게 한다. 꼬리마다 박자를 조금씩 어긋나게 해서
    /// 부채처럼 펼친 꼬리가 물결치듯 흔들리고, 이동 중에는 더 빠르고 크게 흔든다.
    /// 꼬리(tails)는 엉덩이 뼈 아래에 붙어 있어서 걸을 때 몸을 따라가고, 이 컴포넌트는 기본 자세 위에 흔들림만 더한다.
    /// </summary>
    public class TailFanSway : MonoBehaviour
    {
        [SerializeField] private List<Transform> tails = new List<Transform>();
        [SerializeField] private float idlePeriod = 2.6f;
        [SerializeField] private float movePeriod = 1.1f;
        [SerializeField] private float idleSwing = 9f;   // 좌우로 흔드는 각도
        [SerializeField] private float moveSwing = 16f;
        [SerializeField] private float lift = 5f;        // 위아래로 들썩이는 각도

        private Quaternion[] _rest;
        private UnitMover _mover;
        private float _phase;
        private float _move;

        public IReadOnlyList<Transform> Tails => tails;

        /// <summary>에디터에서 프리팹을 만들 때 꼬리 목록을 넣는다.</summary>
        public void SetTails(List<Transform> tailList) => tails = tailList;

        private void Awake() => CaptureRest();

        private void CaptureRest()
        {
            _rest = new Quaternion[tails.Count];
            for (int i = 0; i < tails.Count; i++) _rest[i] = tails[i] != null ? tails[i].localRotation : Quaternion.identity;
            _phase = Random.Range(0f, Mathf.PI * 2f);
        }

        private void LateUpdate() => Tick(Time.deltaTime);

        /// <summary>LateUpdate와 검증 코드에서 같은 계산을 쓴다.</summary>
        public void Tick(float deltaTime)
        {
            if (_rest == null || _rest.Length != tails.Count) CaptureRest();
            if (_mover == null) _mover = GetComponentInParent<UnitMover>();
            float target = _mover != null && _mover.IsMoving ? 1f : 0f;
            _move = Mathf.MoveTowards(_move, target, deltaTime * 2.5f);

            float period = Mathf.Lerp(idlePeriod, movePeriod, _move);
            float swing = Mathf.Lerp(idleSwing, moveSwing, _move);
            _phase = Mathf.Repeat(_phase + deltaTime * Mathf.PI * 2f / period, Mathf.PI * 2f);

            for (int i = 0; i < tails.Count; i++)
            {
                if (tails[i] == null) continue;
                float offset = i * 0.7f; // 꼬리마다 박자를 어긋나게
                // 꼬리 자신의 축 기준: 로컬 z(옆) 축으로 좌우, x 축으로 위아래
                var sway = Quaternion.Euler(Mathf.Sin(_phase * 1.3f + offset * 0.6f) * lift, 0f, Mathf.Sin(_phase + offset) * swing);
                tails[i].localRotation = _rest[i] * sway;
            }
        }
    }
}
