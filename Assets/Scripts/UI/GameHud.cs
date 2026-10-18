using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using MRD.Data;
using MRD.Gacha;
using MRD.Game;
using MRD.Battle;
using MRD.Control;
using Selectable = MRD.Control.Selectable; // UnityEngine.UI에도 같은 이름의 클래스(Selectable)가 있어 명시적으로 구분

namespace MRD.UI
{
    /// <summary>
    /// 골드/보석/웨이브 상태를 보여주고 소환/조합을 직접 눌러볼 수 있는 최소 HUD.
    /// 전부 코드로 생성한다 (정식 UI가 생기기 전까지의 임시 화면).
    /// </summary>
    public class GameHud : MonoBehaviour
    {
        // 유닛 정보창: 판매/조합 버튼 영역이 기본 높이(3줄)일 때의 패널 높이. 버튼 줄이 더 많으면 그만큼 커진다.
        private const float UnitInfoPanelBaseHeight = 240f;
        private const float UnitActionAreaMinHeight = 86f;
        private const float SmallButtonHeight = 24f;
        private const float SmallButtonSpacing = 4f;

        private GameManager _game;

        private Text _goldText;
        private Text _gemsText;
        private Text _roundText;
        private Text _monsterCountText;
        private Text _raidText;
        private Text _resultText;
        private RaidManager _raidManager;
        private float _resultTextTimer;

        private GameObject _gameOverPanel;
        private Text _gameOverText;

        private GameObject _unitInfoPanel;
        private Text _unitInfoText;
        private Transform _unitActionRow;
        private RectTransform _unitActionRowRect;
        private RectTransform _unitInfoPanelRect;
        private Transform _unitSkillRow; // 단일 선택 유닛의 스킬 칸 (마우스를 올리면 툴팁)
        private RectTransform _tooltipRect;
        private Text _tooltipText;
        private RectTransform _canvasRect;
        private Selectable _displayedUnit; // 단일 선택일 때만 채워짐 (다중 선택/선택 없음이면 null)
        private CharacterData _storageEntry; // 창고 칸을 눌러 창고 정보창을 보고 있을 때만 채워짐
        private GameObject _selectedListRoot; // 다중 선택일 때 선택된 유닛 이름 목록 (스크롤 가능)
        private Transform _selectedListContent;

        private SelectionController _selectionController;
        private CharacterDatabase _database;

        public void Initialize(GameManager game, SelectionController selectionController, CharacterDatabase database,
            GachaTable goldSummon, GachaTable gemBasicSummon, GachaTable gemMidSummon, GachaTable gemAdvancedSummon)
        {
            _game = game;
            _database = database;
            _selectionController = selectionController;

            EnsureEventSystem();
            var canvas = CreateCanvas();

            BuildTopBar(canvas.transform);
            BuildBottomBar(canvas.transform, goldSummon, gemBasicSummon, gemMidSummon, gemAdvancedSummon);
            BuildUnitInfoPanel(canvas.transform);
            BuildGameOverPanel(canvas.transform);
            BuildSkillTooltip(canvas.transform); // 다른 UI보다 위에 그려지도록 마지막에 만든다
            _canvasRect = (RectTransform)canvas.transform;

            _game.OnGameEnded += HandleGameEnded;
            if (selectionController != null)
                selectionController.OnSelectionChanged += HandleSelectionChanged;
        }

        /// <summary>레이드 진행 상태(열리는 라운드, 보스 단계/남은 체력)를 상단에 표시하고, 보스 등장을 알린다.</summary>
        public void SetRaidManager(RaidManager raidManager)
        {
            _raidManager = raidManager;
            if (_raidManager != null)
                _raidManager.OnBossSpawned += level => ShowResult($"레이드 보스 {level}단계 등장!");
        }

        private void RefreshRaidText()
        {
            if (_raidManager == null) { _raidText.text = ""; return; }

            var boss = _raidManager.CurrentBoss;
            if (!_raidManager.IsOpen || boss == null)
            {
                _raidText.text = $"레이드: {_raidManager.RaidStartRound}라운드부터";
                return;
            }

            float percent = boss.MaxHealth > 0f ? boss.CurrentHealth / boss.MaxHealth * 100f : 0f;
            _raidText.text = $"레이드 보스 {_raidManager.BossLevel}단계 ({percent:0}%)";
        }

