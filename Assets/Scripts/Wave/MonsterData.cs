using UnityEngine;

namespace MRD.Wave
{
    /// <summary>
    /// 웨이브에 등장하는 몬스터 하나의 기준 데이터. 라운드가 올라갈수록 체력이
    /// healthGrowthPerRound 배율만큼 누적 성장하고, 방어력은 armorGrowthPerRound씩 더해진다 (1라운드 기준값 = base).
    /// </summary>
    [CreateAssetMenu(fileName = "NewMonster", menuName = "MRD/Monster Data")]
    public class MonsterData : ScriptableObject
    {
        public string monsterName;

        [Header("1라운드 기준 스탯")]
        public float baseHealth;
        public float baseArmor;

        [Header("라운드당 성장")]
        public float healthGrowthPerRound = 1.05f;
        [Tooltip("라운드가 하나 오를 때마다 더해지는 방어력. 후반일수록 방어력 감소(%) 디버프의 가치가 커진다.")]
        public float armorGrowthPerRound;

        [Header("이동/보상")]
        public float moveSpeed = 10f; // 초당 진행도(0~100) 감소량
        public int goldReward = 5;

        public bool isBoss;
    }
}
