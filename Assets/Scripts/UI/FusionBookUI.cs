using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using MRD.Data;
using MRD.Gacha;

namespace MRD.UI
{
    /// <summary>
    /// 지정한 키(기본 Tab)로 여닫는 조합서 패널 (ESC로도 닫힌다 - SettingsUI가 먼저 조합서를 닫는다). 왼쪽에서 등급(노말~히든)을 누르면 오른쪽에
    /// "재료 + 재료 = 결과" 형태로 그 등급의 조합식을 보여준다. 노말처럼 조합식이 없는 유닛은
    /// 소환 전용 안내가 나온다. 조합식 줄을 누르면 아래 칸에 그 유닛의 능력치와 스킬이 나온다.
    /// </summary>
    public class FusionBookUI : MonoBehaviour
    {
        private static readonly Rarity[] ShownTiers =
        {
            Rarity.Normal, Rarity.Magic, Rarity.Rare, Rarity.Unique, Rarity.Legend, Rarity.Hidden,
        };

        private static readonly Dictionary<Rarity, string> TierNames = new Dictionary<Rarity, string>
        {
            { Rarity.Normal, "노말" },
            { Rarity.Magic, "매직" },
            { Rarity.Rare, "레어" },
            { Rarity.Unique, "유니크" },
            { Rarity.Legend, "전설" },
            { Rarity.Hidden, "히든" },
        };

        [SerializeField] private KeyCode toggleKey = KeyCode.Tab;

        private CharacterDatabase _database;
        private GameObject _panelRoot;
        private Transform _recipeListParent;
        private Text _recipeHeaderText;
        private Text _detailText;
        private Image _selectedRow;

        private static readonly Color RowColor = new Color(0.18f, 0.19f, 0.25f, 0.95f);
        private static readonly Color SelectedRowColor = new Color(0.32f, 0.3f, 0.18f, 0.95f);

        public void Initialize(CharacterDatabase database)
        {
            _database = database;
            BuildUI();
            _panelRoot.SetActive(false);
        }

        public bool IsOpen => _panelRoot != null && _panelRoot.activeSelf;

        public void Close()
        {
            if (_panelRoot != null) _panelRoot.SetActive(false);
        }

        private void Update()
        {
            if (Input.GetKeyDown(toggleKey))
                _panelRoot.SetActive(!_panelRoot.activeSelf);
        }

        private void ShowTierRecipes(Rarity tier)
        {
            foreach (Transform child in _recipeListParent)
                Destroy(child.gameObject);

            _recipeHeaderText.text = TierNames[tier];
            _selectedRow = null;
            _detailText.text = "조합식을 누르면 유닛 정보와 스킬이 여기에 나옵니다.";

            var units = GetUnits(tier);
            if (units.Count == 0)
            {
                CreateRecipeRow("해당 등급 유닛이 아직 없습니다.", null);
                return;
            }

            foreach (var unit in units)
            {
                var recipe = unit.fusionRecipe;
                if (recipe?.requiredCharacters == null || recipe.requiredCharacters.Length == 0)
                {
                    CreateRecipeRow($"{unit.characterName} : 조합식 없음 (소환 전용)", unit);
                    continue;
                }

                var materialNames = new List<string>();
                foreach (var material in recipe.requiredCharacters)
                    materialNames.Add(material != null ? material.characterName : "???");

                string cost = recipe.goldCost > 0 ? $"  (골드 {recipe.goldCost})"
                    : recipe.gemCost > 0 ? $"  (보석 {recipe.gemCost})" : "";

                CreateRecipeRow($"{string.Join("  +  ", materialNames)}  =  {unit.characterName}{cost}", unit);
            }
        }

