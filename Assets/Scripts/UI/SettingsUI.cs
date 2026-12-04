using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using MRD.Game;

namespace MRD.UI
{
    /// <summary>
    /// ESC로 여닫는 설정창. 배경음·효과음 음량을 조절하고(바로 적용, 다음 실행에도 유지), 계속하기/게임 종료를 고른다.
    /// 열려 있는 동안은 게임을 멈춘다 (Time.timeScale = 0).
    /// 조합서나 강화시설 창이 열려 있을 때 ESC를 누르면 설정창 대신 그 창을 먼저 닫는다.
    /// </summary>
    public class SettingsUI : MonoBehaviour
    {
        private GameAudio _audio;
        private FusionBookUI _fusionBook;
        private BuildingUpgradeUI _upgradeUi; // 설정창보다 나중에 만들어져서 ESC를 누를 때 찾아둔다
        private GameObject _panelRoot;
        private Slider _bgmSlider, _sfxSlider;
        private Text _bgmValue, _sfxValue;
        private float _timeScaleBeforeOpen = 1f;

        public bool IsOpen => _panelRoot != null && _panelRoot.activeSelf;

        public void Initialize(GameAudio audio, FusionBookUI fusionBook)
        {
            _audio = audio;
            _fusionBook = fusionBook;
            BuildUI();
            _panelRoot.SetActive(false);
        }

        private void Update()
        {
            if (!Input.GetKeyDown(KeyCode.Escape)) return;
            if (_fusionBook != null && _fusionBook.IsOpen)
            {
                _fusionBook.Close();
                return;
            }
            if (_upgradeUi == null) _upgradeUi = FindAnyObjectByType<BuildingUpgradeUI>();
            if (_upgradeUi != null && _upgradeUi.IsOpen)
            {
                _upgradeUi.Hide();
                return;
            }
            Toggle();
        }

        public void Toggle()
        {
            if (IsOpen) Close();
            else Open();
        }

        public void Open()
        {
            if (IsOpen) return;
            if (_audio != null)
            {
                _bgmSlider.SetValueWithoutNotify(_audio.BgmVolume);
                _sfxSlider.SetValueWithoutNotify(_audio.SfxVolume);
            }
            RefreshLabels();
            _timeScaleBeforeOpen = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            _panelRoot.SetActive(true);
        }

        public void Close()
        {
            if (!IsOpen) return;
            _panelRoot.SetActive(false);
            Time.timeScale = _timeScaleBeforeOpen;
        }

        private void OnDestroy()
        {
            if (IsOpen) Time.timeScale = _timeScaleBeforeOpen;
        }

        private void OnBgmChanged(float value)
        {
            if (_audio != null) _audio.BgmVolume = value;
            RefreshLabels();
        }

        private void OnSfxChanged(float value)
        {
            if (_audio != null) _audio.SfxVolume = value;
            RefreshLabels();
        }

        private void RefreshLabels()
        {
            _bgmValue.text = Mathf.RoundToInt(_bgmSlider.value * 100f) + "%";
            _sfxValue.text = Mathf.RoundToInt(_sfxSlider.value * 100f) + "%";
        }

        private static void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        // ---- UI 구성 (코드로 만든다) ----

        private void BuildUI()
        {
            if (Object.FindFirstObjectByType<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem");
                es.AddComponent<EventSystem>();
                es.AddComponent<StandaloneInputModule>();
            }

            var canvasGo = new GameObject("Settings_Canvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20; // 조합서(10)보다도 위
            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            canvasGo.AddComponent<GraphicRaycaster>();

            // 화면 전체를 어둡게 덮어서 뒤쪽 클릭을 막고, 창 바깥을 누르면 닫는다.
            _panelRoot = new GameObject("SettingsRoot");
            _panelRoot.transform.SetParent(canvasGo.transform, false);
            var rootRect = _panelRoot.AddComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = rootRect.offsetMax = Vector2.zero;
            _panelRoot.AddComponent<Image>().color = new Color(0f, 0f, 0f, 0.55f);
            _panelRoot.AddComponent<ClickOutsideToClose>().OnClickedOutside = Close;

            var panel = new GameObject("Panel");
            panel.transform.SetParent(_panelRoot.transform, false);
            var panelRect = panel.AddComponent<RectTransform>();
            panelRect.anchorMin = panelRect.anchorMax = panelRect.pivot = new Vector2(0.5f, 0.5f);
            panelRect.sizeDelta = new Vector2(460f, 330f);
            panel.AddComponent<Image>().color = new Color(0.1f, 0.1f, 0.13f, 0.97f);

            var title = CreateText(panel.transform, "설정", 26, TextAnchor.UpperCenter);
            Place(title.rectTransform, new Vector2(0f, -18f), new Vector2(400f, 36f));
            var hint = CreateText(panel.transform, "ESC로 닫기 · 열려 있는 동안 게임이 멈춥니다", 13, TextAnchor.UpperCenter);
            hint.color = new Color(0.7f, 0.7f, 0.75f);
            Place(hint.rectTransform, new Vector2(0f, -54f), new Vector2(400f, 22f));

            _bgmSlider = CreateVolumeRow(panel.transform, "배경음", -100f, out _bgmValue);
            _sfxSlider = CreateVolumeRow(panel.transform, "효과음", -160f, out _sfxValue);
            _bgmSlider.onValueChanged.AddListener(OnBgmChanged);
            _sfxSlider.onValueChanged.AddListener(OnSfxChanged);

            CreateButton(panel.transform, "계속하기", new Vector2(-95f, 40f), new Color(0.22f, 0.45f, 0.3f), Close);
            CreateButton(panel.transform, "게임 종료", new Vector2(95f, 40f), new Color(0.5f, 0.2f, 0.2f), QuitGame);
        }

        private static void Place(RectTransform rect, Vector2 topOffset, Vector2 size)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = topOffset;
            rect.sizeDelta = size;
        }

