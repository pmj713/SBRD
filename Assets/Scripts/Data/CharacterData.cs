using UnityEngine;

namespace MRD.Data
{
    /// <summary>평타 동작 종류 (UnitAttackMotion). Auto면 모델 뼈 구성을 보고 고른다.</summary>
    public enum AttackStyle
    {
        Auto,       // 뱀 척추 → 덮치기, 날개 → 급강하, 두 발 팔 → 할퀴기, 그 외 → 물기
        Bite,       // 몸을 젖혔다가 앞으로 덮치며 물어뜯는다 (개과 등)
        Claw,       // 한쪽 앞발을 높이 들어 내리친다 (고양이과)
        Pound,      // 두 앞발(팔)을 들어 땅을 내려찍는다 (영장류)
        Rear,       // 앞다리를 들고 일어섰다가 짓밟는다 (말)
        Dive,       // 날개를 치켜들었다가 몸을 숙여 내리꽂으며 쫀다 (새, 날개 달린 유닛)
        HeadThrust, // 고개를 움츠렸다가 앞으로 내민다 (거북)
        Serpent,    // 머리를 치켜들었다가 앞으로 덮친다 (뱀, 용)
        Nip,        // 고개만 살짝 내밀며 물어뜯는다 (백호, 현무)
        HeadLift,   // 고개를 살짝 들어 번개를 부른다 (청룡)
        WingBeat,   // 날개로 한 번 홰친다. 이때 공격 범위만큼 파동이 퍼진다 (주작)
    }

    /// <summary>액티브 스킬 시전 동작 (UnitAttackMotion.PlaySkill). Auto면 평타 동작 종류를 보고 고른다.</summary>
    public enum SkillMotion
    {
        Auto,        // 날갯짓/급강하 → 불사조 비상, 뱀·고개 들기 → 용의 포효, 거북 → 땅 구르기, 그 외 → 포효 후 덮치기
        None,
        PhoenixRise, // 높이 떠올라 날개를 활짝 펼쳤다가 힘차게 내려친다 (주작)
        DragonRoar,  // 고개를 하늘 높이 치켜들고 포효한다 (청룡)
        RoarPounce,  // 앞발을 들고 일어서 포효했다가 앞으로 내려찍는다 (백호)
        ShellStomp,  // 몸을 들어 올렸다가 땅을 쿵 구르며 고개를 내민다 (현무)
    }

    /// <summary>
    /// 유닛 하나에 대응하는 데이터 자산.
    /// Rarity는 소환 확률, 조합 검증 등 여러 시스템이 공통으로 참조하는 값이다.
    /// </summary>
    [CreateAssetMenu(fileName = "NewCharacter", menuName = "MRD/Character Data")]
    public class CharacterData : ScriptableObject
    {
        [Header("기본 정보")]
        public string characterName;

        [TextArea]
        public string flavorText;

        public Sprite portrait;

        [Header("모델")]
        [Tooltip("비워두면 임시 큐브로 대체 표시된다.")]
        public GameObject visualPrefab;

        [Tooltip("전설/히든 유닛 발밑 오오라 색. 알파가 0이면 등급 기본색(전설 금색, 히든 보라색)을 쓴다.")]
        public Color auraColor = new Color(0f, 0f, 0f, 0f);

        [Tooltip("켜면 걷기/대기 애니메이션 클립 대신 코드로 만든 날갯짓 비행(BirdFlightMotion)으로 움직인다 (주작).")]
        public bool proceduralBirdFlight;

        [Tooltip("하늘을 나는 유닛(새, 용 등). 지상 유닛과는 서로 밀어내지 않고 겹쳐 지나간다 (나는 유닛끼리만 부딪힌다).")]
        public bool isFlying;

        [Tooltip("척추 뼈(Spine00~)가 있는 긴 몸 모델일 때, 0보다 크면 (이 값 x 모델 크기)만큼 떠서 용처럼 위아래로 물결치며 난다. 0이면 바닥을 기는 뱀.")]
        public float serpentFlightHeight;

        [Tooltip("걷기 클립을 1배속으로 틀 때 땅을 디딘 발이 뒤로 밀려나는 속도 (모델 원본 크기 기준, 초당 거리). " +
                 "0보다 크면 이동 중 걷기 재생 속도를 실제 이동 속도에 맞춰서 발이 미끄러지지 않게 한다. 0이면 1배속 그대로.")]
        public float walkGroundSpeed;

        [Tooltip("평타 동작. Auto면 모델의 뼈 구성을 보고 고른다.")]
        public AttackStyle attackStyle;

        [Tooltip("액티브 스킬 시전 동작. Auto면 평타 동작 종류를 보고 고른다.")]
        public SkillMotion skillMotion;

        [Header("분류")]
        public Rarity rarity;

        [Header("스탯")]
        public CharacterStats stats;

        [Header("스킬")]
        public SkillData activeSkill;
        public SkillData passiveSkill;

        [Header("조합 레시피 (해당 등급부터 조합으로 획득하는 경우)")]
        public FusionRecipe fusionRecipe;
    }
}
