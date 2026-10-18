using System;
using UnityEngine;

namespace MRD.Data
{
    /// <summary>
    /// 액티브(쿨타임) / 패시브(상시) / 트리거(평타 시 확률 발동) 세 종류로 구분한다.
    /// </summary>
    public enum SkillType
    {
        Active,
        Passive,
        Trigger,
    }

    /// <summary>
    /// 트리거/액티브 스킬이 일으키는 효과 종류 (둘이 공유). TrueDamage가 0번(기본값)이라, 이 필드가
    /// 추가되기 전부터 있던 스킬 데이터(예: 청룡의 "용의 가호")는 그대로 기존 동작을 유지한다.
    /// </summary>
    public enum TriggerEffectType
    {
        TrueDamage, // 방어력을 무시하는 피해 (공격력 × 배율값 - 트리거는 고정 50%, 액티브는 activeEffectValue가 그 배율)
        ArmorShred, // 범위 디버프: 방어력을 값(%)만큼 debuffDuration초 동안 낮춘다
        Stun,       // 범위 디버프: 값(초)만큼 이동 불가로 만든다
        Slow,       // 범위 디버프: 이동 속도를 값(%)만큼 debuffDuration초 동안 낮춘다
    }

    /// <summary>액티브 스킬 전용 대형 이펙트 (SkillEffects). Default면 효과 종류별 기본 이펙트.</summary>
    public enum SkillVisual
    {
        Default,
        Firestorm,     // 사거리 전체를 휘감는 거대한 화염 폭풍 (주작)
        ThunderStrike, // 하늘에서 떨어지는 거대한 번개 (청룡)
        IceField,      // 넓게 깔리는 얼음 영역과 솟는 얼음 가시 (백호)
        EarthCrack,    // 시전자를 중심으로 땅이 갈라지고 바위가 튄다 (현무)
    }

    /// <summary>
    /// 디버프(기절/방어력 감소/둔화) 규칙: 항상 사거리 안의 모든 적에게 건다 (범위형).
    /// 같은 스킬(이름이 같은 스킬)은 겹치지 않고 지속시간만 갱신되며, 서로 다른 스킬끼리는 겹친다.
    /// </summary>
    [Serializable]
    public class SkillData
    {
        public static bool IsDebuff(TriggerEffectType type) => type != TriggerEffectType.TrueDamage;

        public string skillName;

        [TextArea]
        public string description;

        public SkillType skillType;

        [Header("액티브 스킬 전용 - 쿨타임이 돌 때마다 자동 발동해서 사거리 안의 모든 대상에게 적용된다")]
        public float cooldown;
        public TriggerEffectType activeEffectType;
        public float activeEffectValue; // ArmorShred/Slow=감소율(%), Stun=지속시간(초), TrueDamage=공격력 배율(예: 1.5=150%)
        [Tooltip("켜면 사거리 안 모든 적이 아니라, 평타와 같은 기준(가장 먼저 들어온 적) 하나에게만 적용한다 (단일 딜러용). 디버프는 항상 범위형이라 무시된다.")]
        public bool activeSingleTarget;
        [Tooltip("액티브 스킬 발동 이펙트. Default면 효과 종류별 기본 이펙트.")]
        public SkillVisual activeVisual;

        [Header("트리거 스킬 전용")]
        [Range(0f, 100f)]
        public float triggerChancePercent; // 평타 1회당 발동 확률 (%)
        public TriggerEffectType triggerEffectType;
        public float triggerEffectValue; // ArmorShred/Slow=감소율(%), Stun=지속시간(초)

        [Header("방어력 감소/둔화 지속시간 (액티브·트리거 공용)")]
        public float debuffDuration = 4f;

        [Tooltip("발동 이펙트 색. 투명(알파 0)이면 효과 종류별 기본색 (고정 피해=주황, 방어력 감소=보라, 기절=노랑, 둔화=청록).")]
        public Color effectColor = new Color(0f, 0f, 0f, 0f);
    }
}
