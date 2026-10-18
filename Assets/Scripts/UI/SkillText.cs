using System.Text;
using UnityEngine;
using MRD.Data;

namespace MRD.UI
{
    /// <summary>
    /// 스킬 설명 문구를 만드는 공용 헬퍼 (유닛 정보창 툴팁, 조합서 상세 정보에서 같이 쓴다).
    /// CombatManager가 실제로 적용하는 방식 그대로 효과를 설명한다.
    /// </summary>
    public static class SkillText
    {
        public static string TypeLabel(SkillType type) => type switch
        {
            SkillType.Active => "액티브",
            SkillType.Trigger => "패시브(발동)",
            _ => "패시브",
        };

        public static Color TypeColor(SkillType type) => type switch
        {
            SkillType.Active => new Color(0.55f, 0.25f, 0.2f, 0.95f),
            SkillType.Trigger => new Color(0.2f, 0.32f, 0.55f, 0.95f),
            _ => new Color(0.25f, 0.4f, 0.28f, 0.95f),
        };

        /// <summary>이름이 비어 있는 스킬은 아직 내용이 없는 플레이스홀더라 표시하지 않는다.</summary>
        public static bool IsShown(SkillData skill) => skill != null && !string.IsNullOrEmpty(skill.skillName);

        /// <summary>
        /// 스킬 이름/종류, 발동 조건, 효과, 설명을 리치 텍스트로 만든다.
        /// attackPower는 고정 피해 스킬의 "현재 피해량"을 계산하는 데 쓴다 (강화 보너스가 반영된 값을 넘기면 된다).
        /// </summary>
        public static string Describe(SkillData skill, float attackPower)
        {
            var sb = new StringBuilder();
            sb.Append("<b>").Append(skill.skillName).Append("</b>  <color=#AAAAAA>").Append(TypeLabel(skill.skillType)).Append("</color>\n");

            bool debuff = false;
            switch (skill.skillType)
            {
                case SkillType.Active:
                    debuff = SkillData.IsDebuff(skill.activeEffectType);
                    sb.Append($"<color=#FFD966>쿨타임 {skill.cooldown:0.#}초마다 자동 발동</color>\n");
                    // 디버프는 항상 범위형이다 (CombatManager.ProcessActiveSkill).
                    sb.Append(skill.activeSingleTarget && !debuff ? "사거리 안의 적 하나에게 " : "사거리 안의 모든 적에게 ")
                        .Append(DescribeEffect(skill.activeEffectType, skill.activeEffectValue, skill.debuffDuration, attackPower)).Append('\n');
                    break;
                case SkillType.Trigger:
                    debuff = SkillData.IsDebuff(skill.triggerEffectType);
                    // 고정 피해는 맞은 적마다 굴리고, 디버프는 평타 한 번에 한 번 굴려서 사거리 안 모든 적에게 건다.
                    sb.Append(debuff
                        ? $"<color=#FFD966>평타마다 {skill.triggerChancePercent:0.#}% 확률</color>\n"
                        : $"<color=#FFD966>평타 적중 시 {skill.triggerChancePercent:0.#}% 확률</color>\n");
                    // 트리거 고정 피해는 데이터 값과 상관없이 공격력의 50%로 고정이다 (CombatManager.TryRollDamageTrigger).
                    float value = debuff ? skill.triggerEffectValue : 0.5f;
                    sb.Append(debuff ? "사거리 안의 모든 적에게 " : "맞은 적에게 ")
                        .Append(DescribeEffect(skill.triggerEffectType, value, skill.debuffDuration, attackPower)).Append('\n');
                    break;
            }

            if (debuff)
                sb.Append("<color=#999999>같은 스킬은 중첩되지 않고(시간만 갱신), 다른 스킬과는 중첩된다</color>\n");

            if (!string.IsNullOrEmpty(skill.description))
                sb.Append("<color=#CCCCCC>").Append(skill.description).Append("</color>");

            return sb.ToString().TrimEnd('\n');
        }

        private static string DescribeEffect(TriggerEffectType type, float value, float duration, float attack) => type switch
        {
            TriggerEffectType.ArmorShred => $"{duration:0.#}초간 방어력 {value:0.#}% 감소",
            TriggerEffectType.Stun => $"{value:0.#}초 기절",
            TriggerEffectType.Slow => $"{duration:0.#}초간 이동속도 {value:0.#}% 감소",
            _ => $"공격력의 {value * 100f:0}% 고정 피해 (현재 {attack * value:0})",
        };
    }
}