        // 선택한 유닛의 기본 능력치와 스킬 설명을 아래 칸에 보여준다.
        // 공격력은 강화 건물의 현재 등급 보너스를 반영한다 (스킬의 고정 피해 수치도 같은 값 기준).
        private void ShowUnitDetail(CharacterData unit, Image row)
        {
            if (_selectedRow != null) _selectedRow.color = RowColor;
            _selectedRow = row;
            if (_selectedRow != null) _selectedRow.color = SelectedRowColor;

            var stats = unit.stats;
            var building = MRD.Building.Building.Instance;
            float attack = stats.attackPower * (building != null ? building.GetAttackBonusMultiplier(unit.rarity) : 1f);

            var sb = new System.Text.StringBuilder();
            sb.Append($"<b>{unit.characterName}</b>  <color=#AAAAAA>{TierNames.GetValueOrDefault(unit.rarity, unit.rarity.ToString())}</color>\n");
            sb.Append($"공격력 {attack:0}   공격속도 {stats.attackSpeed:0.##}   사거리 {stats.attackRange:0.#}");
            if (stats.isAreaAttack) sb.Append("   <color=#FFD966>광역 공격</color>");
            sb.Append('\n');

            bool anySkill = false;
            foreach (var skill in new[] { unit.activeSkill, unit.passiveSkill })
            {
                if (!SkillText.IsShown(skill)) continue;
                sb.Append('\n').Append(SkillText.Describe(skill, attack)).Append('\n');
                anySkill = true;
            }
            if (!anySkill) sb.Append("\n<color=#AAAAAA>스킬 없음</color>");

            _detailText.text = sb.ToString().TrimEnd('\n');
        }

        private List<CharacterData> GetUnits(Rarity rarity)
        {
            var result = new List<CharacterData>();
            if (_database == null) return result;

            foreach (var character in _database.allCharacters)
            {
                if (character != null && character.rarity == rarity)
                    result.Add(character);
            }
            return result;
        }

        // ---- UI 구성 (전부 코드로 생성) ----

