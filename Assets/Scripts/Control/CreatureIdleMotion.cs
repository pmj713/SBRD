using System.Collections.Generic;
using UnityEngine;

namespace MRD.Control
{
    /// <summary>
    /// 멈춰 있는 동안에도 살아 있는 것처럼 보이도록, 애니메이션 위에 숨쉬기/고개 돌리기/꼬리 흔들기를 덧입힌다.
    /// (걷기 애니메이션만 있는 모델은 멈추면 첫 프레임에 굳어 있어서 밋밋하다.)
    /// Animator가 포즈를 쓴 다음(LateUpdate)에 뼈를 살짝 더 돌리고, 이동을 시작하면 서서히 원래 동작으로 돌아간다.
    /// 뼈 이름은 이 프로젝트 모델들의 리그 이름(Spine/Body/Hips, Neck, Head, Tail)을 찾아 쓴다.
    /// </summary>
    public class CreatureIdleMotion : MonoBehaviour
    {
        [SerializeField] private float breathAngle = 2.5f;   // 몸통이 들썩이는 각도
        [SerializeField] private float breathPeriod = 3f;
        [SerializeField] private float lookAngle = 22f;      // 고개를 좌우로 돌리는 각도
        [SerializeField] private float lookPeriod = 6.5f;
        [SerializeField] private float nodAngle = 5f;
        [SerializeField] private float tailAngle = 18f;
        [SerializeField] private float tailPeriod = 1.9f;
        [SerializeField] private float bobHeight = 0.03f;    // 몸 전체가 오르내리는 높이 (모델 크기 기준)

        private class BoneState
        {
            public Transform bone;
            public Quaternion baseLocal;
            public Quaternion lastWritten;
            public bool hasWritten;
        }

        private UnitMover _mover;
        private Transform _visual;
        private Vector3 _visualBasePosition;
        private BoneState _chest;
        private BoneState _head;
        private BoneState _neck;
        private BoneState _tail;
        private float _weight;
        private float _time;

        public void Initialize(UnitMover mover, Transform visual)
        {
            _mover = mover;
            _visual = visual;
            _visualBasePosition = visual.localPosition;
            _time = Random.Range(0f, 10f); // 여러 마리가 똑같이 움직이지 않도록 시작 위상을 흩는다

            var byName = new Dictionary<string, Transform>();
            foreach (var t in visual.GetComponentsInChildren<Transform>())
                if (!byName.ContainsKey(t.name)) byName[t.name] = t;

            _chest = Find(byName, "Spine", "Body", "Hips");
            _neck = Find(byName, "Neck");
            _head = Find(byName, "Head");
            _tail = Find(byName, "Tail");
        }

        private static BoneState Find(Dictionary<string, Transform> byName, params string[] names)
        {
            foreach (var n in names)
                if (byName.TryGetValue(n, out var t)) return new BoneState { bone = t };
            return null;
        }

        private void LateUpdate()
        {
            if (_visual == null) return;

            float target = _mover != null && _mover.IsMoving ? 0f : 1f;
            _weight = Mathf.MoveTowards(_weight, target, Time.deltaTime * 2f);
            _time += Time.deltaTime;

            float w = Mathf.SmoothStep(0f, 1f, _weight);
            float scale = _visual.lossyScale.y;
            _visual.localPosition = _visualBasePosition + Vector3.up * (Mathf.Sin(_time * Mathf.PI * 2f / breathPeriod) * bobHeight * w * scale);

            var right = transform.right;
            var up = Vector3.up;
            Apply(_chest, Quaternion.AngleAxis(Mathf.Sin(_time * Mathf.PI * 2f / breathPeriod) * breathAngle * w, right));
            Apply(_neck, Quaternion.AngleAxis(Mathf.Sin(_time * Mathf.PI * 2f / lookPeriod + 0.6f) * lookAngle * 0.4f * w, up));
            Apply(_head, Quaternion.AngleAxis(Mathf.Sin(_time * Mathf.PI * 2f / lookPeriod) * lookAngle * w, up)
                         * Quaternion.AngleAxis(Mathf.Sin(_time * Mathf.PI * 2f / 2.3f) * nodAngle * w, right));
            Apply(_tail, Quaternion.AngleAxis(Mathf.Sin(_time * Mathf.PI * 2f / tailPeriod) * tailAngle * w, up));
        }

        // worldOffset만큼 더 돌린다. Animator가 이번 프레임에 이 뼈를 쓰지 않았다면(지난번 값 그대로면)
        // 지난번 기준 자세에서 다시 계산해서, 회전이 프레임마다 누적되지 않게 한다.
        private static void Apply(BoneState state, Quaternion worldOffset)
        {
            if (state == null || state.bone == null) return;

            var bone = state.bone;
            if (!state.hasWritten || Quaternion.Angle(bone.localRotation, state.lastWritten) > 0.01f)
                state.baseLocal = bone.localRotation; // 애니메이션이 새로 쓴 자세

            var parentRotation = bone.parent != null ? bone.parent.rotation : Quaternion.identity;
            var localOffset = Quaternion.Inverse(parentRotation) * worldOffset * parentRotation;
            bone.localRotation = localOffset * state.baseLocal;
            state.lastWritten = bone.localRotation;
            state.hasWritten = true;
        }
    }
}
