using System.Collections.Generic;
using UnityEngine;
using MRD.Data;

namespace MRD.Battle
{
    /// <summary>
    /// 아군 BattleUnit을 등록해두고, OnAttack 이벤트를 받아 실제 평타 판정
    /// (데미지, 치명타, 확률형 패시브 발동)을 처리한다.
    /// 공격 대상은 IDamageable로만 다루기 때문에 CombatManager가 MRD.Wave에 직접 의존하지 않는다.
    /// WaveSpawner가 스폰한 EnemyUnit을 RegisterEnemyTarget으로 등록해주면 실제 웨이브 몬스터를 공격하게 된다.
    /// 타겟팅은 attacker의 attackRange(사거리) 안에 있는 대상 중 가장 먼저 등장한(=가장 오래 살아있는) 쪽을 고른다.
    /// </summary>
    public class CombatManager : MonoBehaviour
    {
        [SerializeField] private float baseCritChancePercent = 10f;

        private readonly List<BattleUnit> _allies = new List<BattleUnit>();
        private readonly List<IDamageable> _enemyTargets = new List<IDamageable>();

        /// <summary>평타가 실제로 대상에게 들어갈 때마다 발생 (공격자, 대상 위치). 공격 동작 연출용이며 판정에는 영향 없음.
        /// 광역 공격은 맞은 대상 중 첫 번째 위치를 넘긴다. 피해를 주기 전에 알리므로 이번 공격에 죽는 대상도 위치가 맞다.</summary>
        public event System.Action<BattleUnit, Vector3> OnAttackPerformed;

        /// <summary>스킬이 실제로 발동할 때마다 발생 (화면 이펙트용, 판정에는 영향 없음).</summary>
        public event System.Action<SkillEffectEvent> OnSkillEffect;

        private void RaiseSkillEffect(BattleUnit caster, SkillData skill, TriggerEffectType type, bool isActive,
            List<IDamageable> targets, bool area)
        {
            if (OnSkillEffect == null) return;
            OnSkillEffect(new SkillEffectEvent
            {
                Caster = caster,
                Skill = skill,
                Type = type,
                IsActive = isActive,
                Targets = targets,
                Radius = area ? Mathf.Max(0f, caster.EffectiveStats.attackRange) : 0f,
            });
        }

        public void RegisterAlly(BattleUnit unit)
        {
            _allies.Add(unit);
            unit.HasTargetInRange = attacker => FindTarget(attacker) != null;
            unit.OnAttack += ProcessAttack;
            unit.OnActiveSkillCast += ProcessActiveSkill;
        }

        public void UnregisterAlly(BattleUnit unit)
        {
            _allies.Remove(unit);
            unit.HasTargetInRange = null;
            unit.OnAttack -= ProcessAttack;
            unit.OnActiveSkillCast -= ProcessActiveSkill;
        }

        public void RegisterEnemyTarget(IDamageable target) => _enemyTargets.Add(target);

        public void UnregisterEnemyTarget(IDamageable target) => _enemyTargets.Remove(target);

        /// <summary>
        /// attacker의 평타 한 번을 판정한다. BattleUnit.OnAttack에 자동으로 연결되며,
        /// 테스트나 다른 시스템에서 직접 호출해도 된다. isAreaAttack이면 사거리 안의 모든 대상을,
        /// 아니면 사거리 안에서 가장 오래 살아있는 대상 하나만 때린다.
        /// </summary>
        public void ProcessAttack(BattleUnit attacker)
        {
            var stats = attacker.EffectiveStats;
            bool isCrit = Random.Range(0f, 100f) < baseCritChancePercent;
            float damage = stats.attackPower * (isCrit ? Mathf.Max(1f, stats.criticalMultiplier) : 1f);

            if (stats.isAreaAttack)
            {
                var targets = FindAllTargetsInRange(attacker);
                if (targets.Count == 0) return;

                OnAttackPerformed?.Invoke(attacker, targets[0].Position);
                foreach (var target in targets)
                    ApplyHit(attacker, target, damage);
            }
            else
            {
                var target = FindTarget(attacker);
                if (target == null) return;

                OnAttackPerformed?.Invoke(attacker, target.Position);
                ApplyHit(attacker, target, damage);
            }

            // 디버프 트리거(기절/방어력 감소/둔화)는 평타 한 번에 한 번만 굴리고, 터지면 사거리 안의 모든 적에게 건다.
            TryRollDebuffTrigger(attacker);
        }

        private void ApplyHit(BattleUnit attacker, IDamageable target, float damage)
        {
            target.TakePhysicalDamage(damage);
            TryRollDamageTrigger(attacker, target);
        }

