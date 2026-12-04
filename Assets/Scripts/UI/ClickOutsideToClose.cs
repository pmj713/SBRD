using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace MRD.UI
{
    /// <summary>
    /// 화면 전체를 덮는 창 배경에 붙인다. 배경 자체(창 바깥)를 눌렀을 때만 OnClickedOutside를 부른다.
    /// 창 안쪽(자식 패널)을 누른 클릭도 처리기를 찾아 여기까지 올라오므로, 실제로 눌린 오브젝트가 배경인지 확인한다.
    /// 창을 연 바로 그 클릭(예: 강화 건물을 누른 순간 창이 뜨고 같은 프레임에 배경이 눌린 것으로 잡힘)은
    /// 손을 뗄 때 바로 닫혀버리므로, 창이 열린 다음 프레임부터 새로 누른 클릭만 인정한다.
    /// </summary>
    public class ClickOutsideToClose : MonoBehaviour, IPointerDownHandler, IPointerClickHandler
    {
        public Action OnClickedOutside;

        private int _enabledFrame;
        private bool _pressStartedOutside;

        private void OnEnable()
        {
            _enabledFrame = Time.frameCount;
            _pressStartedOutside = false;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            _pressStartedOutside = Time.frameCount > _enabledFrame && eventData.pointerCurrentRaycast.gameObject == gameObject;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            bool outside = _pressStartedOutside && eventData.pointerCurrentRaycast.gameObject == gameObject;
            _pressStartedOutside = false;
            if (outside) OnClickedOutside?.Invoke();
        }
    }
}
