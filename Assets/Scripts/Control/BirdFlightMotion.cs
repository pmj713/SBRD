using System.Collections.Generic;
using UnityEngine;

namespace MRD.Control
{
    /// <summary>
    /// 날개 달린 새(주작) 전용 절차적 비행 애니메이션. 외부 애니메이션 클립 없이 뼈를 직접 돌린다.
    /// - 날개(팔 뼈): 옆으로 수평하게 펼친 채 몸의 앞뒤 축을 중심으로 위아래로 젓고, 아래팔이 한 박자 늦게 따라와 채찍처럼 휜다.
    /// - 꼬리깃(이 모델은 다리 뼈에 붙어 있다): 날갯짓보다 느리게 위아래로 물결친다.
    /// - 몸: 날개를 내려칠 때 떠오르고 올릴 때 가라앉는다. 고개를 천천히 돌린다.
    /// 멈춰 있으면 느리고 부드럽게 제자리 비행, 이동하면 빠르고 크게 날갯짓하며 몸을 앞으로 숙인다.
    /// </summary>
    public class BirdFlightMotion : MonoBehaviour
    {
        [Header("제자리 비행")]
        [SerializeField] private float idleFlapPeriod = 1.3f;
        [SerializeField] private float idleFlapAngle = 28f;
        [Header("이동")]
        [SerializeField] private float moveFlapPeriod = 0.6f;
        [SerializeField] private float moveFlapAngle = 46f;
        [SerializeField] private float moveLeanAngle = 14f;
        [Header("공통")]
        // 모델의 기본 자세는 날개 면이 정면(세로)을 보고 위로 치켜든 모양이라, 위에서 보면 날개가 얇게 보인다.
        // 날개를 날개 길이 방향 축으로 이만큼 눕혀서 옆으로 수평하게 펼친다 (깃 끝이 뒤로 흘러가는 모양이 된다).
        [SerializeField] private float spreadPitch = 85f;
        [SerializeField] private float flapBias = 4f;        // 수평보다 조금 아래쪽을 중심으로 젓는다
        [SerializeField] private float forearmLag = 0.9f;    // 아래팔이 늦게 따라오는 정도 (라디안)
        [SerializeField] private float tailAngle = 12f;
        [SerializeField] private float bobHeight = 0.05f;    // 모델 크기 기준

        private class Bone
        {
            public Transform t;
            public Quaternion rest;
        }

        private UnitMover _mover;
        private Transform _visual;
        private Vector3 _visualRest;
        private Bone _leftArm, _leftForeArm, _rightArm, _rightForeArm, _spine, _head, _leftTail, _rightTail;
        private float _phase;
        private float _tailPhase;
        private float _moveWeight;
        private float _time;

        public void Initialize(UnitMover mover, Transform visual)
        {
            _mover = mover;
            _visual = visual;
            _visualRest = visual.localPosition;
            _phase = Random.Range(0f, Mathf.PI * 2f);

            // 애니메이션 클립이 뼈를 덮어쓰지 않도록 Animator는 끈다 (자세는 전부 여기서 만든다).
            foreach (var animator in visual.GetComponentsInChildren<Animator>()) animator.enabled = false;

            var byName = new Dictionary<string, Transform>();
            foreach (var t in visual.GetComponentsInChildren<Transform>())
                if (!byName.ContainsKey(t.name)) byName[t.name] = t;

            _leftArm = Get(byName, "LeftArm");
            _leftForeArm = Get(byName, "LeftForeArm");
            _rightArm = Get(byName, "RightArm");
            _rightForeArm = Get(byName, "RightForeArm");
            _spine = Get(byName, "Spine");
            _head = Get(byName, "Head");
            _leftTail = Get(byName, "LeftUpLeg");
            _rightTail = Get(byName, "RightUpLeg");
        }

        private static Bone Get(Dictionary<string, Transform> byName, string name) =>
            byName.TryGetValue(name, out var t) ? new Bone { t = t, rest = t.localRotation } : null;

        private void LateUpdate() => Tick(Time.deltaTime);