        private void BuildUI()
        {
            EnsureEventSystem();

            var canvasGo = new GameObject("FusionBook_Canvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10; // GameHud보다 위에 뜨도록

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            canvasGo.AddComponent<GraphicRaycaster>();

            // 화면 전체를 살짝 어둡게 깔아서 모달처럼 보이게 하고, 이 오브젝트를 패널 on/off 스위치로 쓴다.
            _panelRoot = CreateFullScreenPanel(canvas.transform, new Color(0f, 0f, 0f, 0.5f));
            _panelRoot.AddComponent<ClickOutsideToClose>().OnClickedOutside = Close; // 창 바깥을 누르면 닫는다

            var mainPanel = CreateFixedPanel(_panelRoot.transform, new Color(0.1f, 0.1f, 0.13f, 0.97f),
                new Vector2(900f, 680f), Vector2.zero);

            var title = CreateText(mainPanel.transform, "조합서 (Tab 또는 ESC로 닫기)", new Vector2(0.5f, 1f), new Vector2(0f, -16f), 22);
            title.alignment = TextAnchor.UpperCenter;

            var leftList = CreateVerticalList(mainPanel.transform, new Vector2(16f, -56f), new Vector2(200f, 600f));
            BuildTierList(leftList);

            _recipeHeaderText = CreateText(mainPanel.transform, "왼쪽에서 등급을 선택하세요", new Vector2(0f, 1f), new Vector2(240f, -56f), 20);
            _recipeHeaderText.rectTransform.sizeDelta = new Vector2(620f, 30f);

            // 한 등급 최대 8줄(30px) 정도라 위쪽 260px에 조합식, 그 아래에 선택한 유닛의 상세 정보(스킬 2개 설명까지)를 둔다.
            _recipeListParent = CreateVerticalList(mainPanel.transform, new Vector2(240f, -96f), new Vector2(620f, 260f));

            var detailPanel = new GameObject("UnitDetail");
            detailPanel.transform.SetParent(mainPanel.transform, false);
            var detailRect = detailPanel.AddComponent<RectTransform>();
            detailRect.anchorMin = new Vector2(0f, 1f);
            detailRect.anchorMax = new Vector2(0f, 1f);
            detailRect.pivot = new Vector2(0f, 1f);
            detailRect.anchoredPosition = new Vector2(240f, -364f);
            detailRect.sizeDelta = new Vector2(620f, 300f);
            detailPanel.AddComponent<Image>().color = new Color(0.06f, 0.06f, 0.08f, 0.95f);

            _detailText = CreateText(detailPanel.transform, "", new Vector2(0f, 1f), new Vector2(10f, -8f), 14);
            _detailText.rectTransform.sizeDelta = new Vector2(600f, 284f);
            _detailText.supportRichText = true;
            _detailText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _detailText.verticalOverflow = VerticalWrapMode.Truncate;
            _detailText.text = "등급을 고른 뒤 조합식을 누르면 유닛 정보와 스킬이 여기에 나옵니다.";
        }

        private void BuildTierList(Transform parent)
        {
            foreach (var tier in ShownTiers)
            {
                var tierValue = tier; // 로컬 캡처
                CreateListButton(parent, TierNames[tier], 32f, () => ShowTierRecipes(tierValue));
            }
        }

        // 조합식 한 줄. unit을 주면 누를 수 있는 버튼이 되어, 누르면 그 유닛의 상세 정보가 아래에 나온다.
        private void CreateRecipeRow(string text, CharacterData unit)
        {
            if (unit == null)
            {
                var row = CreateText(_recipeListParent, text, new Vector2(0f, 1f), Vector2.zero, 18);
                row.rectTransform.sizeDelta = new Vector2(600f, 30f);
                return;
            }

            var button = CreateListButton(_recipeListParent, "  " + text, 30f, null);
            var image = button.GetComponent<Image>();
            button.GetComponentInChildren<Text>().fontSize = 17;
            button.GetComponent<Button>().onClick.AddListener(() => ShowUnitDetail(unit, image));
        }

        private static GameObject CreateFullScreenPanel(Transform parent, Color color)
        {
            var go = new GameObject("Panel");
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            go.AddComponent<Image>().color = color;
            return go;
        }

        private static GameObject CreateFixedPanel(Transform parent, Color color, Vector2 size, Vector2 anchoredPos)
        {
            var go = new GameObject("Panel");
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = anchoredPos;
            go.AddComponent<Image>().color = color;
            return go;
        }

        // 세로로 쌓이는 목록 컨테이너. 자식을 SetActive로 껐다 켜면 VerticalLayoutGroup이 자동으로 다시 배치해준다.
        private static Transform CreateVerticalList(Transform parent, Vector2 anchoredPos, Vector2 size)
        {
            var go = new GameObject("List");
            go.transform.SetParent(parent, false);

            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = size;

            var layout = go.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 2f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            layout.childControlWidth = true;
            layout.childControlHeight = false;

            return go.transform;
        }

        private static GameObject CreateListButton(Transform parent, string label, float height, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("Button_" + label.Trim());
            go.transform.SetParent(parent, false);

            var rect = go.AddComponent<RectTransform>();
            rect.sizeDelta = new Vector2(0f, height);

            var image = go.AddComponent<Image>();
            image.color = RowColor;

            var button = go.AddComponent<Button>();
            if (onClick != null) button.onClick.AddListener(onClick);

            var textGo = new GameObject("Label");
            textGo.transform.SetParent(go.transform, false);
            var textRect = textGo.AddComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = Vector2.zero;
            textRect.offsetMax = Vector2.zero;

            var txt = textGo.AddComponent<Text>();
            txt.text = label;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.fontSize = 15;
            txt.alignment = TextAnchor.MiddleLeft;
            txt.color = Color.white;

            return go;
        }

        private static Text CreateText(Transform parent, string text, Vector2 anchor, Vector2 anchoredPos, int fontSize)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);

            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = new Vector2(400f, 30f);

            var txt = go.AddComponent<Text>();
            txt.text = text;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.fontSize = fontSize;
            txt.alignment = TextAnchor.UpperLeft;
            txt.color = Color.white;
            return txt;
        }

        private static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>() != null) return;

            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<StandaloneInputModule>();
        }
    }
}