        private static Text CreateText(Transform parent, string text, int size, TextAnchor alignment)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();
            var txt = go.AddComponent<Text>();
            txt.text = text;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.fontSize = size;
            txt.alignment = alignment;
            txt.color = Color.white;
            txt.raycastTarget = false;
            return txt;
        }

        // "배경음 [=====o----] 20%" 한 줄.
        private static Slider CreateVolumeRow(Transform parent, string label, float y, out Text valueText)
        {
            var labelText = CreateText(parent, label, 18, TextAnchor.MiddleLeft);
            Place(labelText.rectTransform, new Vector2(-150f, y), new Vector2(100f, 30f));

            var sliderGo = new GameObject(label + "Slider");
            sliderGo.transform.SetParent(parent, false);
            var sliderRect = sliderGo.AddComponent<RectTransform>();
            Place(sliderRect, new Vector2(15f, y - 6f), new Vector2(220f, 18f));

            var background = new GameObject("Background");
            background.transform.SetParent(sliderGo.transform, false);
            var bgRect = background.AddComponent<RectTransform>();
            bgRect.anchorMin = new Vector2(0f, 0.3f);
            bgRect.anchorMax = new Vector2(1f, 0.7f);
            bgRect.offsetMin = bgRect.offsetMax = Vector2.zero;
            background.AddComponent<Image>().color = new Color(0.25f, 0.25f, 0.3f);

            var fillArea = new GameObject("Fill Area");
            fillArea.transform.SetParent(sliderGo.transform, false);
            var fillAreaRect = fillArea.AddComponent<RectTransform>();
            fillAreaRect.anchorMin = new Vector2(0f, 0.3f);
            fillAreaRect.anchorMax = new Vector2(1f, 0.7f);
            fillAreaRect.offsetMin = fillAreaRect.offsetMax = Vector2.zero;
            var fill = new GameObject("Fill");
            fill.transform.SetParent(fillArea.transform, false);
            var fillRect = fill.AddComponent<RectTransform>();
            fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
            fill.AddComponent<Image>().color = new Color(0.95f, 0.75f, 0.3f);

            var handleArea = new GameObject("Handle Slide Area");
            handleArea.transform.SetParent(sliderGo.transform, false);
            var handleAreaRect = handleArea.AddComponent<RectTransform>();
            handleAreaRect.anchorMin = Vector2.zero;
            handleAreaRect.anchorMax = Vector2.one;
            handleAreaRect.offsetMin = new Vector2(8f, 0f);
            handleAreaRect.offsetMax = new Vector2(-8f, 0f);
            var handle = new GameObject("Handle");
            handle.transform.SetParent(handleArea.transform, false);
            var handleRect = handle.AddComponent<RectTransform>();
            handleRect.sizeDelta = new Vector2(18f, 0f);
            var handleImage = handle.AddComponent<Image>();
            handleImage.color = Color.white;

            var slider = sliderGo.AddComponent<Slider>();
            slider.fillRect = fillRect;
            slider.handleRect = handleRect;
            slider.targetGraphic = handleImage;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;

            valueText = CreateText(parent, "", 16, TextAnchor.MiddleRight);
            Place(valueText.rectTransform, new Vector2(170f, y), new Vector2(60f, 30f));
            return slider;
        }

        private static void CreateButton(Transform parent, string label, Vector2 bottomOffset, Color color, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject(label + "Button");
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = bottomOffset;
            rect.sizeDelta = new Vector2(160f, 44f);
            var image = go.AddComponent<Image>();
            image.color = color;
            var button = go.AddComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(onClick);
            var text = CreateText(go.transform, label, 18, TextAnchor.MiddleCenter);
            var textRect = text.rectTransform;
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = textRect.offsetMax = Vector2.zero;
        }
    }
}
