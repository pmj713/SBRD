using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MRD.UI
{
    /// <summary>
    /// 유닛 정보창의 스킬 칸에 붙어서, 마우스가 올라가면 툴팁을 띄우고 벗어나면 숨기도록 알려준다.
    /// 툴팁 내용은 마우스를 올린 시점에 만들어서(GetText) 강화로 바뀐 공격력 등이 바로 반영된다.
    /// </summary>
    public class SkillTooltipTrigger : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        private Func<string> _getText;
        private Action<string> _show;
        private Action _hide;
        private bool _isShowing;

        public void Initialize(Func<string> getText, Action<string> show, Action hide)
        {
            _getText = getText;
            _show = show;
            _hide = hide;
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (_getText == null || _show == null) return;
            _isShowing = true;
            _show(_getText());
        }

        public void OnPointerExit(PointerEventData eventData) => Hide();

        // 마우스를 올린 채로 선택이 바뀌어 스킬 칸이 사라지면(OnPointerExit이 안 옴) 툴팁도 같이 숨긴다.
        private void OnDisable() => Hide();

        private void Hide()
        {
            if (!_isShowing) return;
            _isShowing = false;
            _hide?.Invoke();
        }
    }
}
