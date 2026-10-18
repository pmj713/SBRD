using UnityEngine;

namespace MRD.Wave
{
    /// <summary>
    /// 난이도 하나의 진행 규칙을 담는 설정값 모음 (라운드 진행, 스폰, 몬스터 이동속도, 보상, 레이드).
    /// 난이도마다 이 에셋을 하나씩 만들어서 GameBootstrap에 넣어 쓴다 (예: EasyWaveConfig).
    /// 플레이 중에 인스펙터에서 바꿔도 스폰 간격/몬스터 이동속도/골드 보상은 즉시 반영된다.
    /// </summary>
    [CreateAssetMenu(fileName = "NewWaveConfig", menuName = "MRD/Wave Config")]
    public class WaveConfig : ScriptableObject
    {
        [Header("라운드 진행")]
        public int totalRounds = 85;
        public int monstersPerRound = 10;

        [Header("라운드 길이 (초)")]
        public int earlyRoundThreshold = 9; // 이 라운드까지는 짧은 길이를 쓴다
        public float earlyRoundDuration = 30f;
        public float lateRoundDuration = 42f;
        [Tooltip("마지막 라운드(totalRounds)의 길이. 0이면 일반 라운드 길이를 그대로 쓴다.")]
        public float finalRoundDuration = 0f;

        [Header("스폰")]
        [Tooltip("몬스터 한 마리가 나오는 간격(초). 0이면 라운드 길이 / 라운드당 마릿수로 자동 계산한다.")]
        public float spawnInterval = 0f;

        [Header("몬스터 이동속도 배율 (MonsterData.moveSpeed에 곱해진다, 1 = 기본)")]
        public float monsterSpeedMultiplier = 1f;

        [Header("처치 골드 = MonsterData.goldReward x (1 + 이 값 x (스폰 라운드 - 1)) x 구간 배율")]
        public float goldRewardGrowthPerRound = 0f;
        [Tooltip("이 라운드 수마다 처치 골드가 한 단계 크게 뛴다 (예: 10 -> 11, 21, 31라운드부터). 0이면 끔.")]
        public int goldStepRounds = 0;
        [Tooltip("단계마다 더해지는 배율. 1이면 1~10라운드 x1, 11~20 x2, 21~30 x3 ...")]
        public float goldStepBonus = 0f;

        /// <summary>스폰 라운드에 따른 구간 배율 (goldStepRounds마다 goldStepBonus씩 증가).</summary>
        public float GetGoldStepMultiplier(int round) =>
            goldStepRounds > 0 ? 1f + goldStepBonus * (Mathf.Max(0, round - 1) / goldStepRounds) : 1f;

        [Header("시작 재화")]
        public int startingGold = 0;
        public int startingGems = 0;

        [Header("보스 등장 규칙")]
        public int leftBossInterval = 10; // 10의 배수 라운드
        public int rightBossOffset = 3;   // 끝자리 3 라운드 (13, 23, ...)

        [Header("필수 클리어 라운드 (해당 라운드의 몬스터를 전부 처치 못하면 게임 종료)")]
        [Tooltip("마지막 라운드가 여기 들어 있으면, 그 라운드는 필드의 모든 몬스터를 처치해야 승리한다 (다 잡으면 바로 승리).")]
        public int[] mandatoryClearRounds = { 80, 85 };

        [Header("몬스터는 정해진 경로를 계속 순찰하며 죽어야만 사라진다 - 처치가 밀려 생존 몬스터 수가 이 값에 도달하면 게임 종료")]
        public int maxAliveMonsters = 100;

        [Header("레이드 (보스 처치는 선택 사항 - 잡으면 바로 다음 단계 보스가 나온다)")]
        [Tooltip("이 라운드가 시작되면 레이드 입구가 열리고 1단계 보스가 등장한다. 0이면 처음부터 열려 있다.")]
        public int raidStartRound = 0;
        [Tooltip("레이드 보스 체력 = 기본 체력 x 이 값^(단계 - 1)")]
        public float raidBossHealthGrowthPerLevel = 1.5f;
        [Tooltip("레이드 보스 방어력 = 기본 방어력 + 이 값 x (단계 - 1)")]
        public float raidBossArmorPerLevel = 0f;
        [Tooltip("레이드 보스 처치 보석 = 기본값 + 단계당 증가량 x (단계 - 1)")]
        public int raidGemRewardBase = 50;
        public int raidGemRewardPerLevel = 0;

        /// <summary>해당 라운드의 길이(초).</summary>
        public float GetRoundDuration(int round)
        {
            if (round == totalRounds && finalRoundDuration > 0f) return finalRoundDuration;
            return round <= earlyRoundThreshold ? earlyRoundDuration : lateRoundDuration;
        }

        /// <summary>raidLevel 단계 레이드 보스를 처치했을 때 주는 보석.</summary>
        public int GetRaidGemReward(int raidLevel) =>
            raidGemRewardBase + raidGemRewardPerLevel * Mathf.Max(0, raidLevel - 1);

        /// <summary>raidLevel 단계 레이드 보스의 체력 배율.</summary>
        public float GetRaidHealthMultiplier(int raidLevel) =>
            Mathf.Pow(raidBossHealthGrowthPerLevel, Mathf.Max(0, raidLevel - 1));

        /// <summary>raidLevel 단계 레이드 보스에게 더해지는 방어력.</summary>
        public float GetRaidArmorBonus(int raidLevel) =>
            raidBossArmorPerLevel * Mathf.Max(0, raidLevel - 1);
    }
}
