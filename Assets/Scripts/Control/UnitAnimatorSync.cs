using UnityEngine;

namespace MRD.Control
{
    /// <summary>이동 중일 때만 걷기 애니메이션이 재생되도록 Animator의 IsMoving 파라미터를 매 프레임 동기화한다.
    /// 걷기 보폭(walkGroundSpeed)을 알려주면 이동 중엔 재생 속도를 실제 이동 속도에 맞춰서 발이 미끄러지지 않게 한다.
    /// visualPrefab에 Animator가 없는 유닛(아직 리깅 안 된 정적 모델)에는 아무 효과가 없다.</summary>
    public class UnitAnimatorSync : MonoBehaviour
    {
        private Animator _animator;
        private UnitMover _mover;
        private float _walkGroundSpeed;
        private static readonly int IsMovingHash = Animator.StringToHash("IsMoving");

        /// <param name="walkGroundSpeed">걷기 클립 1배속일 때 발이 땅을 미는 속도 (모델 원본 크기 기준). 0이면 재생 속도를 건드리지 않는다.</param>
        public void Initialize(Animator animator, UnitMover mover, float walkGroundSpeed = 0f)
        {
            _animator = animator;
            _mover = mover;
            _walkGroundSpeed = walkGroundSpeed;
        }

        private void Update()
        {
            if (_animator == null || _mover == null) return;
            bool moving = _mover.IsMoving;
            _animator.SetBool(IsMovingHash, moving);
            _animator.speed = GetPlaybackSpeed(moving);
        }

        /// <summary>이동 중이면 (이동 속도 / 모델 크기만큼 커진 보폭 속도) 배속, 아니면 1배속.</summary>
        public float GetPlaybackSpeed(bool moving)
        {
            if (!moving || _walkGroundSpeed <= 0f || _animator == null) return 1f;
            float scale = Mathf.Max(0.01f, _animator.transform.lossyScale.x);
            return _mover.MoveSpeed / (_walkGroundSpeed * scale);
        }
    }
}