        private void Update()
        {
            if (_game == null) return;

            _goldText.text = $"골드: {_game.Gold}";
            _gemsText.text = $"보석: {_game.Gems}";

            // _game.WaveSpawner는 GameManager가 EnsureInitialized를 거쳐야 채워진다. 플레이 도중 스크립트가
            // 재컴파일(핫 리로드)되면 아주 짧은 순간 이 참조가 비어있는 프레임이 생길 수 있어 방어적으로 확인하되,
            // 골드/보석 표시는 WaveSpawner와 무관하므로 위에서 먼저 갱신해야 한다.
            if (_game.WaveSpawner != null)
            {
                _roundText.text = $"라운드: {_game.WaveSpawner.CurrentRound} / {_game.WaveSpawner.TotalRounds} ({_game.WaveSpawner.RoundTimeRemaining:0}초)";
                _monsterCountText.text = $"몬스터: {_game.WaveSpawner.AliveMonsterCount} / {_game.WaveSpawner.MaxAliveMonsters}";
            }
            RefreshRaidText();

            if (_resultTextTimer > 0f)
            {
                _resultTextTimer -= Time.deltaTime;
                if (_resultTextTimer <= 0f) _resultText.text = "";
            }

            RefreshUnitInfoPanel();
            if (_tooltipRect.gameObject.activeSelf) PositionTooltip();
        }

        private void HandleGameEnded(bool victory, string reason)
        {
            _gameOverPanel.SetActive(true);
            _gameOverText.text = victory ? $"승리!\n{reason}" : $"패배...\n{reason}";
        }

        private void HandleSelectionChanged(IReadOnlyList<Selectable> selection)
        {
            _storageEntry = null; // 필드 유닛을 고르면(또는 빈 땅을 누르면) 창고 정보창에서 빠져나온다
            if (selection.Count == 1)
            {
                _displayedUnit = selection[0];
                _unitInfoPanel.SetActive(true);
                ShowSelectedList(false);
                RebuildUnitActionButtons(_displayedUnit.Unit);
                RebuildSkillRow(_displayedUnit.Unit);
            }
            else if (selection.Count > 1)
            {
                _displayedUnit = null;
                _unitInfoPanel.SetActive(true);
                ShowSelectedList(true);
                RebuildSelectedList(selection);
                RebuildUnitActionButtons(null);
                RebuildSkillRow(null);
            }
            else
            {
                _displayedUnit = null;
                _unitInfoPanel.SetActive(false);
                RebuildUnitActionButtons(null);
                RebuildSkillRow(null);
            }
        }

        // 선택한 유닛의 액티브/패시브 스킬을 칸으로 보여준다 (이름이 빈 플레이스홀더 스킬은 생략).
        private void RebuildSkillRow(BattleUnit unit)
        {
            if (unit == null || unit.Source == null) { RebuildSkillRow(null, null); return; }
            // 고정 피해 수치는 강화 보너스가 반영된 현재 공격력 기준으로, 마우스를 올린 시점에 계산한다.
            RebuildSkillRow(unit.Source, () => unit != null && unit.Source != null ? unit.EffectiveStats.attackPower : 0f);
        }

        private void RebuildSkillRow(CharacterData data, System.Func<float> attackPower)
        {
            ClearChildren(_unitSkillRow);

            if (data == null) return;

            int index = 0;
            foreach (var skill in new[] { data.activeSkill, data.passiveSkill })
            {
                if (!SkillText.IsShown(skill)) continue;
                var s = skill;
                CreateSkillChip(_unitSkillRow, s, index++, () => SkillText.Describe(s, attackPower()));
            }

            if (index == 0)
            {
                var none = CreateText(_unitSkillRow, "스킬 없음", new Vector2(0f, 1f), Vector2.zero);
                none.fontSize = 14;
                none.color = new Color(0.65f, 0.65f, 0.7f);
                none.raycastTarget = false;
            }
        }

        private void ShowTooltip(string text)
        {
            _tooltipText.text = text;
            _tooltipRect.gameObject.SetActive(true);

            // 고정 폭에서 줄바꿈된 글자 높이에 맞춰 창 높이를 정한다.
            const float padding = 8f;
            float height = _tooltipText.preferredHeight + padding * 2f;
            _tooltipRect.sizeDelta = new Vector2(_tooltipRect.sizeDelta.x, height);
            _tooltipRect.SetAsLastSibling();
            PositionTooltip();
        }

        private void HideTooltip()
        {
            if (_tooltipRect != null) _tooltipRect.gameObject.SetActive(false);
        }

