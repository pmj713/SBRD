using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MRD.Control
{
    /// <summary>
    /// 워크래프트3식 조작: 좌클릭=단일 선택, 좌클릭 드래그=범위 선택, 우클릭=선택된 유닛 전체 이동 명령.
    /// 이동은 전투 중에도 언제든 가능하고, 슬롯에 묶이지 않는 자유 이동이다.
    /// </summary>
    public class SelectionController : MonoBehaviour
    {
        [SerializeField] private Camera targetCamera;
        [SerializeField] private float clickMaxPixelRadius = 24f;
        [SerializeField] private float dragThresholdPixels = 6f;
        [SerializeField] private float moveFormationSpacing = UnitMover.SeparationDistance;
        [SerializeField] private float minUnitSeparation = UnitMover.SeparationDistance; // UnitMover의 밀어내기 거리와 같아야 도착 후 서로 밀지 않는다

        private static readonly List<Selectable> AllSelectables = new List<Selectable>();
        private readonly List<Selectable> _selected = new List<Selectable>();

        private Vector2 _dragStart;
        private bool _isMouseDown;
        private bool _isDragging;

        /// <summary>선택 내용이 바뀔 때마다 발생 (UI가 선택된 유닛 정보를 보여주는 용도 등).</summary>
        public event Action<IReadOnlyList<Selectable>> OnSelectionChanged;

        public static void Register(Selectable selectable) => AllSelectables.Add(selectable);
        public static void Unregister(Selectable selectable) => AllSelectables.Remove(selectable);

        private void Awake()
        {
            if (targetCamera == null) targetCamera = Camera.main;
        }

        private void Update()
        {
            bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

            HandleLeftButton(overUI);
            HandleRightButton(overUI);
        }

        private void HandleLeftButton(bool overUI)
        {
            if (Input.GetMouseButtonDown(0))
            {
                // UI(버튼 등) 위에서 새로 누르는 것만 막는다 - 버튼 클릭은 UI 쪽에서 알아서 처리한다.
                if (overUI) return;

                _dragStart = Input.mousePosition;
                _isMouseDown = true;
                _isDragging = false;
            }
            else if (_isMouseDown && Input.GetMouseButton(0))
            {
                // 이미 월드에서 시작된 드래그는 커서가 UI 위를 지나가도 계속 진행된다.
                if (!_isDragging && Vector2.Distance(_dragStart, Input.mousePosition) >= dragThresholdPixels)
                    _isDragging = true;
            }
            else if (_isMouseDown && Input.GetMouseButtonUp(0))
            {
                // 마우스를 뗀 지점이 UI 위여도, 이미 시작된 동작은 반드시 끝내고 드래그 사각형도 지운다.
                // (그렇지 않으면 UI 버튼 위에서 손을 뗐을 때 선택도 안 되고 사각형도 화면에 남아버린다.)
                Vector2 end = Input.mousePosition;

                if (_isDragging)
                {
                    var rect = BuildRect(_dragStart, end);
                    SetSelection(SelectionMath.FindInRect(AllSelectables, targetCamera, rect));
                }
                else if (!overUI && !IsClickOnWorldButton(end))
                {
                    var nearest = SelectionMath.FindNearest(AllSelectables, targetCamera, end, clickMaxPixelRadius);
                    SetSelection(nearest != null ? new List<Selectable> { nearest } : new List<Selectable>());
                }

                _isMouseDown = false;
                _isDragging = false;
            }
        }

        // 강화 건물·창고 칸처럼 클릭하면 자기 창을 여는 월드 오브젝트를 누른 거라면, 유닛 선택은 건드리지 않는다
        // (안 그러면 그 클릭이 "빈 땅 클릭"으로도 처리돼 선택이 풀리면서 방금 연 정보창이 닫힌다).
        private bool IsClickOnWorldButton(Vector2 screenPosition)
        {
            if (targetCamera == null) return false;
            var ray = targetCamera.ScreenPointToRay(screenPosition);
            return Physics.Raycast(ray, out var hit, 1000f)
                   && hit.collider.GetComponentInParent<MRD.Building.BuildingClickTarget>() != null;
        }

        private void HandleRightButton(bool overUI)
        {
            if (overUI || !Input.GetMouseButtonDown(1) || _selected.Count == 0) return;

            Vector3 worldPoint = ScreenToWorldPoint(Input.mousePosition);
            IssueMoveCommand(worldPoint);
        }

        // 선택된 유닛들이 한 점에 완전히 겹치지 않도록 목표 지점 주변 바닥(X-Z 평면)에 격자 형태로 펼쳐서 보내고,
        // 그렇게 정한 자리가 이동 대상이 아닌 다른 유닛(또는 같은 명령으로 이미 정해진 다른 목적지)과 너무 가까우면
        // 밀어내서 서로 겹치지 않는 자리를 찾는다.
        private void IssueMoveCommand(Vector3 center)
        {
            int count = _selected.Count;
            int columns = Mathf.Max(1, Mathf.CeilToInt(Mathf.Sqrt(count)));
            int rows = Mathf.Max(1, Mathf.CeilToInt((float)count / columns));

            var otherPositions = new List<Vector3>();
            foreach (var s in AllSelectables)
            {
                if (s.Unit != null && !_selected.Contains(s))
                    otherPositions.Add(s.Unit.Position);
            }

            var resolvedTargets = new List<Vector3>();
            for (int i = 0; i < count; i++)
            {
                int row = i / columns;
                int col = i % columns;
                float offsetX = (col - (columns - 1) / 2f) * moveFormationSpacing;
                float offsetZ = (row - (rows - 1) / 2f) * moveFormationSpacing;
                var desired = center + new Vector3(offsetX, 0f, offsetZ);

                var clearSpot = FindClearSpot(desired, otherPositions, resolvedTargets);
                resolvedTargets.Add(clearSpot);

                var mover = _selected[i].GetComponent<UnitMover>();
                mover?.MoveTo(clearSpot);
            }
        }

        // desired 지점이 occupied 목록의 어떤 위치와 minUnitSeparation보다 가까우면, 그 위치 반대 방향으로
        // 겹친 만큼 밀어내는 걸 반복해서 아무와도 겹치지 않는 자리를 찾는다.
        private Vector3 FindClearSpot(Vector3 desired, List<Vector3> otherPositions, List<Vector3> resolvedTargets)
        {
            var point = desired;
            const int maxIterations = 12;

            for (int iter = 0; iter < maxIterations; iter++)
            {
                Vector3 pushDir = Vector3.zero;
                float worstOverlap = 0f;

                void CheckAgainst(Vector3 occupied)
                {
                    var diff = point - occupied;
                    diff.y = 0f;
                    float dist = diff.magnitude;
                    float overlap = minUnitSeparation - dist;
                    if (overlap > worstOverlap)
                    {
                        worstOverlap = overlap;
                        pushDir = dist > 0.0001f ? diff / dist : Vector3.right;
                    }
                }

                foreach (var p in otherPositions) CheckAgainst(p);
                foreach (var p in resolvedTargets) CheckAgainst(p);

                if (worstOverlap <= 0f) break; // 아무와도 겹치지 않음
                point += pushDir * (worstOverlap + 0.05f);
            }

            return point;
        }

        // 카메라 각도와 상관없이 항상 바닥(Y=0 평면)과의 교점을 이동 목적지로 삼는다.
        private Vector3 ScreenToWorldPoint(Vector3 screenPos)
        {
            var ray = targetCamera.ScreenPointToRay(screenPos);
            var groundPlane = new Plane(Vector3.up, Vector3.zero);
            if (groundPlane.Raycast(ray, out float distance))
                return ray.GetPoint(distance);

            return targetCamera.transform.position + targetCamera.transform.forward * 10f;
        }

        /// <summary>UI(다중 선택 목록 등)에서 특정 유닛 하나만 선택 상태로 바꾼다.</summary>
        public void Select(Selectable selectable)
        {
            SetSelection(selectable != null ? new List<Selectable> { selectable } : new List<Selectable>());
        }

        private void SetSelection(List<Selectable> newSelection)
        {
            // 판매/조합으로 이미 파괴된 유닛이 이전 선택에 남아 있을 수 있다.
            foreach (var s in _selected) if (s != null) s.SetSelected(false);
            _selected.Clear();
            _selected.AddRange(newSelection);
            foreach (var s in _selected) s.SetSelected(true);

            OnSelectionChanged?.Invoke(_selected);
        }

        private static Rect BuildRect(Vector2 a, Vector2 b)
        {
            float xMin = Mathf.Min(a.x, b.x);
            float yMin = Mathf.Min(a.y, b.y);
            return new Rect(xMin, yMin, Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y));
        }

        // 드래그 중인 선택 사각형을 화면에 표시한다 (정식 UI가 생기기 전까지의 임시 표현).
        private void OnGUI()
        {
            if (!_isDragging) return;

            Vector2 start = ToGuiSpace(_dragStart);
            Vector2 end = ToGuiSpace(Input.mousePosition);
            var rect = new Rect(Mathf.Min(start.x, end.x), Mathf.Min(start.y, end.y),
                Mathf.Abs(start.x - end.x), Mathf.Abs(start.y - end.y));

            var prevColor = GUI.color;
            GUI.color = new Color(0.3f, 0.9f, 0.3f, 0.25f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = new Color(0.3f, 0.9f, 0.3f, 0.9f);
            GUI.Box(rect, GUIContent.none);
            GUI.color = prevColor;
        }

        // OnGUI는 화면 좌상단이 원점이라, 좌하단이 원점인 마우스 좌표를 변환해줘야 한다.
        private static Vector2 ToGuiSpace(Vector2 screenPos) => new Vector2(screenPos.x, Screen.height - screenPos.y);
    }
}
