using System.Collections.Generic;
using UnityEngine;
using MRD.Data;
using MRD.Battle;
using MRD.Wave;
using MRD.Control;
using MRD.Gacha;
using MRD.UI;
using MRD.Building;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace MRD.Game
{
    /// <summary>
    /// 씬에 하나만 놓고 Play를 누르면 GameManager를 자동으로 구성해서 바로 눈으로 확인할 수 있게
    /// 해주는 임시 부트스트랩. 필드를 비워두면 에디터에서는 알려진 경로의 기본 에셋을 자동으로
    /// 불러온다 (플레이스홀더 단계에서 빠르게 확인하기 위한 용도 - 정식 시작 화면이 생기면 대체될 자리).
    /// </summary>
    public class GameBootstrap : MonoBehaviour
    {
        [Header("난이도 설정 (비워두면 쉬움 난이도 EasyWaveConfig를 자동으로 불러온다)")]
        [Tooltip("스폰 간격, 몬스터 이동속도 배율, 처치 골드 증가량, 시작 재화, 레이드 설정이 들어 있다")]
        [SerializeField] private WaveConfig waveConfig;

        [Header("유닛 이동속도 (플레이 중에 바꿔도 바로 반영된다)")]
        [SerializeField] private float unitMoveSpeed = 5f;

        /// <summary>유닛 모델 배율 기본값 (에디터 도구가 걷기 보폭을 계산할 때도 같은 값을 쓴다).</summary>
        public const float DefaultUnitVisualSize = 2.4f;
        public const float DefaultHiddenUnitVisualSize = 3.6f;

        // 오오라·충돌 반경은 이 크기(초기 유닛 크기)를 기준으로 만들어서, 실제 크기에 비례해 키운다.
        private const float ReferenceVisualSize = 1.2f;

        [Header("유닛 크기 (모델 배율). 히든은 몸집을 더 크게 키워서 한눈에 보이게 한다")]
        [SerializeField] private float unitVisualSize = DefaultUnitVisualSize;
        [SerializeField] private float hiddenUnitVisualSize = DefaultHiddenUnitVisualSize;

        [Header("비워두면 에디터에서 기본 에셋을 자동으로 불러온다")]
        [SerializeField] private MonsterData lineMonsterTemplate;
        [SerializeField] private MonsterData bossTemplate;
        [SerializeField] private MonsterData raidBossTemplate;
        [SerializeField] private List<CharacterData> starterRoster = new List<CharacterData>();

        [Header("소환/조합 (비워두면 자동 로드)")]
        [SerializeField] private CharacterDatabase characterDatabase;
        [SerializeField] private AudioLibrary audioLibrary;
        [SerializeField] private GachaTable goldSummonTable;
        [SerializeField] private GachaTable gemBasicSummonTable;
        [SerializeField] private GachaTable gemMidSummonTable;
        [SerializeField] private GachaTable gemAdvancedSummonTable;

        [Header("배치 격자 (몬스터 순찰 경로 한가운데에 놓인다 - 몬스터가 격자를 둘러싸고 돈다)")]
        [SerializeField] private int gridWidth = 10;
        [SerializeField] private int gridHeight = 6;
        [SerializeField] private float gridCellSize = 1.5f;

        [Header("몬스터 순찰 경로 (바닥 위 직사각형 루프, 죽을 때까지 계속 돈다 - 폭/깊이/중심을 각각 조절 가능)")]
        [SerializeField] private float patrolHalfWidth = 14f;
        [SerializeField] private float patrolHalfDepth = 12f;
        [SerializeField] private float patrolCenterX = 0f;
        [SerializeField] private float patrolCenterZ = 3f;

        [Header("배경 (비워두면 자동 로드, 없으면 임시 평면 바닥을 깐다)")]
        [SerializeField] private GameObject islandModel; // 윗면이 Y=0, 중심이 원점에 오도록 맞춰둔 운무 고원 섬 본체
        [SerializeField] private Texture2D groundTexture; // 섬 윗면을 덮는 반복 풀밭 텍스처
        [SerializeField] private Texture2D pathTexture; // 순찰 경로를 흙길로 표시하는 반복 텍스처
        [SerializeField] private float groundTileSize = 6f; // 텍스처 한 장이 덮는 바닥 크기(월드 단위) - 작을수록 무늬가 잘다
        [SerializeField] private Shader groundBlendShader; // 풀밭과 흙길을 경계 없이 섞어 칠하는 셰이더 (MRD/GroundBlend)
        [SerializeField] private float pathHalfWidth = 1.2f; // 흙길 반폭 - 가장자리는 노이즈로 흔들리며 번진다

        [Header("섬 장식 (비워두면 자동 로드, 없는 것은 건너뛴다) - 모델은 바닥 Y=0, 중심 원점, 게임 크기로 맞춰뒀다")]
        [SerializeField] private GameObject pillarAModel;      // 붉은 부적 바위 기둥 (높이 4)
        [SerializeField] private GameObject pillarBModel;      // 푸른 부적 쌍봉 기둥 (높이 3)
        [SerializeField] private GameObject rockRoundModel;
        [SerializeField] private GameObject rockAngularModel;
        [SerializeField] private GameObject rockFlatModel;     // 납작 돌 무더기
        [SerializeField] private GameObject centerBedrockModel; // 유닛 배치 중심에 묻는 암반 (지름 7, 두께 1)

        // 보스 레이드 장소를 웨이브 지역에서 X축으로 얼마나 떨어뜨릴지 (SetupRaid, 미니맵 범위 계산에서 함께 사용).
        // 웨이브 바닥(50x50) 오른쪽 끝에서 10 정도만 띄워서 가까이 붙인다.
        private const float RaidOffsetX = 50f;

        private GameManager _game;
        private SkillEffects _skillEffects;
        private bool _pathPaintedOnGround; // 섬 바닥 셰이더가 흙길까지 칠했으면 순찰 경로 판을 따로 깔지 않는다
        private static readonly Color DefaultWingWaveColor = new Color(1f, 0.5f, 0.2f);

        // 인스펙터에서 유닛 이동속도를 바꾸면 이미 배치된 유닛에도 바로 적용한다.
        private void OnValidate()
        {
            if (Application.isPlaying) UnitMover.SetMoveSpeedForAll(unitMoveSpeed);
        }

        private void Start()
        {
#if UNITY_EDITOR
            AutoLoadMissingReferences();
#endif
            SetupCamera();
            DrawPatrolPathVisual();
            PlaceDecorations();
            var selectionController = gameObject.AddComponent<SelectionController>();
            gameObject.AddComponent<CameraEdgePan>();
            gameObject.AddComponent<CameraZoom>();
            // 레이드 장소(웨이브 지역에서 +RaidOffsetX만큼 떨어진 곳, 같은 크기)까지 한 화면에 다 들어오도록 범위를 잡는다.
            gameObject.AddComponent<MinimapUI>().Initialize(Camera.main, patrolCenterX, patrolCenterZ, patrolHalfWidth, patrolHalfDepth, RaidOffsetX);

            var gameGo = new GameObject("GameManager");
            _game = gameGo.AddComponent<GameManager>();
            _game.Configure(gridWidth, gridHeight, waveConfig, lineMonsterTemplate, bossTemplate, bossTemplate);
            _game.SetCharacterDatabase(characterDatabase);
            _skillEffects = new GameObject("SkillEffects").AddComponent<SkillEffects>();
            _skillEffects.Initialize(_game.CombatManager);
            // 스킬 이펙트는 시전 동작이 내려치는 순간에 맞춰 터뜨리고, 시전자는 스킬 발동 때 시전 동작을 한다.
            _skillEffects.ActiveImpactDelay = caster =>
            {
                var motion = caster != null ? caster.GetComponent<UnitAttackMotion>() : null;
                return motion != null ? motion.SkillStrikeDelay : 0f;
            };
            _game.CombatManager.OnSkillEffect += HandleSkillCastMotion;
            // 배경음과 스킬 효과음 (효과음은 스킬 이펙트와 같은 순간에 터진다). 카메라가 레이드 장소 쪽을 보면 레이드 음악으로 바뀐다.
            var gameAudio = gameObject.AddComponent<GameAudio>();
            gameAudio.Initialize(audioLibrary, _game.CombatManager, _game, _skillEffects.ActiveImpactDelay,
                () => Camera.main != null && Camera.main.transform.position.x > patrolCenterX + RaidOffsetX * 0.5f);
            _game.CombatManager.OnAttackPerformed += HandleAttackPerformed;

            _game.PlacementGrid.OnUnitPlaced += HandleUnitPlaced;
            _game.WaveSpawner.OnMonsterSpawned += HandleMonsterSpawned;
            _game.WaveSpawner.OnRoundStarted += HandleRoundStarted;
            _game.OnGoldChanged += gold => Debug.Log($"[MRD] 골드: {gold}");
            _game.OnGameEnded += (victory, reason) => Debug.Log(victory ? $"[MRD] 승리! {reason}" : $"[MRD] 패배: {reason}");

            var hud = gameObject.AddComponent<GameHud>();
            hud.Initialize(_game, selectionController, characterDatabase, goldSummonTable,
                gemBasicSummonTable, gemMidSummonTable, gemAdvancedSummonTable);
            var fusionBook = gameObject.AddComponent<FusionBookUI>();
            fusionBook.Initialize(characterDatabase);
            // ESC: 조합서가 열려 있으면 닫고, 아니면 설정창(음량, 계속하기/게임 종료)을 여닫는다.
            gameObject.AddComponent<SettingsUI>().Initialize(gameAudio, fusionBook);

            SetupUpgradeBuilding();
            SetupStorageYard(hud);
            PlaceStarterRoster();
            hud.SetRaidManager(SetupRaid());

            _game.StartGame();
            if (waveConfig != null)
            {
                _game.GrantGold(waveConfig.startingGold);
                _game.GrantGems(waveConfig.startingGems);
            }
            Debug.Log("[MRD] 게임 시작");
        }

        private void PlaceStarterRoster()
        {
            int x = 0;
            foreach (var data in starterRoster)
            {
                if (data == null) continue;
                _game.PlaceUnit(x, 0, data, out _);
                _game.Inventory.Add(data); // 배치한 유닛은 보유 중인 것으로 취급 (조합 재료 등으로 바로 쓸 수 있게)
                x++;
            }
        }

        // 등급별로 강화 가능한 건물: 몬스터 순찰 경로 왼쪽 바깥에 큐브로 세워두고, 클릭하면
        // 노말~히든 등급 전부를 한 번에 보여주는 강화 패널이 뜬다 (한 등급당 최대 Building.MaxUpgradeLevel번).
        private void SetupUpgradeBuilding()
        {
            const float size = 2f;
            const float margin = 3f; // 순찰 경로 테두리(노란 큐브)와 겹치지 않도록 띄우는 여백
            float x = patrolCenterX - patrolHalfWidth - margin;
            var basePos = new Vector3(x, 0f, patrolCenterZ);

            var buildingGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            buildingGo.name = "UpgradeBuilding";
            buildingGo.transform.position = basePos + new Vector3(0f, size / 2f, 0f);
            buildingGo.transform.localScale = new Vector3(size, size, size);

            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            buildingGo.GetComponent<Renderer>().material = new Material(shader) { color = new Color(0.9f, 0.7f, 0.1f) };

            var building = buildingGo.AddComponent<MRD.Building.Building>();

            var upgradeUiGo = new GameObject("BuildingUpgradeUI");
            var upgradeUi = upgradeUiGo.AddComponent<BuildingUpgradeUI>();
            upgradeUi.Initialize(_game);

            var clickTarget = buildingGo.AddComponent<BuildingClickTarget>();
            clickTarget.OnClicked += () => upgradeUi.Show(building);
        }

        // 노말~레어 유닛 창고: 몬스터 순찰 경로 아래쪽(화면 아래) 바닥에 유닛마다 한 칸씩 깐다.
        // 칸을 누르면 그 유닛의 창고 정보창(꺼내기/조합)이 열린다.
        private void SetupStorageYard(GameHud hud)
        {
            if (characterDatabase == null) return;
            var yard = new GameObject("StorageYard").AddComponent<StorageYard>();
            var firstRow = new Vector3(patrolCenterX, 0f, patrolCenterZ - patrolHalfDepth - 3f);
            yard.Build(_game, characterDatabase, firstRow);
            yard.OnCellClicked += hud.ShowStorageEntry;
        }

        // 보스 레이드: 순찰 경로 안쪽 한 구석에 입구 포탈을 두고, 웨이브 지역 오른쪽 가까이에
        // 순찰 경로와 같은 크기의 레이드 장소를 만든다. 보스는 레이드 장소 한가운데, 귀환 포탈은 보스 바로 앞에 둬서
        // 레이드에 들어간 유닛이 보스를 둘러싸되 출구와 가까운 쪽부터 서고, 돌아올 땐 웨이브 지역 중앙에 내려선다.
        private RaidManager SetupRaid()
        {
            const float margin = 2f;
            const float bossToExit = 4.5f;   // 보스 중심 -> 귀환 포탈 거리
            const float arrivalRadius = 2f;  // 보스 중심 -> 도착 유닛 거리 (기본 사거리 2.5 안쪽이라 바로 공격 가능)

            var raidCenter = new Vector3(patrolCenterX + RaidOffsetX, 0f, patrolCenterZ);
            CreateFlatGround(raidCenter, patrolHalfWidth, patrolHalfDepth, new Color(0.16f, 0.12f, 0.2f));

            // 순찰 경로 안쪽, 오른쪽 위 구석에 입구를 둔다 (경계선에 딱 붙지 않도록 margin만큼 안쪽으로).
            var entrancePos = new Vector3(patrolCenterX + patrolHalfWidth - margin, 0f, patrolCenterZ + patrolHalfDepth - margin);
            var bossPos = raidCenter;
            var returnPos = bossPos + new Vector3(0f, 0f, -bossToExit);
            var waveCenter = new Vector3(patrolCenterX, 0f, patrolCenterZ);

            var entranceGo = new GameObject("RaidEntrancePortal");
            entranceGo.transform.position = entrancePos;
            UnitVisual.AttachCube(entranceGo.transform, new Color(0.6f, 0.2f, 0.9f), 1.2f);
            var entrancePortal = entranceGo.AddComponent<RaidPortal>();
            entrancePortal.Setup(bossPos, arrivalRadius, returnPos);

            var returnGo = new GameObject("RaidReturnPortal");
            returnGo.transform.position = returnPos;
            UnitVisual.AttachCube(returnGo.transform, new Color(0.2f, 0.8f, 0.9f), 1.2f);
            var returnPortal = returnGo.AddComponent<RaidPortal>();
            returnPortal.Setup(waveCenter);

            var raidManagerGo = new GameObject("RaidManager");
            var raidManager = raidManagerGo.AddComponent<RaidManager>();
            raidManager.Setup(_game, raidBossTemplate, bossPos, entrancePortal, returnPortal, waveConfig);
            return raidManager;
        }

        // CreateGround와 같은 방식이지만, 위치/크기/색을 지정할 수 있는 버전 (레이드 장소용).
        private static void CreateFlatGround(Vector3 center, float halfWidth, float halfDepth, Color color)
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "RaidGround";
            ground.transform.position = center;
            ground.transform.localScale = new Vector3(halfWidth * 2f / 10f, 1f, halfDepth * 2f / 10f); // 기본 10x10 평면 기준 스케일 환산

            var renderer = ground.GetComponent<Renderer>();
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            renderer.material = new Material(shader) { color = color };
        }

        private void HandleUnitPlaced(int x, int y, BattleUnit unit)
        {
            // 격자의 x/y 인덱스를 바닥(X-Z 평면) 좌표로 매핑한다. Y(높이)는 항상 0.
            // 슬롯 (0,0)이 곧 스폰 지점(순찰 경로 한가운데)이고, PlacementGrid가 그 지점에서
            // 가장 가까운 빈 슬롯을 찾아주므로 여기서는 그대로 배율만 곱해서 좌표를 옮기면 된다.
            // 유닛은 큼직하게(일반 2.4), 히든은 그보다 더 크게(3.6) 키운다. 충돌 반경과 오오라도 몸집에 비례한다.
            bool isHidden = unit.Source.rarity == Rarity.Hidden;
            float size = isHidden ? hiddenUnitVisualSize : unitVisualSize;
            float sizeRatio = size / ReferenceVisualSize;
            float radius = UnitMover.ReferenceRadius * sizeRatio;

            // 슬롯 좌표가 아니라, 웨이브 필드 중앙에서 실제로 비어 있는 가장 가까운 자리에 세운다.
            // (유닛을 경로로 옮겨도 원래 슬롯은 "사용 중"으로 남아서, 슬롯 좌표를 쓰면 중앙이 비어 있어도 바깥쪽에 생겼다.)
            unit.transform.position = FindFreeSpawnSpot(radius, unit.Source.isFlying);
            var renderer = UnitVisual.AttachVisual(unit.transform, unit.Source.visualPrefab, new Color(0.3f, 0.5f, 1f), size);

            var mover = unit.gameObject.AddComponent<UnitMover>();
            mover.SetMoveSpeed(unitMoveSpeed);
            mover.SetRadius(radius);                 // 몸집만큼 다른 유닛과 떨어져 선다
            mover.SetFlying(unit.Source.isFlying);   // 새·용처럼 나는 유닛은 지상 유닛과 부딪히지 않는다
            var selectable = unit.gameObject.AddComponent<Selectable>();
            selectable.Initialize(unit, renderer);

            // 전설은 은은한 금빛 고리, 히든은 화려한 오오라를 발밑에 깐다 (몸집에 맞춰 키운다).
            var aura = UnitAura.AttachIfNeeded(unit.transform, unit.Source);
            if (aura != null) aura.transform.localScale = Vector3.one * sizeRatio;

            // 척추 뼈(Spine00~)가 있는 뱀 모델은 머리가 지나간 S자 길을 몸통과 꼬리가 그대로 따라가게 한다.
            var visual = unit.transform.Find("Visual");
            if (visual != null && HasSnakeSpine(visual))
            {
                var serpent = visual.gameObject.AddComponent<SnakeLocomotion>();
                serpent.Initialize(unit.transform);
                // 용(청룡 등)은 공중에 떠서 머리에서 꼬리로 흐르는 물결을 타며 난다.
                float flight = unit.Source.serpentFlightHeight * size; // 몸집에 비례한 높이로 뜬다
                if (flight > 0f) serpent.EnableFlight(flight, flight * 0.4f);
            }

            // 평타 때 대상 쪽으로 돌아서 체형에 맞는 공격 동작을 한다 (뼈가 없는 모델은 몸통만 덮친다).
            if (visual != null)
            {
                var attackMotion = unit.gameObject.AddComponent<UnitAttackMotion>();
                attackMotion.Initialize(visual, mover, unit.Source.attackStyle, unit.Source.skillMotion);
                // 주작: 날개로 홰치는 순간 공격 범위만큼 오오라 파동이 퍼진다.
                if (attackMotion.Style == AttackStyle.WingBeat)
                {
                    var waveColor = unit.Source.auraColor.a > 0f ? unit.Source.auraColor : DefaultWingWaveColor;
                    waveColor.a = 1f;
                    attackMotion.OnStrike += m =>
                    {
                        if (unit == null || _skillEffects == null) return;
                        _skillEffects.AttackWave(unit.transform.position, unit.EffectiveStats.attackRange, waveColor);
                    };
                }
            }

            // 리깅된 모델(Animator 있음)만 이동 중에만 걷기 애니메이션이 나오도록 동기화한다.
            var animator = unit.GetComponentInChildren<Animator>();
            if (animator != null)
                unit.gameObject.AddComponent<UnitAnimatorSync>().Initialize(animator, mover, unit.Source.walkGroundSpeed);

            if (visual != null && unit.Source.proceduralBirdFlight)
            {
                // 주작: 클립 대신 코드로 만든 날갯짓 비행 (제자리에선 느리게, 이동 중엔 빠르게 몸을 숙이고).
                unit.gameObject.AddComponent<BirdFlightMotion>().Initialize(mover, visual);
            }
            else if (isHidden && visual != null && animator != null)
            {
                // 히든은 멈춰 있어도 숨쉬고 고개를 돌리고 꼬리를 흔든다 (청룡은 비행 물결이 그 역할을 한다).
                unit.gameObject.AddComponent<CreatureIdleMotion>().Initialize(mover, visual);
            }

            // 현무 등딱지의 뱀처럼, 모델에 뱀 뼈를 심어 둔 유닛은 그 뱀이 따로 꿈틀댄다.
            if (visual != null && ShellSerpentMotion.HasSerpent(visual))
                unit.gameObject.AddComponent<ShellSerpentMotion>().Initialize(visual);
        }

        // 웨이브 필드 중앙부터 원을 넓혀가며, 같은 층(지상/공중) 유닛과 겹치지 않는 첫 자리를 찾는다.
        // 몬스터 순찰 경로 안쪽(경로에서 한 칸 떨어진 곳까지)만 쓴다.
        private Vector3 FindFreeSpawnSpot(float radius, bool flying)
        {
            var center = new Vector3(patrolCenterX, 0f, patrolCenterZ);
            float step = Mathf.Max(radius * 2f, UnitMover.SeparationDistance);
            float maxX = patrolHalfWidth - 1.5f, maxZ = patrolHalfDepth - 1.5f;
            for (int ring = 0; ring < 60; ring++)
            {
                float r = ring * step;
                int count = ring == 0 ? 1 : Mathf.Max(6, Mathf.FloorToInt(2f * Mathf.PI * r / step));
                for (int i = 0; i < count; i++)
                {
                    float angle = i * 2f * Mathf.PI / count;
                    var spot = center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * r;
                    if (Mathf.Abs(spot.x - center.x) > maxX || Mathf.Abs(spot.z - center.z) > maxZ) continue;
                    if (UnitMover.IsSpotFree(spot, radius, flying)) return spot;
                }
            }
            return center;
        }

        private static bool HasSnakeSpine(Transform visual)
        {
            foreach (var t in visual.GetComponentsInChildren<Transform>())
                if (t.name == "Spine00") return true;
            return false;
        }

        private static void HandleSkillCastMotion(SkillEffectEvent e)
        {
            if (!e.IsActive || e.Caster == null) return;
            var motion = e.Caster.GetComponent<UnitAttackMotion>();
            if (motion == null) return;
            Vector3? target = null;
            if (e.Targets != null && e.Targets.Count > 0 && !(e.Targets[0] is Object o && o == null)) target = e.Targets[0].Position;
            motion.PlaySkill(target);
        }

        private static void HandleAttackPerformed(BattleUnit attacker, Vector3 targetPosition)
        {
            if (attacker == null) return;
            var motion = attacker.GetComponent<UnitAttackMotion>();
            if (motion == null) return;
            float speed = attacker.EffectiveStats.attackSpeed;
            motion.Play(targetPosition, speed > 0f ? 1f / speed : 1f);
        }

        private void HandleMonsterSpawned(EnemyUnit enemy)
        {
            bool isBoss = enemy.Source.isBoss;
            var color = isBoss ? new Color(0.8f, 0.1f, 0.1f) : new Color(0.9f, 0.5f, 0.1f);
            float size = isBoss ? 1.4f : 0.8f;

            UnitVisual.AttachCube(enemy.transform, color, size);
            enemy.gameObject.AddComponent<EnemyUnitView>().Setup(enemy, BuildPatrolPath(), enemy.Source.moveSpeed, waveConfig);
            enemy.gameObject.AddComponent<EnemyStatusFx>();
        }

        // 첫 꼭짓점(왼쪽 위)이 스폰 지점이 된다 (EnemyUnitView는 항상 corners[0]에서 출발한다).
        // 왼쪽 위 -> 왼쪽 아래 -> 오른쪽 아래 -> 오른쪽 위 순서라 화면상 시계 반대 방향으로 돈다.
        private Vector3[] BuildPatrolPath()
        {
            float xMin = patrolCenterX - patrolHalfWidth;
            float xMax = patrolCenterX + patrolHalfWidth;
            float zMin = patrolCenterZ - patrolHalfDepth;
            float zMax = patrolCenterZ + patrolHalfDepth;
            return new[]
            {
                new Vector3(xMin, 0f, zMax), // 왼쪽 위 (스폰 지점)
                new Vector3(xMin, 0f, zMin), // 왼쪽 아래
                new Vector3(xMax, 0f, zMin), // 오른쪽 아래
                new Vector3(xMax, 0f, zMax), // 오른쪽 위
            };
        }

        // 몬스터가 순찰하는 경로를 바닥 위에 밝은 색 테두리로 그려서 한눈에 보이게 한다.
        // LineRenderer는 카메라 각도에 따라 이어지는 부분이 끊겨 보이는 문제가 반복돼서,
        // 대신 이미 검증된 큐브 프리미티브 4개(네 변)를 바닥에 눕혀서 테두리를 만든다.
        private void DrawPatrolPathVisual()
        {
            if (_pathPaintedOnGround) return;

            float xMin = patrolCenterX - patrolHalfWidth;
            float xMax = patrolCenterX + patrolHalfWidth;
            float zMin = patrolCenterZ - patrolHalfDepth;
            float zMax = patrolCenterZ + patrolHalfDepth;

            // 흙길 텍스처가 있으면 몬스터가 지나다니는 넓은 흙길로, 없으면 예전처럼 노란 테두리로 그린다.
            bool dirt = pathTexture != null;
            float thickness = dirt ? 2.4f : 0.8f; // 노란 테두리는 일반 몬스터 큐브 크기와 맞춘 값
            float height = dirt ? 0.02f : 0.1f; // 바닥에 거의 붙어있는 얇은 두께
            float y = dirt ? 0.03f : height / 2f; // 흙길은 풀밭 바닥(0.02) 바로 위에 깐다
            var color = new Color(1f, 0.9f, 0.15f); // 바닥/유닛 색과 구분되는 밝은 노란색

            // 네 변의 길이에 두께만큼을 더해서 모서리에서 서로 겹치게 만들어, 이음매에 빈틈이 생기지 않게 한다.
            CreatePathSegment(new Vector3((xMin + xMax) / 2f, y, zMin), new Vector3(xMax - xMin + thickness, height, thickness), color);
            CreatePathSegment(new Vector3((xMin + xMax) / 2f, y, zMax), new Vector3(xMax - xMin + thickness, height, thickness), color);
            CreatePathSegment(new Vector3(xMin, y, (zMin + zMax) / 2f), new Vector3(thickness, height, zMax - zMin + thickness), color);
            CreatePathSegment(new Vector3(xMax, y, (zMin + zMax) / 2f), new Vector3(thickness, height, zMax - zMin + thickness), color);
        }

        private void CreatePathSegment(Vector3 position, Vector3 scale, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "PatrolPathSegment";
            go.transform.position = position;
            go.transform.localScale = scale;

            var collider = go.GetComponent<Collider>();
            if (collider != null) Object.Destroy(collider); // 선택 판정은 화면좌표 기반이라 콜라이더가 필요 없다

            var renderer = go.GetComponent<Renderer>();
            if (pathTexture != null)
            {
                renderer.material = CreateTiledMaterial(pathTexture, scale.x, scale.z);
                return;
            }
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            renderer.material = new Material(shader) { color = color };
        }

        // 크기가 width x depth인 면에 텍스처가 groundTileSize마다 한 번씩 반복되도록 타일링한 조명 받는 재질.
        private Material CreateTiledMaterial(Texture2D texture, float width, float depth)
        {
            // 2D 템플릿 프로젝트라 이미지가 스프라이트(Clamp)로 임포트되면 첫 칸 밖이 가장자리 픽셀로 늘어나 줄무늬가 된다.
            texture.wrapMode = TextureWrapMode.Repeat;
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader)
            {
                mainTexture = texture,
                mainTextureScale = new Vector2(width / groundTileSize, depth / groundTileSize),
            };
            material.SetFloat("_Smoothness", 0f); // 흙/풀이 번들거리지 않게
            return material;
        }

        private static void HandleRoundStarted(int round, bool isLeftBoss, bool isRightBoss)
        {
            string suffix = isLeftBoss ? " (좌측 보스)" : isRightBoss ? " (우측 보스)" : "";
            Debug.Log($"[MRD] {round}라운드 시작{suffix}");
        }

        // 순찰 경로(=배치 격자를 둘러싼 플레이 영역) 전체가 화면에 넉넉히 들어오도록,
        // 경로의 중심(patrolCenterX/Z)을 바라보되 폭/깊이 중 큰 쪽에 비례해서 카메라를 뒤로 뺀다.
        // 순찰 경로 크기를 Inspector에서 바꿔도 카메라가 항상 알아서 다시 맞춰진다.
        private void SetupCamera()
        {
            if (islandModel != null)
                CreateIsland();
            else
                CreateGround();

            var cam = Camera.main;
            if (cam == null) return;

            float span = Mathf.Max(patrolHalfWidth, patrolHalfDepth) * 2f;
            var lookAt = new Vector3(patrolCenterX, 0f, patrolCenterZ);

            cam.orthographic = false;
            cam.fieldOfView = 50f;
            cam.transform.position = lookAt + new Vector3(0f, span * 1.0f, -span * 0.5f);
            cam.transform.LookAt(lookAt);
        }

        // 3D 공간에서 오브젝트들이 허공에 떠 있는 것처럼 보이지 않도록 넣어두는 임시 바닥.
        private static void CreateGround()
        {
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.position = Vector3.zero;
            ground.transform.localScale = new Vector3(5f, 1f, 5f); // 기본 10x10 평면 -> 50x50 (순찰 경로+배치 격자를 더 넉넉하게 늘리기 위해 확장)

            var renderer = ground.GetComponent<Renderer>();
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            renderer.material = new Material(shader) { color = new Color(0.22f, 0.28f, 0.22f) };
        }

        // 순찰 경로 중심에 섬 본체를 놓는다. 모델 자체를 윗면 Y=0, 순찰 경로보다 사방 6 넓은 40x36에, 창고가 있는 -Z 쪽만 6 더 늘려 40x42로 맞춰뒀다.
        private void CreateIsland()
        {
            var center = new Vector3(patrolCenterX, 0f, patrolCenterZ);
            var island = Instantiate(islandModel, center, Quaternion.identity);
            island.name = "Island";
            if (groundTexture == null) return;

            // 섬 윗면은 텍스처 한 장이 40x36 전체에 늘어나 유닛에 비해 무늬가 너무 크다.
            // 모델에서 윗면(테두리 풀 포함)을 Y=0으로 평평하게 펴고 "IslandTop" 재질 칸으로 분리해뒀으니,
            // 그 칸에 풀밭/흙길 섞는 바닥 셰이더를 직접 입혀 풀밭이 섬 가장자리 끝까지 이어지게 한다.
            if (pathTexture != null && PaintIslandTop(island, center)) return;

            // 셰이더나 IslandTop 칸이 없으면 예전처럼 잘게 반복되는 풀밭 평면을 위에 덮는다.
            const float width = 39f, depth = 35f;
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "IslandGround";
            ground.transform.position = center + new Vector3(0f, 0.02f, 0f);
            ground.transform.localScale = new Vector3(width / 10f, 1f, depth / 10f); // 기본 10x10 평면 기준 스케일 환산
            var collider = ground.GetComponent<Collider>();
            if (collider != null) Destroy(collider);

            var minCorner = new Vector2(center.x - width / 2f, center.z - depth / 2f);
            var blended = pathTexture != null ? CreateBlendedGroundMaterial(minCorner, new Vector2(width, depth)) : null;
            _pathPaintedOnGround = blended != null;
            ground.GetComponent<Renderer>().material = blended != null ? blended : CreateTiledMaterial(groundTexture, width, depth);
        }

        // 섬 위 장식: 순찰 경로 네 모서리 바로 바깥에 바위 기둥(A/B 엇갈려), 유닛 배치 중심에 암반,
        // 테두리 풀밭과 경로 안쪽 가장자리에 바위를 흩어둔다. 위치는 순찰 경로 중심/크기 기준이라 경로를 바꿔도 따라간다.
        // 강화 건물(경로 왼쪽 바깥 가운데), 창고(경로 아래쪽 바깥), 레이드 입구(경로 안쪽 오른쪽 위)는 피했다.
        private void PlaceDecorations()
        {
            var c = new Vector3(patrolCenterX, 0f, patrolCenterZ);
            float w = patrolHalfWidth, d = patrolHalfDepth;
            const float cornerOut = 2.8f;

            PlaceProp(pillarAModel, c + new Vector3(-w - cornerOut, 0f, d + cornerOut), 20f);
            PlaceProp(pillarBModel, c + new Vector3(w + cornerOut, 0f, d + cornerOut), 140f);
            PlaceProp(pillarBModel, c + new Vector3(-w - cornerOut, 0f, -d - cornerOut), 260f);
            PlaceProp(pillarAModel, c + new Vector3(w + cornerOut, 0f, -d - cornerOut), 75f);

            // 두께 1인 암반을 윗면이 바닥보다 아주 살짝 높게(0.08) 묻어서 유닛이 그 위에 서 있는 것처럼 보이게 한다.
            PlaceProp(centerBedrockModel, c + new Vector3(0f, -0.92f, 0f), 0f);

            // 테두리 풀밭 (경로 바깥)
            PlaceProp(rockRoundModel, c + new Vector3(-w - 4.5f, 0f, 5f), 30f);
            PlaceProp(rockRoundModel, c + new Vector3(w + 4.6f, 0f, -6f), 200f);
            PlaceProp(rockRoundModel, c + new Vector3(5f, 0f, d + 3.8f), 110f);
            PlaceProp(rockRoundModel, c + new Vector3(-9f, 0f, d + 3.5f), 300f);
            PlaceProp(rockAngularModel, c + new Vector3(-w - 4.3f, 0f, -7f), 15f);
            PlaceProp(rockAngularModel, c + new Vector3(w + 4.4f, 0f, 6f), 170f);
            PlaceProp(rockAngularModel, c + new Vector3(-3f, 0f, d + 4f), 250f);
            PlaceProp(rockFlatModel, c + new Vector3(w + 3.5f, 0f, -1f), 60f);
            PlaceProp(rockFlatModel, c + new Vector3(-w - 3.5f, 0f, 10f), 330f);

            // 경로 안쪽 가장자리 (유닛 배치 중심과 레이드 입구에서 떨어진 곳)
            PlaceProp(rockFlatModel, c + new Vector3(-10f, 0f, d - 3f), 140f);
            PlaceProp(rockFlatModel, c + new Vector3(10f, 0f, -d + 3f), 220f);
            PlaceProp(rockFlatModel, c + new Vector3(-7f, 0f, -d + 3f), 10f);
        }

        private static void PlaceProp(GameObject model, Vector3 position, float yaw)
        {
            if (model == null) return;
            var prop = Instantiate(model, position, Quaternion.Euler(0f, yaw, 0f));
            prop.name = model.name;
        }

        // 섬 모델의 "IslandTop" 재질 칸을 바닥 셰이더 재질로 바꾼다. 바꾼 칸이 하나라도 있으면 true.
        private bool PaintIslandTop(GameObject island, Vector3 center)
        {
            // 섬 윗면(40x36, 창고 쪽인 -Z로만 6 더 늘림)보다 살짝 넉넉하게
            const float halfWidth = 20.5f, halfDepth = 18.5f, southExtension = 6f;
            var material = CreateBlendedGroundMaterial(new Vector2(center.x - halfWidth, center.z - halfDepth - southExtension),
                new Vector2(halfWidth * 2f, halfDepth * 2f + southExtension));
            if (material == null) return false;

            bool painted = false;
            foreach (var renderer in island.GetComponentsInChildren<Renderer>())
            {
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null || !materials[i].name.StartsWith("IslandTop")) continue;
                    materials[i] = material;
                    painted = true;
                }
                renderer.sharedMaterials = materials;
            }
            _pathPaintedOnGround = painted;
            return painted;
        }

        // 풀밭 위에 순찰 경로를 따라 흙길을 섞어 칠하는 재질. 셰이더를 못 찾으면 null (흙길 판을 따로 까는 방식으로 돌아간다).
        private Material CreateBlendedGroundMaterial(Vector2 minCorner, Vector2 size)
        {
            var shader = groundBlendShader != null ? groundBlendShader : Shader.Find("MRD/GroundBlend");
            if (shader == null || !shader.isSupported) return null;

            groundTexture.wrapMode = TextureWrapMode.Repeat;
            pathTexture.wrapMode = TextureWrapMode.Repeat;
            var material = new Material(shader);
            material.SetTexture("_GrassTex", groundTexture);
            material.SetTexture("_DirtTex", pathTexture);
            material.SetTexture("_MaskTex", BuildPathMask(minCorner, size));
            material.SetFloat("_TileSize", groundTileSize);
            material.SetVector("_MaskRect", new Vector4(minCorner.x, minCorner.y, size.x, size.y));
            return material;
        }

        // 바닥 영역(minCorner부터 size만큼)에서 순찰 경로 직사각형 테두리까지의 거리로 흙길 정도(0~1)를 굽는다.
        // 가장자리는 퍼린 노이즈로 흔들고 부드럽게 번지게 해서, 자로 그은 직선 대신 사람이 밟아 다진 길처럼 보이게 한다.
        private Texture2D BuildPathMask(Vector2 minCorner, Vector2 size)
        {
            const int width = 512;
            const float feather = 0.45f; // 흙 -> 풀로 넘어가는 폭의 절반
            int height = Mathf.Max(1, Mathf.RoundToInt(width * size.y / size.x));
            var pixels = new byte[width * height];

            for (int y = 0; y < height; y++)
            {
                float wz = minCorner.y + (y + 0.5f) / height * size.y;
                for (int x = 0; x < width; x++)
                {
                    float wx = minCorner.x + (x + 0.5f) / width * size.x;

                    // 직사각형 테두리까지의 거리 (안/밖 모두 양수, 바깥 모서리는 둥글게)
                    float dx = Mathf.Abs(wx - patrolCenterX) - patrolHalfWidth;
                    float dz = Mathf.Abs(wz - patrolCenterZ) - patrolHalfDepth;
                    float outside = new Vector2(Mathf.Max(dx, 0f), Mathf.Max(dz, 0f)).magnitude;
                    float inside = Mathf.Min(Mathf.Max(dx, dz), 0f);
                    float dist = Mathf.Abs(outside + inside);

                    float wobble = (Mathf.PerlinNoise(wx * 0.35f + 11.3f, wz * 0.35f + 7.1f) - 0.5f) * 0.9f
                                 + (Mathf.PerlinNoise(wx * 1.7f + 3.7f, wz * 1.7f + 19.2f) - 0.5f) * 0.35f;
                    float edge = pathHalfWidth + wobble;
                    float amount = 1f - Mathf.SmoothStep(0f, 1f, (dist - (edge - feather)) / (2f * feather));
                    pixels[y * width + x] = (byte)(Mathf.Clamp01(amount) * 255f);
                }
            }

            var mask = new Texture2D(width, height, TextureFormat.R8, false, true)
            {
                name = "PathMask",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            mask.SetPixelData(pixels, 0);
            mask.Apply(false, true);
            return mask;
        }

#if UNITY_EDITOR
        private void AutoLoadMissingReferences()
        {
            if (waveConfig == null)
                waveConfig = AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/Data/Wave/EasyWaveConfig.asset");
            if (lineMonsterTemplate == null)
                lineMonsterTemplate = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Data/Monsters/LineMonster_Basic.asset");
            if (bossTemplate == null)
                bossTemplate = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Data/Monsters/Boss_ChaosGuardian.asset");
            if (raidBossTemplate == null)
                raidBossTemplate = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Data/Monsters/RaidBoss_AncientColossus.asset");
            if (islandModel == null)
                islandModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Environment/IslandBase.glb");
            if (groundTexture == null)
                groundTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Environment/Grass.png");
            if (pathTexture == null)
                pathTexture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Environment/Dirt.png");
            if (groundBlendShader == null)
                groundBlendShader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/GroundBlend.shader");
            if (pillarAModel == null) pillarAModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Environment/Props/PillarA.glb");
            if (pillarBModel == null) pillarBModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Environment/Props/PillarB.glb");
            if (rockRoundModel == null) rockRoundModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Environment/Props/RockRound.glb");
            if (rockAngularModel == null) rockAngularModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Environment/Props/RockAngular.glb");
            if (rockFlatModel == null) rockFlatModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Environment/Props/RockFlatCluster.glb");
            if (centerBedrockModel == null) centerBedrockModel = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Environment/Props/CenterBedrock.glb");
            if (audioLibrary == null)
                audioLibrary = AssetDatabase.LoadAssetAtPath<AudioLibrary>("Assets/Data/Audio/AudioLibrary.asset");

            // 시작 유닛은 따로 주지 않는다 (난이도 설정의 시작 골드로 직접 소환해서 시작 - 밸런스 기준).
            // 테스트용으로 특정 유닛을 들고 시작하고 싶으면 인스펙터의 starterRoster에 넣으면 된다.

            if (characterDatabase == null)
                characterDatabase = AssetDatabase.LoadAssetAtPath<CharacterDatabase>("Assets/Data/CharacterDatabase.asset");
            if (goldSummonTable == null)
                goldSummonTable = AssetDatabase.LoadAssetAtPath<GachaTable>("Assets/Data/Gacha/GoldSummon.asset");
            if (gemBasicSummonTable == null)
                gemBasicSummonTable = AssetDatabase.LoadAssetAtPath<GachaTable>("Assets/Data/Gacha/GemBasicSummon.asset");
            if (gemMidSummonTable == null)
                gemMidSummonTable = AssetDatabase.LoadAssetAtPath<GachaTable>("Assets/Data/Gacha/GemMidSummon.asset");
            if (gemAdvancedSummonTable == null)
                gemAdvancedSummonTable = AssetDatabase.LoadAssetAtPath<GachaTable>("Assets/Data/Gacha/GemAdvancedSummon.asset");
        }
#endif
    }
}