        // 커서 오른쪽 위에 띄우되, 화면 밖으로 나가면 반대쪽으로 뒤집는다.
        private void PositionTooltip()
        {
            RectTransformUtility.ScreenPointToLocalPointInRectangle(_canvasRect, Input.mousePosition, null, out var local);
            var size = _tooltipRect.sizeDelta;
            var half = _canvasRect.rect.size / 2f;
            const float offset = 16f;

            float x = local.x + offset;
            float y = local.y + offset;
            if (x + size.x > half.x) x = local.x - offset - size.x;
            if (y + size.y > half.y) y = local.y - offset - size.y;

            // 뒤집어도 모서리 근처에선 삐져나올 수 있어서 마지막으로 화면 안쪽으로 붙인다.
            x = Mathf.Clamp(x, -half.x, half.x - size.x);
            y = Mathf.Clamp(y, -half.y, half.y - size.y);
            _tooltipRect.anchoredPosition = new Vector2(x, y);
        }

        // 단일 선택이면 스탯 텍스트를, 다중 선택이면 유닛 이름 목록을 보여준다.
        private void ShowSelectedList(bool show)
        {
            _selectedListRoot.SetActive(show);
            _unitInfoText.gameObject.SetActive(!show);
        }

        // 선택된 유닛 이름을 버튼으로 나열한다. 하나를 누르면 그 유닛만 선택되어 단일 선택 정보창으로 바뀐다.
        private void RebuildSelectedList(IReadOnlyList<Selectable> selection)
        {
            ClearChildren(_selectedListContent);

            foreach (var selectable in selection)
            {
                if (selectable == null || selectable.Unit == null || selectable.Unit.Source == null) continue;
                var target = selectable;
                CreateListButton(_selectedListContent, selectable.Unit.Source.characterName, () => OnSelectedListClicked(target));
            }
        }

        private void OnSelectedListClicked(Selectable selectable)
        {
            if (selectable == null || selectable.Unit == null || _selectionController == null) return;
            _selectionController.Select(selectable);
        }

        // 선택된 유닛에 대해 "판매"와 "조합: <다음 유닛>" 버튼을 다시 만든다.
        // 선택이 바뀔 때만 호출하면 되므로(체력 등과 달리 매 프레임 갱신할 필요 없음) HandleSelectionChanged에서만 부른다.
        // 판매 버튼은 한 줄 전체, 조합 버튼은 그 아래에 2열로 놓는다. 조합 대상이 많아 버튼 줄이 늘어나면
        // 정보창 높이도 그만큼 늘려서(위쪽으로 자람) 버튼이 창 밖으로 넘치지 않게 한다.
        private void RebuildUnitActionButtons(BattleUnit unit)
        {
            ClearChildren(_unitActionRow);

            int rows = 0;
            if (unit != null && unit.Source != null)
            {
                var data = unit.Source;

                // 노말~레어는 판매 옆에 "창고에 보관" 버튼 (필드에 있는 같은 유닛 전부를 창고로).
                if (UnitStorage.CanStore(data))
                {
                    CreateSmallButton(_unitActionRow, $"판매 ({SellRewardText(data)})", 0, 0, 2, () => OnSellClicked(unit, data));
                    CreateSmallButton(_unitActionRow, "창고에 보관 (모두)", 0, 1, 2, () => OnStoreClicked(data));
                }
                else
                {
                    CreateSmallButton(_unitActionRow, $"판매 ({SellRewardText(data)})", 0, 0, 1, () => OnSellClicked(unit, data));
                }
                rows = 1 + CreateFusionButtons(data, 1, target => OnUnitFuseClicked(unit, target));
            }

            ResizeUnitInfoPanel(rows);
        }

        // data를 재료로 쓰는 조합 버튼들을 firstRow 줄부터 2열로 만든다. 만든 줄 수를 돌려준다.
        private int CreateFusionButtons(CharacterData data, int firstRow, System.Action<CharacterData> onFuse)
        {
            if (_database == null) return 0;
            var targets = _database.FindFusionTargetsUsing(data);
            for (int i = 0; i < targets.Count; i++)
            {
                var target = targets[i];
                CreateSmallButton(_unitActionRow, $"조합: {target.characterName}", firstRow + i / 2, i % 2, 2, () => onFuse(target));
            }
            return (targets.Count + 1) / 2;
        }

        // ---- 창고 (노말~레어) ----