        /// <summary>LateUpdate와 검증 코드에서 같은 계산을 쓴다.</summary>
        public void Tick(float deltaTime)
        {
            if (_visual == null) return;

            float targetMove = _mover != null && _mover.IsMoving ? 1f : 0f;
            _moveWeight = Mathf.MoveTowards(_moveWeight, targetMove, deltaTime * 3f);
            float m = Mathf.SmoothStep(0f, 1f, _moveWeight);

            float period = Mathf.Lerp(idleFlapPeriod, moveFlapPeriod, m);
            float amplitude = Mathf.Lerp(idleFlapAngle, moveFlapAngle, m);
            _phase = Mathf.Repeat(_phase + deltaTime * Mathf.PI * 2f / period, Mathf.PI * 2f);
            _tailPhase = Mathf.Repeat(_tailPhase + deltaTime * Mathf.PI * 2f / (period * 2.2f), Mathf.PI * 2f);

            var forward = transform.forward;
            var right = transform.right;

            // 몸 먼저 (날개·머리는 몸의 자식이라, 부모를 먼저 돌려야 회전 축이 맞는다):
            // 이동 중엔 앞으로 숙이고, 날갯짓에 맞춰 살짝 들썩인다.
            Set(_spine, Quaternion.AngleAxis(m * moveLeanAngle + Mathf.Sin(_phase + 1.2f) * 3f, right));
            _time += deltaTime;
            Set(_head, Quaternion.AngleAxis(Mathf.Sin(_time * Mathf.PI * 2f / 7f) * 18f * (1f - m), Vector3.up)
                       * Quaternion.AngleAxis(-m * moveLeanAngle * 0.7f, right)); // 숙인 만큼 고개는 들어 앞을 본다

            // 날개: 먼저 옆으로 수평하게 펼친 뒤(spread), 앞뒤 축 기준으로 위아래로 젓는다.
            // 왼쪽은 앞뒤 축 기준 +각도가 내려치기, 오른쪽은 반대.
            // 내려치기는 빠르고 힘차게, 올리기는 느리게 (위상을 비틀어 박자를 비대칭으로 만든다).
            float flap = flapBias + Mathf.Sin(_phase + 0.35f * Mathf.Sin(_phase)) * amplitude;
            float forearm = Mathf.Sin(_phase - forearmLag) * amplitude * 0.45f;
            var spread = Quaternion.AngleAxis(spreadPitch, right);
            Set(_leftArm, Quaternion.AngleAxis(flap, forward) * spread);
            Set(_rightArm, Quaternion.AngleAxis(-flap, forward) * spread);
            Set(_leftForeArm, Quaternion.AngleAxis(forearm, forward));
            Set(_rightForeArm, Quaternion.AngleAxis(-forearm, forward));

            // 꼬리깃: 이동 중엔 뒤로 흘러가듯 조금 들리고, 느리게 위아래로 물결친다.
            float tail = Mathf.Sin(_tailPhase) * tailAngle + m * 10f;
            Set(_leftTail, Quaternion.AngleAxis(tail, right));
            Set(_rightTail, Quaternion.AngleAxis(tail + Mathf.Sin(_tailPhase + 0.8f) * 3f, right));

            // 내려치면 떠오르고 올리면 가라앉는다 (날갯짓 반 박자 뒤).
            float scale = _visual.lossyScale.y;
            _visual.localPosition = _visualRest + Vector3.up * (Mathf.Sin(_phase - Mathf.PI * 0.5f) * bobHeight * scale);
        }

        // 기준 자세(처음 자세) 위에 world 축 기준 회전을 더한다. 매 프레임 기준 자세에서 다시 계산하므로 누적되지 않는다.
        private static void Set(Bone bone, Quaternion worldOffset)
        {
            if (bone == null || bone.t == null) return;
            var parentRotation = bone.t.parent != null ? bone.t.parent.rotation : Quaternion.identity;
            bone.t.localRotation = Quaternion.Inverse(parentRotation) * worldOffset * parentRotation * bone.rest;
        }
    }
}
