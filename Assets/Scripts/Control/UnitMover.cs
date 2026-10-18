using System.Collections.Generic;
using UnityEngine;

namespace MRD.Control
{
    /// <summary>
    /// 지정한 위치로 이동한다. 장애물 회피나 경로탐색은 없다 (평지 이동 전제).
    /// 다른 유닛과 SeparationDistance보다 가까워지면 겹치지 않게 떨어뜨린다.
    /// 멈춰 있는 유닛은 지나가는 유닛에게 밀리지 않고, 이동 중인 유닛이 그 둘레를 미끄러지듯 돌아서 간다.
    /// </summary>
    public class UnitMover : MonoBehaviour
    {
        /// <summary>유닛 중심 사이의 최소 거리 (일반 유닛 모델 크기 2.4와 맞춘 값). 대형 이동 간격 등에도 쓴다.</summary>
        public const float SeparationDistance = 2.4f;

        /// <summary>모델 크기 1.2 기준의 몸 반지름. 실제 반지름은 (모델 크기 / 1.2)배로 키워서 SetRadius로 넣는다.</summary>
        public const float ReferenceRadius = 0.6f;

        private static readonly List<UnitMover> AllMovers = new List<UnitMover>();

        [SerializeField] private float moveSpeed = 3f;

        // 멈춘 유닛에 막힌 채로 이 시간 동안 목적지에 가까워지지 못하면(목적지를 다른 유닛이 차지한 경우 등) 그 자리에 멈춘다.
        private const float BlockedGiveUpSeconds = 0.8f;

        private Vector3? _destination;
        private float _snakeTurnSpeed;
        private float _snakeAcceleration;
        private float _currentSpeed;
        private float _blockedTime;
        private float _lastDistanceToDestination;

        public bool IsMoving => _destination.HasValue;
        public float MoveSpeed => moveSpeed;

        /// <summary>다른 유닛과 이 거리 + 상대 반지름보다 가까워지면 밀어낸다. 몸집이 큰 유닛(히든)은 크게 잡는다.</summary>
        public float Radius { get; private set; } = SeparationDistance * 0.5f;

        public void SetRadius(float radius) => Radius = Mathf.Max(0.1f, radius);

        /// <summary>하늘을 나는 유닛. 지상 유닛과는 서로 밀어내지 않는다 (같은 층끼리만 부딪힌다).</summary>
        public bool IsFlying { get; private set; }

        public void SetFlying(bool flying) => IsFlying = flying;

        /// <summary>
        /// 그 자리에 같은 층(지상/공중) 유닛이 없어서 radius 크기의 유닛이 겹치지 않고 설 수 있는지.
        /// 새로 소환한 유닛을 빈자리에 세울 때 쓴다.
        /// </summary>
        public static bool IsSpotFree(Vector3 position, float radius, bool flying)
        {
            foreach (var other in AllMovers)
            {
                if (other == null || other.IsFlying != flying) continue;
                var diff = other.transform.position - position;
                diff.y = 0f;
                float min = radius + other.Radius - 0.01f; // 딱 맞닿는 거리는 빈자리로 친다 (부동소수점 오차로 한 칸 건너뛰지 않게)
                if (diff.sqrMagnitude < min * min) return false;
            }
            return true;
        }

        public void SetMoveSpeed(float speed) => moveSpeed = Mathf.Max(0.1f, speed);

        /// <summary>현재 존재하는 모든 유닛의 이동 속도를 한 번에 바꾼다 (GameBootstrap 인스펙터 값 변경 시).</summary>
        public static void SetMoveSpeedForAll(float speed)
        {
            foreach (var mover in AllMovers)
                if (mover != null) mover.SetMoveSpeed(speed);
        }

        private void OnEnable() => AllMovers.Add(this);
        private void OnDisable() => AllMovers.Remove(this);

        public void MoveTo(Vector3 destination)
        {
            _destination = destination;
            _blockedTime = 0f;
            _lastDistanceToDestination = float.MaxValue;
        }

        public void Stop()
        {
            _destination = null;
            _currentSpeed = 0f;
        }

        /// <summary>뱀 모델만 완만한 선회와 가감속을 사용한다. 다른 유닛의 이동은 그대로다.</summary>
        public void EnableSnakeMovement(float turnSpeed = 220f, float acceleration = 12f)
        {
            _snakeTurnSpeed = Mathf.Max(1f, turnSpeed);
            _snakeAcceleration = Mathf.Max(0.1f, acceleration);
        }

        private void Update()
        {
            Tick(Time.deltaTime);
            bool blockedByStationary = ResolveOverlap();
            UpdateBlockedState(blockedByStationary, Time.deltaTime);
        }