        /// <summary>창고 칸을 눌렀을 때: 그 유닛의 보관 수, 스킬, 꺼내기/조합 버튼을 정보창에 보여준다.</summary>
        public void ShowStorageEntry(CharacterData data)
        {
            if (data == null) return;
            _selectionController?.Select(null); // 필드 선택은 풀고 (이때 정보창이 한 번 닫힌다) 창고 정보창으로 다시 연다
            _storageEntry = data;
            _displayedUnit = null;
            _unitInfoPanel.SetActive(true);
            ShowSelectedList(false);

            var building = MRD.Building.Building.Instance;
            RebuildSkillRow(data, () => data.stats.attackPower * (building != null ? building.GetAttackBonusMultiplier(data.rarity) : 1f));

            ClearChildren(_unitActionRow);
            CreateSmallButton(_unitActionRow, "1마리 꺼내기", 0, 0, 2, () => OnWithdrawClicked(data, 1));
            CreateSmallButton(_unitActionRow, "모두 꺼내기", 0, 1, 2, () => OnWithdrawClicked(data, int.MaxValue));
            int rows = 1 + CreateFusionButtons(data, 1, OnStorageFuseClicked);
            ResizeUnitInfoPanel(rows);
            RefreshUnitInfoPanel();
        }

        private void OnStoreClicked(CharacterData data)
        {
            int stored = _game.StoreAllOnField(data);
            if (stored <= 0) return;
            ShowResult($"{data.characterName} {stored}마리를 창고에 보관했습니다");
            ShowStorageEntry(data);
        }

        private void OnWithdrawClicked(CharacterData data, int amount)
        {
            int taken = _game.WithdrawFromStorage(data, amount);
            if (taken <= 0) return;
            ShowResult($"{data.characterName} {taken}마리를 창고에서 꺼냈습니다");
            if (_game.Storage.GetCount(data) <= 0) CloseUnitPanel();
        }

        // 창고 정보창의 조합은 창고에 있는 유닛부터 재료로 쓴다. 결과 유닛은 평소처럼 웨이브 필드 중앙에 선다.
        private void OnStorageFuseClicked(CharacterData target)
        {
            var entry = _storageEntry;
            if (!_game.TryFuseCharacter(target, null, true)) { ShowFusionShortage(target); return; }
            ShowResult($"{target.characterName} 조합 성공!");
            if (entry == null || _game.Storage.GetCount(entry) <= 0) CloseUnitPanel();
        }

        // "도철 조합 재료 부족: 웨어울프 1, 보석 30"
        private void ShowFusionShortage(CharacterData target)
        {
            string missing = _game.DescribeFusionShortage(target);
            ShowResult(string.IsNullOrEmpty(missing)
                ? $"{target.characterName} 조합 실패"
                : $"{target.characterName} 조합 재료 부족: {missing}");
        }

        private void CloseUnitPanel()
        {
            _storageEntry = null;
            _displayedUnit = null;
            _unitInfoPanel.SetActive(false);
            RebuildUnitActionButtons(null);
            RebuildSkillRow(null);
        }

        // 다시 만들기 전에 기존 칸/버튼을 지운다. Destroy는 프레임 끝에 일어나므로 먼저 꺼서 레이아웃/판정에서 빼고,
        // 에디터 검증(플레이 모드 아님)에서는 즉시 지운다.
        private static void ClearChildren(Transform parent)
        {
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                var child = parent.GetChild(i).gameObject;
                child.SetActive(false);
                if (Application.isPlaying) Destroy(child);
                else DestroyImmediate(child);
            }
        }

        private void ResizeUnitInfoPanel(int actionRows)
        {
            float actionHeight = Mathf.Max(UnitActionAreaMinHeight, actionRows * (SmallButtonHeight + SmallButtonSpacing) - SmallButtonSpacing);
            _unitActionRowRect.sizeDelta = new Vector2(_unitActionRowRect.sizeDelta.x, actionHeight);
            _unitInfoPanelRect.sizeDelta = new Vector2(_unitInfoPanelRect.sizeDelta.x,
                UnitInfoPanelBaseHeight + (actionHeight - UnitActionAreaMinHeight));
        }

        // "+1925G +50보석"처럼 판매 시 돌려받는 재화 (보석은 조합에 보석이 든 유닛만).
        private string SellRewardText(CharacterData data)
        {
            int gems = _game.GetSellGems(data);
            return gems > 0 ? $"+{_game.GetSellValue(data)}G +{gems}보석" : $"+{_game.GetSellValue(data)}G";
        }

