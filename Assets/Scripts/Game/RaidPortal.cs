using System.Collections.Generic;
using UnityEngine;
using MRD.Battle;
using MRD.Control;

namespace MRD.Game
{
    /// <summary>
    /// 지정한 위치 근처에 유닛이 다가오면 목적지로 순간이동시키는 포탈.
    /// 입구 포탈(웨이브 지역 -> 레이드 장소)과 귀환 포탈(레이드 장소 -> 웨이브 지역) 양쪽에 똑같이 쓴다.
    /// 콜라이더 기반 트리거가 아니라(이 프로젝트 유닛엔 콜라이더가 없다) 거리 비교로 접촉을 판정한다.
    /// 여러 유닛이 한꺼번에 넘어가도 겹치지 않도록, 도착 지점 주변의 빈자리에 하나씩 내려놓는다.
    /// </summary>
    public class RaidPortal : MonoBehaviour
    {
        private static readonly List<RaidPortal> AllPortals = new List<RaidPortal>();

        [SerializeField] private float triggerRadius = 1.5f;

        private Vector3 _teleportTarget;
        private Camera _followCamera;
        private float _arrivalRadius;
        private Vector3 _preferredPoint;

        public float TriggerRadius => triggerRadius;

        /// <summary>
        /// 목적지와, 순간이동 시 함께 시점을 옮겨줄 카메라(선택)를 지정한다.
        /// arrivalRadius > 0이면 목적지를 중심으로 그 반지름의 원 위부터 빈자리를 찾고(예: 보스를 둘러싸게),
        /// preferredPoint를 주면 그 지점과 가까운 자리부터 채운다(예: 레이드 출구 쪽).
        /// </summary>
        public void Setup(Vector3 teleportTarget, Camera followCamera = null, float arrivalRadius = 0f, Vector3? preferredPoint = null)
        {
            _teleportTarget = teleportTarget;
            _followCamera = followCamera;
            _arrivalRadius = Mathf.Max(0f, arrivalRadius);
            _preferredPoint = preferredPoint ?? teleportTarget;
        }

        private void OnEnable() => AllPortals.Add(this);
        private void OnDisable() => AllPortals.Remove(this);

        /// <summary>주어진 유닛들 중 포탈 반경 안에 들어온 유닛을 목적지로 순간이동시킨다.</summary>
        public void Tick(IReadOnlyList<BattleUnit> units)
        {
            float radiusSqr = triggerRadius * triggerRadius;
            bool teleportedAny = false;

            foreach (var unit in units)
            {
                if (unit == null) continue;
                if ((unit.Position - transform.position).sqrMagnitude > radiusSqr) continue;

                unit.transform.position = FindArrivalSpot(unit, units);
                unit.GetComponent<UnitMover>()?.Stop(); // 이동 명령이 남아있으면 포탈 위치로 계속 되돌아오려 하므로 멈춘다
                teleportedAny = true;
            }

            // 유닛이 이동한 만큼 카메라도 그대로 따라가서, 포탈을 넘어간 곳을 바로 볼 수 있게 한다.
            if (teleportedAny && _followCamera != null)
                _followCamera.transform.position += _teleportTarget - transform.position;
        }

        // 목적지 둘레의 원(반지름을 SeparationDistance씩 늘려가며) 위 후보 자리 중에서, 다른 유닛과 겹치지 않고
        // 어느 포탈에도 닿지 않는(닿으면 바로 다시 넘어가버린다) 자리를 preferredPoint와 가까운 순서로 고른다.
        private Vector3 FindArrivalSpot(BattleUnit self, IReadOnlyList<BattleUnit> units)
        {
            const int maxRings = 8;
            float spacing = UnitMover.SeparationDistance;

            for (int ring = 0; ring < maxRings; ring++)
            {
                float radius = _arrivalRadius + ring * spacing;
                var candidates = new List<Vector3>();

                if (radius < 0.01f)
                {
                    candidates.Add(_teleportTarget);
                }
                else
                {
                    // 이웃 후보끼리의 거리(현의 길이)가 spacing 이상이 되도록 각도 간격을 정한다.
                    float step = 2f * Mathf.Asin(Mathf.Min(1f, spacing / (2f * radius)));
                    int count = Mathf.Max(1, Mathf.FloorToInt(2f * Mathf.PI / step));
                    for (int i = 0; i < count; i++)
                    {
                        float angle = i * 2f * Mathf.PI / count;
                        candidates.Add(_teleportTarget + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius);
                    }
                    candidates.Sort((a, b) => (a - _preferredPoint).sqrMagnitude.CompareTo((b - _preferredPoint).sqrMagnitude));
                }

                foreach (var spot in candidates)
                    if (IsFree(spot, self, units)) return spot;
            }

            return _teleportTarget + new Vector3(_arrivalRadius, 0f, 0f);
        }

        private static bool IsFree(Vector3 spot, BattleUnit self, IReadOnlyList<BattleUnit> units)
        {
            float minSqr = UnitMover.SeparationDistance * UnitMover.SeparationDistance;
            foreach (var other in units)
            {
                if (other == null || other == self) continue;
                var diff = other.Position - spot;
                diff.y = 0f;
                if (diff.sqrMagnitude < minSqr) return false;
            }

            foreach (var portal in AllPortals)
            {
                if (portal == null) continue;
                var diff = portal.transform.position - spot;
                diff.y = 0f;
                float avoid = portal.triggerRadius + 0.5f;
                if (diff.sqrMagnitude < avoid * avoid) return false;
            }

            return true;
        }
    }
}
