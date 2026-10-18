using System;
using UnityEngine;
using MRD.Battle;
using MRD.Wave;

namespace MRD.Game
{
    /// <summary>
    /// 보스 레이드 진행을 관리한다: 입구 포탈로 들어가면 레이드 장소의 보스 옆(출구와 가까운 쪽)으로 이동해서
    /// 가만히 있는 보스만 때리고, 귀환 포탈로 웨이브 지역 중앙으로 돌아온다.
    /// 레이드는 WaveConfig.raidStartRound 라운드부터 열리고, 잡을지 말지는 플레이어 선택이다.
    /// 보스를 처치하면 단계에 맞는 보석을 주고, 대기시간 없이 바로 다음 단계(더 강한) 보스가 등장한다.
    /// </summary>
    public class RaidManager : MonoBehaviour
    {
        // WaveConfig가 없을 때(테스트 등)만 쓰는 기본값.
        [SerializeField] private int fallbackGemReward = 50;

        private GameManager _game;
        private WaveConfig _config;
        private MonsterData _bossTemplate;
        private Vector3 _bossPosition;
        private RaidPortal _entrancePortal;
        private RaidPortal _returnPortal;

        private EnemyUnit _currentBoss;
        private GameObject _currentBossGo;

        public EnemyUnit CurrentBoss => _currentBoss;
        /// <summary>지금 등장해 있는(또는 다음에 등장할) 보스 단계. 1단계부터 시작해서 처치할 때마다 1씩 오른다.</summary>
        public int BossLevel { get; private set; } = 1;
        public int RaidStartRound => _config != null ? _config.raidStartRound : 0;
        public bool IsOpen => _game != null && (_game.WaveSpawner == null || _game.WaveSpawner.CurrentRound >= RaidStartRound);

        /// <summary>보스가 등장할 때마다 발생 (단계) - HUD 알림용.</summary>
        public event Action<int> OnBossSpawned;

        public void Setup(GameManager game, MonsterData bossTemplate, Vector3 bossPosition,
            RaidPortal entrancePortal, RaidPortal returnPortal, WaveConfig config = null)
        {
            _game = game;
            _config = config;
            _bossTemplate = bossTemplate;
            _bossPosition = bossPosition;
            _entrancePortal = entrancePortal;
            _returnPortal = returnPortal;
            BossLevel = 1;

            RefreshOpenState();
        }

        private void Update()
        {
            RefreshOpenState();

            var units = FindObjectsByType<BattleUnit>(FindObjectsSortMode.None);
            if (IsOpen) _entrancePortal.Tick(units);
            _returnPortal.Tick(units); // 레이드 장소에 남은 유닛은 언제든 돌아올 수 있어야 한다
        }

        // 레이드가 열리기 전에는 입구 포탈을 숨기고, 열리면 보이게 한 뒤 보스를 등장시킨다.
        private void RefreshOpenState()
        {
            if (_game == null) return;

            bool open = IsOpen;
            if (_entrancePortal != null && _entrancePortal.gameObject.activeSelf != open)
                _entrancePortal.gameObject.SetActive(open);

            if (open && _currentBoss == null)
                SpawnBoss();
        }

        private void SpawnBoss()
        {
            if (_bossTemplate == null)
            {
                Debug.LogError("[MRD] RaidManager: 레이드 보스 MonsterData가 비어있어 보스를 등장시키지 못했다.");
                enabled = false;
                return;
            }

            _currentBossGo = new GameObject($"RaidBoss_Lv{BossLevel}");
            _currentBossGo.transform.position = _bossPosition;

            float healthMultiplier = _config != null ? _config.GetRaidHealthMultiplier(BossLevel) : 1f;
            float armorBonus = _config != null ? _config.GetRaidArmorBonus(BossLevel) : 0f;
            _currentBoss = _currentBossGo.AddComponent<EnemyUnit>();
            _currentBoss.Initialize(_bossTemplate, round: 1, healthMultiplier, armorBonus);
            _currentBoss.OnDeath += HandleBossDeath;

            UnitVisual.AttachCube(_currentBossGo.transform, new Color(0.5f, 0.05f, 0.6f), 2f); // 보스답게 큼직한 보라색
            _currentBossGo.AddComponent<EnemyStatusFx>();

            _game.CombatManager.RegisterEnemyTarget(_currentBoss);
            Debug.Log($"[MRD] 레이드 보스 {BossLevel}단계 등장 (체력 {_currentBoss.MaxHealth:0})");
            OnBossSpawned?.Invoke(BossLevel);
        }

        private void HandleBossDeath(EnemyUnit boss)
        {
            int gems = _config != null ? _config.GetRaidGemReward(BossLevel) : fallbackGemReward;
            _game.GrantGems(gems);
            _game.CombatManager.UnregisterEnemyTarget(boss);
            boss.OnDeath -= HandleBossDeath;

            if (Application.isPlaying)
                Destroy(_currentBossGo);
            else
                DestroyImmediate(_currentBossGo); // 헤드리스 테스트(에디터, 플레이 모드 아님)에서 호출되는 경우 대비

            _currentBoss = null;
            _currentBossGo = null;
            BossLevel++;

            // 대기시간 없이 바로 다음 단계 보스를 등장시킨다.
            if (IsOpen) SpawnBoss();
        }
    }
}