        private void OnSellClicked(BattleUnit unit, CharacterData data)
        {
            if (!_game.SellUnit(unit)) return;

            ShowResult($"{data.characterName} 판매 완료 ({SellRewardText(data)})");
            _displayedUnit = null;
            _unitInfoPanel.SetActive(false);
            RebuildUnitActionButtons(null);
        }

        // 재료/재화가 부족하면 무엇이 몇 개 모자란지 화면 위에 띄운다.
        // 이 버튼은 항상 선택 중인 unit 자신을 재료로 쓰는 조합이므로, 성공하면 그 유닛은 화면에서도 사라진다.
        private void OnUnitFuseClicked(BattleUnit sourceUnit, CharacterData target)
        {
            if (!_game.TryFuseCharacter(target, sourceUnit)) { ShowFusionShortage(target); return; }

            ShowResult($"{target.characterName} 조합 성공!");
            _displayedUnit = null;
            _unitInfoPanel.SetActive(false);
            RebuildUnitActionButtons(null);
        }

        // 단일 선택 중인 유닛의 체력 등은 매 프레임 바뀌므로 여기서 계속 갱신한다.
        private void RefreshUnitInfoPanel()
        {
            if (_storageEntry != null)
            {
                var building = MRD.Building.Building.Instance;
                float attack = _storageEntry.stats.attackPower * (building != null ? building.GetAttackBonusMultiplier(_storageEntry.rarity) : 1f);
                _unitInfoText.text =
                    $"{_storageEntry.characterName}  (창고 보관 {_game.Storage.GetCount(_storageEntry)}마리)\n" +
                    $"등급: {_storageEntry.rarity}\n" +
                    $"공격력: {attack:0}";
                return;
            }

            if (_displayedUnit == null) return;

            var unit = _displayedUnit.Unit;
            if (unit == null || unit.Source == null)
            {
                _unitInfoPanel.SetActive(false);
                _displayedUnit = null;
                return;
            }

            var s = unit.EffectiveStats;
            _unitInfoText.text =
                $"{unit.Source.characterName}\n" +
                $"등급: {unit.Source.rarity}\n" +
                $"공격력: {s.attackPower:0}";
        }

        private void OnSummonClicked(GachaTable table)
        {
            if (table == null) { ShowResult("소환 테이블이 설정되지 않았습니다"); return; }

            if (_game.TrySummon(table, out var result, out var failReason))
            {
                ShowResult($"{result.characterName} 획득! ({result.rarity})");
                return;
            }

            ShowResult(failReason switch
            {
                SummonFailReason.InsufficientCurrency =>
                    $"{(table.currency == GachaCurrency.Gold ? "골드" : "보석")}가 부족합니다 ({table.cost} 필요)",
                SummonFailReason.NoCandidates => "이 등급에는 아직 유닛이 없습니다",
                _ => "소환 실패",
            });
        }

        private void ShowResult(string message)
        {
            _resultText.text = message;
            _resultTextTimer = 3f;
        }

        // ---- UI 구성 (전부 코드로 생성) ----

        private void BuildTopBar(Transform parent)
        {
            _goldText = CreateText(parent, "골드: 0", new Vector2(0f, 1f), new Vector2(20f, -20f));
            _gemsText = CreateText(parent, "보석: 0", new Vector2(0f, 1f), new Vector2(20f, -50f));
            _roundText = CreateText(parent, "라운드: 0 / 0", new Vector2(0f, 1f), new Vector2(20f, -80f));
            _monsterCountText = CreateText(parent, "몬스터: 0 / 0", new Vector2(0f, 1f), new Vector2(20f, -110f));
            _raidText = CreateText(parent, "", new Vector2(0f, 1f), new Vector2(20f, -140f));

            _resultText = CreateText(parent, "", new Vector2(0.5f, 1f), new Vector2(0f, -20f));
            _resultText.alignment = TextAnchor.UpperCenter;
            _resultText.fontSize = 20;
            _resultText.color = new Color(1f, 0.9f, 0.3f);
        }