        /// <summary>
        /// 액티브 스킬이 자동 발동했을 때(BattleUnit.OnActiveSkillCast) 사거리 안의 대상에게
        /// activeEffectType에 따른 효과를 적용한다. 이름이 비어있는 플레이스홀더 스킬은
        /// 애초에 BattleUnit.TryUseActiveSkill에서 걸러지므로 여기까지 오지 않는다.
        /// </summary>
        private void ProcessActiveSkill(BattleUnit attacker)
        {
            var skill = attacker.Source.activeSkill;
            if (skill == null) return;

            // 디버프는 항상 사거리 안의 모든 적에게 건다.
            if (SkillData.IsDebuff(skill.activeEffectType))
            {
                var inRange = FindAllTargetsInRange(attacker);
                ApplyDebuffToAll(inRange, skill, skill.activeEffectType, skill.activeEffectValue);
                RaiseSkillEffect(attacker, skill, skill.activeEffectType, true, inRange, true);
                return;
            }

            // 피해 스킬 중 단일 대상 스킬은 평타와 같은 기준(사거리 안에서 가장 먼저 들어온 적) 하나에게만 쓴다.
            List<IDamageable> targets;
            if (skill.activeSingleTarget)
            {
                var single = FindTarget(attacker);
                targets = single != null ? new List<IDamageable> { single } : new List<IDamageable>();
            }
            else
            {
                targets = FindAllTargetsInRange(attacker);
            }

            // 이펙트 위치를 남기려고 피해 전에 알린다 (마지막 일격에 죽은 대상도 그 자리에 이펙트가 뜨게).
            RaiseSkillEffect(attacker, skill, skill.activeEffectType, true, targets, !skill.activeSingleTarget);
            foreach (var target in targets)
                target.TakeTrueDamage(attacker.EffectiveStats.attackPower * skill.activeEffectValue);
        }

        // 피해형 트리거 패시브(평타 적중 시 % 확률로 고정 피해)는 맞은 대상마다 따로 굴린다.
        private void TryRollDamageTrigger(BattleUnit attacker, IDamageable target)
        {
            var skill = attacker.Source.passiveSkill;
            if (skill == null || skill.skillType != SkillType.Trigger) return;
            if (SkillData.IsDebuff(skill.triggerEffectType)) return;
            if (Random.Range(0f, 100f) >= skill.triggerChancePercent) return;

            RaiseSkillEffect(attacker, skill, skill.triggerEffectType, false, new List<IDamageable> { target }, false);
            target.TakeTrueDamage(attacker.EffectiveStats.attackPower * 0.5f);
        }

        // 디버프형 트리거 패시브는 평타 한 번에 한 번만 굴리고, 터지면 사거리 안의 모든 적에게 건다 (범위형).
        private void TryRollDebuffTrigger(BattleUnit attacker)
        {
            var skill = attacker.Source.passiveSkill;
            if (skill == null || skill.skillType != SkillType.Trigger) return;
            if (!SkillData.IsDebuff(skill.triggerEffectType)) return;
            if (Random.Range(0f, 100f) >= skill.triggerChancePercent) return;

            var inRange = FindAllTargetsInRange(attacker);
            ApplyDebuffToAll(inRange, skill, skill.triggerEffectType, skill.triggerEffectValue);
            RaiseSkillEffect(attacker, skill, skill.triggerEffectType, false, inRange, true);
        }

        // 스킬 이름을 출처로 넘겨서, 같은 스킬끼리는 겹치지 않고 다른 스킬끼리만 겹치게 한다 (EnemyUnit이 출처별로 관리).
        private static void ApplyDebuffToAll(List<IDamageable> targets, SkillData skill, TriggerEffectType type, float value)
        {
            foreach (var target in targets)
            {
                switch (type)
                {
                    case TriggerEffectType.ArmorShred:
                        target.ApplyArmorShred(skill.skillName, value, skill.debuffDuration);
                        break;
                    case TriggerEffectType.Stun:
                        target.ApplyStun(skill.skillName, value);
                        break;
                    case TriggerEffectType.Slow:
                        target.ApplySlow(skill.skillName, value, skill.debuffDuration);
                        break;
                }
            }
        }

        // 사거리(attacker의 EffectiveStats.attackRange) 안에 있는 대상 중 SpawnOrder가 가장 작은(=가장
        // 먼저 등장해서 가장 오래 살아있는) 쪽을 고른다. 사거리가 0 이하로 설정된(아직 값을 안 채운) 유닛은
        // 예전처럼 사거리 무제한으로 취급해서 조용히 공격 불능이 되는 것을 막는다.
        private IDamageable FindTarget(BattleUnit attacker)
        {
            float range = attacker.EffectiveStats.attackRange;
            bool unlimitedRange = range <= 0f;
            float rangeSqr = range * range;

            IDamageable oldest = null;
            int oldestSpawnOrder = int.MaxValue;

            foreach (var candidate in _enemyTargets)
            {
                if (candidate == null || !candidate.IsTargetable) continue;

                float sqrDistance = (candidate.Position - attacker.Position).sqrMagnitude;
                if (!unlimitedRange && sqrDistance > rangeSqr) continue;

                if (candidate.SpawnOrder < oldestSpawnOrder)
                {
                    oldestSpawnOrder = candidate.SpawnOrder;
                    oldest = candidate;
                }
            }

            return oldest;
        }

        // 광역 공격 유닛용: 사거리 안에 있는 대상을 전부 모은다 (FindTarget과 같은 사거리 판정 규칙 재사용).
        private List<IDamageable> FindAllTargetsInRange(BattleUnit attacker)
        {
            float range = attacker.EffectiveStats.attackRange;
            bool unlimitedRange = range <= 0f;
            float rangeSqr = range * range;

            var result = new List<IDamageable>();
            foreach (var candidate in _enemyTargets)
            {
                if (candidate == null || !candidate.IsTargetable) continue;

                float sqrDistance = (candidate.Position - attacker.Position).sqrMagnitude;
                if (!unlimitedRange && sqrDistance > rangeSqr) continue;

                result.Add(candidate);
            }

            return result;
        }
    }
}