        // 가까이 겹친 다른 유닛이 있으면 바닥(X-Z) 방향으로 겹친 만큼 떨어뜨린다.
        // - 멈춘 유닛은 이동 중인 유닛 때문에 밀리지 않는다 (이동 중인 쪽이 전부 비켜간다).
        // - 이동 중인 유닛은 멈춘 유닛 둘레로 밀려나면서 옆으로 미끄러져 돌아간다 (정면으로 부딪혀도 옆으로 빠짐).
        // - 둘 다 멈춰 있거나 둘 다 이동 중이면 반씩 나눠서 비켜선다 (순간이동 직후 겹침 해소 등).
        // 멈춘 유닛에 막혔으면 true를 돌려준다.
        private bool ResolveOverlap()
        {
            var push = Vector3.zero;
            var position = transform.position;
            bool blocked = false;

            int selfIndex = AllMovers.IndexOf(this);
            for (int i = 0; i < AllMovers.Count; i++)
            {
                var other = AllMovers[i];
                if (other == null || other == this) continue;
                if (other.IsFlying != IsFlying) continue;  // 하늘을 나는 유닛과 지상 유닛은 서로 지나쳐 간다
                if (!IsMoving && other.IsMoving) continue; // 지나가는 유닛에게 밀리지 않는다

                var diff = position - other.transform.position;
                diff.y = 0f;
                float distance = diff.magnitude;
                float overlap = Radius + other.Radius - distance;
                if (overlap <= 0f) continue;

                // 완전히 같은 자리면 방향이 없으니 등록 순서로 정해진 방향으로 벌린다.
                var direction = distance > 0.0001f
                    ? diff / distance
                    : (selfIndex < i ? Vector3.right : Vector3.left);

                if (IsMoving && !other.IsMoving)
                {
                    push += direction * overlap + SlideAround(direction) * (overlap * 0.5f);
                    blocked = true;
                }
                else
                {
                    push += direction * (overlap * 0.5f);
                }
            }

            if (push.sqrMagnitude > 0f)
                transform.position = position + push;
            return blocked;
        }

        // 막고 있는 유닛에서 나를 향하는 방향(away)에 수직인 방향 중, 목적지 쪽에 가까운 방향으로 미끄러진다.
        // 정확히 정면이라 어느 쪽도 아니면 항상 같은 쪽(오른쪽)으로 돌아간다.
        private Vector3 SlideAround(Vector3 away)
        {
            var side = Vector3.Cross(Vector3.up, away); // away 기준 오른쪽
            if (!_destination.HasValue) return side;

            var toDestination = _destination.Value - transform.position;
            toDestination.y = 0f;
            float dot = Vector3.Dot(toDestination, side);
            return dot < -0.0001f ? -side : side;
        }

        // 멈춘 유닛에 막혀서 한동안 목적지에 가까워지지 못하면(목적지 자리를 이미 다른 유닛이 차지한 경우 등)
        // 계속 비비지 않고 그 자리에 멈춘다.
        private void UpdateBlockedState(bool blockedByStationary, float deltaTime)
        {
            if (!_destination.HasValue) return;

            var toDestination = _destination.Value - transform.position;
            toDestination.y = 0f;
            float distance = toDestination.magnitude;

            bool madeProgress = distance < _lastDistanceToDestination - 0.01f;
            _blockedTime = blockedByStationary && !madeProgress ? _blockedTime + deltaTime : 0f;
            if (madeProgress) _lastDistanceToDestination = distance;

            if (_blockedTime >= BlockedGiveUpSeconds) Stop();
        }

        /// <summary>Update()와 검증 코드에서 같은 이동 계산을 사용한다.</summary>
        public void Tick(float deltaTime)
        {
            if (!_destination.HasValue || deltaTime <= 0f) return;

            if (_snakeTurnSpeed > 0f)
            {
                TickSnake(deltaTime);
                return;
            }

            var next = Vector3.MoveTowards(transform.position, _destination.Value, moveSpeed * deltaTime);
            FaceDirection(next - transform.position);
            transform.position = next;

            if ((next - _destination.Value).sqrMagnitude < 0.0001f)
                _destination = null;
        }

        private void TickSnake(float deltaTime)
        {
            var offset = _destination.Value - transform.position;
            offset.y = 0f;
            float distance = offset.magnitude;
            if (distance < 0.01f)
            {
                transform.position = _destination.Value;
                Stop();
                return;
            }

            var direction = offset / distance;
            transform.rotation = Quaternion.RotateTowards(transform.rotation,
                Quaternion.LookRotation(direction), _snakeTurnSpeed * deltaTime);

            float alignment = Vector3.Dot(transform.forward, direction);
            float brakingSpeed = Mathf.Sqrt(2f * _snakeAcceleration * distance);
            float targetSpeed = Mathf.Min(moveSpeed, brakingSpeed);
            _currentSpeed = Mathf.MoveTowards(_currentSpeed, targetSpeed, _snakeAcceleration * deltaTime);

            // U턴 때도 앞으로 전진하여 몸을 꺾지 않는다. 가까운 목표는 회전 속도보다
            // 느리게 돌아가도록 이동량을 줄여 목표 주변을 계속 도는 현상을 막는다.
            float turnLimit = alignment < 0.95f
                ? distance * Mathf.Min(1f, _snakeTurnSpeed * Mathf.Deg2Rad * deltaTime * 0.5f)
                : distance;
            float step = Mathf.Min(_currentSpeed * deltaTime, turnLimit);
            var next = transform.position + transform.forward * step;
            next.y = Mathf.MoveTowards(next.y, _destination.Value.y, moveSpeed * deltaTime);
            transform.position = next;
        }

        private void FaceDirection(Vector3 direction)
        {
            direction.y = 0f;
            if (direction.sqrMagnitude < 0.0001f) return;
            transform.rotation = Quaternion.LookRotation(direction);
        }
    }
}