        private void BuildBottomBar(Transform parent, GachaTable goldSummon, GachaTable gemBasicSummon,
            GachaTable gemMidSummon, GachaTable gemAdvancedSummon)
        {
            float y = 60f;
            float width = 160f;
            float gap = 10f;
            float startX = -((width + gap) * 1.5f);

            CreateButton(parent, "골드 소환 (100G)", startX, y, width, () => OnSummonClicked(goldSummon));
            CreateButton(parent, "보석 소환 하급 (1)", startX + (width + gap), y, width, () => OnSummonClicked(gemBasicSummon));
            CreateButton(parent, "보석 소환 중급 (3)", startX + (width + gap) * 2f, y, width, () => OnSummonClicked(gemMidSummon));
            CreateButton(parent, "보석 소환 고급 (5)", startX + (width + gap) * 3f, y, width, () => OnSummonClicked(gemAdvancedSummon));

            // 랭크 미션 등 정식 재화 획득 수단이 아직 없어서, 테스트용으로 재화를 바로 지급하는 버튼.
            CreateButton(parent, "[테스트] 골드 +1000", startX, y - 60f, width, () => _game.GrantGold(1000));
            CreateButton(parent, "[테스트] 보석 +50", startX + (width + gap), y - 60f, width, () => _game.GrantGems(50));
            CreateButton(parent, "[테스트] 전설 소환", startX + (width + gap) * 2f, y - 60f, width, OnTestLegendSummonClicked);
        }

        // 재화 없이 전설 유닛을 무작위로 하나 소환한다 (밸런스·연출 확인용).
        private void OnTestLegendSummonClicked()
        {
            ShowResult(_game.TrySummonFreeOfRarity(Rarity.Legend, out var result)
                ? $"[테스트] {result.characterName} 획득! ({result.rarity})"
                : "전설 등급 유닛이 없습니다");
        }

        // 워크래프트3처럼 화면 하단에 선택한 유닛 정보를 보여주는 패널 (기본은 숨김).
        private void BuildUnitInfoPanel(Transform parent)
        {
            var panelGo = new GameObject("UnitInfoPanel");
            panelGo.transform.SetParent(parent, false);

            var rect = panelGo.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 0f);
            rect.anchorMax = new Vector2(0f, 0f);
            rect.pivot = new Vector2(0f, 0f);
            rect.anchoredPosition = new Vector2(20f, 120f);
            rect.sizeDelta = new Vector2(340f, UnitInfoPanelBaseHeight);
            _unitInfoPanelRect = rect;

            var image = panelGo.AddComponent<Image>();
            image.color = new Color(0.08f, 0.08f, 0.1f, 0.85f);
            image.raycastTarget = false; // 배경은 클릭을 통과시킨다 (버튼/스킬 칸만 클릭을 받고, 그 외 빈 곳은 뒤의 유닛/바닥으로)

            _unitInfoText = CreateText(panelGo.transform, "", new Vector2(0f, 1f), new Vector2(12f, -12f));
            _unitInfoText.fontSize = 18;
            _unitInfoText.rectTransform.sizeDelta = new Vector2(316f, 70f); // 이름/등급/공격력 3줄 (CreateText 기본값 덮어씀)
            _unitInfoText.raycastTarget = false; // 아래 스킬 칸의 마우스 올림을 가리지 않도록

            // 스킬 칸 줄 (정보 텍스트 바로 아래, 칸 2개까지 가로로).
            var skillRowGo = new GameObject("SkillRow");
            skillRowGo.transform.SetParent(panelGo.transform, false);
            var skillRowRect = skillRowGo.AddComponent<RectTransform>();
            skillRowRect.anchorMin = new Vector2(0f, 1f);
            skillRowRect.anchorMax = new Vector2(0f, 1f);
            skillRowRect.pivot = new Vector2(0f, 1f);
            skillRowRect.anchoredPosition = new Vector2(12f, -84f);
            skillRowRect.sizeDelta = new Vector2(316f, 26f);
            _unitSkillRow = skillRowGo.transform;

            // 판매/조합 버튼 영역. 패널 아래쪽에 붙어 있고, 버튼 줄 수에 따라 ResizeUnitInfoPanel이 높이를 늘린다.
            var actionRowGo = new GameObject("ActionButtons");
            actionRowGo.transform.SetParent(panelGo.transform, false);
            var actionRowRect = actionRowGo.AddComponent<RectTransform>();
            actionRowRect.anchorMin = new Vector2(0f, 0f);
            actionRowRect.anchorMax = new Vector2(0f, 0f);
            actionRowRect.pivot = new Vector2(0f, 0f);
            actionRowRect.anchoredPosition = new Vector2(12f, 12f);
            actionRowRect.sizeDelta = new Vector2(316f, UnitActionAreaMinHeight);
            _unitActionRow = actionRowGo.transform;
            _unitActionRowRect = actionRowRect;

