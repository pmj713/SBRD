using System.Collections.Generic;
using MRD.Data;

namespace MRD.Battle
{
    /// <summary>
    /// 스킬이 실제로 발동했을 때(액티브 시전, 패시브 확률 발동) CombatManager가 알리는 내용.
    /// 화면 연출(SkillEffects)이 이걸 받아 이펙트를 띄운다. 전투 판정에는 영향이 없다.
    /// </summary>
    public struct SkillEffectEvent
    {
        public BattleUnit Caster;
        public SkillData Skill;
        public TriggerEffectType Type;
        /// <summary>액티브 스킬(쿨타임 시전)이면 true, 평타 중 확률 발동이면 false.</summary>
        public bool IsActive;
        /// <summary>효과가 들어간 대상들 (비어 있을 수 있다).</summary>
        public IReadOnlyList<IDamageable> Targets;
        /// <summary>범위형이면 시전자의 사거리 (단일 대상이면 0).</summary>
        public float Radius;
    }
}