            BuildSelectedList(panelGo.transform);

            _unitInfoPanel = panelGo;
            _unitInfoPanel.SetActive(false);
        }

        // 다중 선택 시 패널 안쪽 전체를 채우는 2열 이름 목록. 많이 선택하면 마우스 휠로 스크롤한다.
        private void BuildSelectedList(Transform panel)
        {
            var listGo = new GameObject("SelectedUnitList");
            listGo.transform.SetParent(panel, false);
            var listRect = listGo.AddComponent<RectTransform>();
            listRect.anchorMin = Vector2.zero;
            listRect.anchorMax = Vector2.one;
            listRect.offsetMin = new Vector2(12f, 12f);
            listRect.offsetMax = new Vector2(-12f, -12f);

            // 빈 공간은 클릭을 통과시킨다 (휠 스크롤은 이름 버튼 위에서 ScrollRect로 전달된다).
            listGo.AddComponent<RectMask2D>();

            var contentGo = new GameObject("Content");
            contentGo.transform.SetParent(listGo.transform, false);
            var contentRect = contentGo.AddComponent<RectTransform>();
            contentRect.anchorMin = new Vector2(0f, 1f);
            contentRect.anchorMax = new Vector2(1f, 1f);
            contentRect.pivot = new Vector2(0.5f, 1f);
            contentRect.anchoredPosition = Vector2.zero;
            contentRect.sizeDelta = Vector2.zero;

            var grid = contentGo.AddComponent<GridLayoutGroup>();
            grid.cellSize = new Vector2(154f, 26f); // 2열 + 간격 8 = 패널 안쪽 너비 316
            grid.spacing = new Vector2(8f, 4f);
            grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            grid.constraintCount = 2;
            contentGo.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var scroll = listGo.AddComponent<ScrollRect>();
            scroll.horizontal = false;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 20f;
            scroll.viewport = listRect;
            scroll.content = contentRect;

            _selectedListContent = contentGo.transform;
            _selectedListRoot = listGo;
            _selectedListRoot.SetActive(false);
        }

        // 스킬 칸에 마우스를 올렸을 때 커서 옆에 뜨는 작은 설명 창 (기본은 숨김).
        private void BuildSkillTooltip(Transform parent)
        {
            var go = new GameObject("SkillTooltip");
            go.transform.SetParent(parent, false);
            _tooltipRect = go.AddComponent<RectTransform>();
            _tooltipRect.anchorMin = new Vector2(0.5f, 0.5f);
            _tooltipRect.anchorMax = new Vector2(0.5f, 0.5f);
            _tooltipRect.pivot = Vector2.zero; // 좌하단 기준이라 PositionTooltip의 계산이 단순해진다
            _tooltipRect.sizeDelta = new Vector2(260f, 80f);

            var image = go.AddComponent<Image>();
            image.color = new Color(0.03f, 0.03f, 0.05f, 0.95f);
            image.raycastTarget = false; // 툴팁이 커서를 가려서 스킬 칸에서 마우스가 벗어난 걸로 처리되지 않도록

            _tooltipText = CreateText(go.transform, "", new Vector2(0f, 1f), new Vector2(8f, -8f));
            _tooltipText.rectTransform.sizeDelta = new Vector2(244f, 200f);
            _tooltipText.fontSize = 14;
            _tooltipText.supportRichText = true;
            _tooltipText.horizontalOverflow = HorizontalWrapMode.Wrap;
            _tooltipText.verticalOverflow = VerticalWrapMode.Overflow;
            _tooltipText.raycastTarget = false;

            go.SetActive(false);
        }

        // 스킬 하나를 보여주는 칸. 마우스를 올리면 getTooltipText로 만든 설명을 툴팁으로 띄운다.
        private void CreateSkillChip(Transform parent, SkillData skill, int index, System.Func<string> getTooltipText)
        {
            const float width = 154f;
            const float spacing = 8f;

            var go = new GameObject("Skill_" + skill.skillName);
            go.transform.SetParent(parent, false);
            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2((width + spacing) * index, 0f);
            rect.sizeDelta = new Vector2(width, 26f);

            go.AddComponent<Image>().color = SkillText.TypeColor(skill.skillType); // 레이캐스트 대상 = 마우스 올림 감지 영역
            go.AddComponent<SkillTooltipTrigger>().Initialize(getTooltipText, ShowTooltip, HideTooltip);

            var textGo = new GameObject("Label");
            textGo.transform.SetParent(go.transform, false);
            var textRect = textGo.AddComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(4f, 0f);
            textRect.offsetMax = new Vector2(-4f, 0f);

            var txt = textGo.AddComponent<Text>();
            txt.text = skill.skillName;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.fontSize = 14;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
            txt.raycastTarget = false;
        }

        private void BuildGameOverPanel(Transform parent)
        {
            var panelGo = new GameObject("GameOverPanel");
            panelGo.transform.SetParent(parent, false);
            var rect = panelGo.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            var image = panelGo.AddComponent<Image>();
            image.color = new Color(0f, 0f, 0f, 0.75f);

            _gameOverText = CreateText(panelGo.transform, "", new Vector2(0.5f, 0.5f), Vector2.zero);
            _gameOverText.alignment = TextAnchor.MiddleCenter;
            _gameOverText.fontSize = 40;
            _gameOverText.color = Color.white;
            _gameOverText.GetComponent<RectTransform>().sizeDelta = new Vector2(800f, 200f);

            _gameOverPanel = panelGo;
            _gameOverPanel.SetActive(false);
        }

        private static Canvas CreateCanvas()
        {
            var canvasGo = new GameObject("HUD_Canvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);

            canvasGo.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        private static void EnsureEventSystem()
        {
            if (Object.FindFirstObjectByType<EventSystem>() != null) return;

            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
            go.AddComponent<StandaloneInputModule>();
        }

        private static Text CreateText(Transform parent, string text, Vector2 anchor, Vector2 anchoredPos)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);

            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = anchor;
            rect.anchoredPosition = anchoredPos;
            rect.sizeDelta = new Vector2(400f, 36f);

            var txt = go.AddComponent<Text>();
            txt.text = text;
            txt.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            txt.fontSize = 22;
            txt.alignment = TextAnchor.UpperLeft;
            txt.color = Color.white;
            // 표시용 글자는 클릭을 막지 않는다. 글자 칸(400x36)이 실제 글자보다 훨씬 넓어서,
            // 막으면 그 아래(왼쪽 위 골드/보석 줄 주변 등)에 있는 유닛을 클릭하거나 이동 명령을 내릴 수 없었다.
            txt.raycastTarget = false;
            return txt;
        }

        private static void CreateButton(Transform parent, string label, float x, float y, float width, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("Button_" + label);
            go.transform.SetParent(parent, false);

            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.anchoredPosition = new Vector2(x, y);
            rect.sizeDelta = new Vector2(width, 44f);

            var image = go.AddComponent<Image>();
            image.color = new Color(0.15f, 0.16f, 0.22f, 0.95f);

            var button = go.AddComponent<Button>();
            button.onClick.AddListener(onClick);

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
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
        }

        // 유닛 정보창의 판매/조합 버튼처럼, 부모 영역(_unitActionRow) 안에서 row번째 줄의 column번째 칸(columns칸 중)에 놓이는 작은 버튼.
        private static void CreateSmallButton(Transform parent, string label, int row, int column, int columns,
            UnityEngine.Events.UnityAction onClick)
        {
            const float areaWidth = 316f;
            const float columnGap = 8f;
            float width = (areaWidth - columnGap * (columns - 1)) / columns;

            var go = new GameObject("Button_" + label);
            go.transform.SetParent(parent, false);

            var rect = go.AddComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2((width + columnGap) * column, -(SmallButtonHeight + SmallButtonSpacing) * row);
            rect.sizeDelta = new Vector2(width, SmallButtonHeight);

            var image = go.AddComponent<Image>();
            image.color = new Color(0.2f, 0.22f, 0.3f, 0.95f);

            var button = go.AddComponent<Button>();
            button.onClick.AddListener(onClick);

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
            txt.fontSize = 14;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
        }

        // 다중 선택 목록의 이름 버튼. 크기/위치는 부모의 GridLayoutGroup이 정한다.
        private static void CreateListButton(Transform parent, string label, UnityEngine.Events.UnityAction onClick)
        {
            var go = new GameObject("Button_" + label);
            go.transform.SetParent(parent, false);
            go.AddComponent<RectTransform>();

            var image = go.AddComponent<Image>();
            image.color = new Color(0.2f, 0.22f, 0.3f, 0.95f);

            var button = go.AddComponent<Button>();
            button.onClick.AddListener(onClick);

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
            txt.fontSize = 14;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.color = Color.white;
        }
    }
}
