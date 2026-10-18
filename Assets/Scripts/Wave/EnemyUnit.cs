using System;
using System.Collections.Generic;
using UnityEngine;
using MRD.Battle;

namespace MRD.Wave
{
    /// <summary>
    /// 웨이브에서 스폰된 몬스터 하나의 런타임 상태.
    /// 몬스터는 정해진 경로를 계속 순찰하며(라인 이탈이라는 개념이 없음), 죽어야만 전장에서 사라진다.
    /// 실제 순찰 이동은 시각 표현(EnemyUnitView)이 담당하고, 여기서는 전투 관련 상태만 다룬다.
    /// </summary>
    public class EnemyUnit : MonoBehaviour, IDamageable
    {
        /// <summary>서로 다른 스킬의 방어력 감소를 다 더해도 이 이상은 깎지 않는다 (방어력이 음수가 되지 않는다).</summary>
        public const float MaxArmorShredPercent = 100f;

        /// <summary>서로 다른 스킬의 둔화를 다 더해도 이 이상은 느려지지 않는다.</summary>
        public const float MaxSlowPercent = 70f;

        public MonsterData Source { get; private set; }
        public int SpawnRound { get; private set; }
        public float CurrentHealth { get; private set; }
        public bool IsDead => CurrentHealth <= 0f;
        public bool IsTargetable => !IsDead;
        public Vector3 Position => transform.position;
        public int SpawnOrder { get; private set; }

        /// <summary>라운드(또는 레이드 단계)만큼 성장한 원래 방어력.</summary>
        public float BaseArmor { get; private set; }

        /// <summary>지금 걸려 있는 방어력 감소율 합계 (%, 0~100).</summary>
        public float ArmorShredPercent => Mathf.Min(MaxArmorShredPercent, Sum(_armorShreds));

        /// <summary>방어력 감소(%)를 반영한 실제 방어력.</summary>
        public float EffectiveArmor => BaseArmor * (1f - ArmorShredPercent / 100f);

        /// <summary>지금 스턴 상태라 이동할 수 없는지 (EnemyUnitView가 이동 처리 전에 확인한다).</summary>
        public bool IsStunned => _stuns.Count > 0;

        /// <summary>둔화를 반영한 이동 속도 배율 (1 = 정상).</summary>
        public float SpeedMultiplier => 1f - Mathf.Min(MaxSlowPercent, Sum(_slows)) / 100f;

        public event Action<EnemyUnit> OnDeath;

        public float MaxHealth { get; private set; }

        private class Debuff
        {
            public float value;     // 방어력 감소/둔화는 %, 스턴은 쓰지 않음
            public float remaining; // 남은 시간(초)
        }

        // 스킬 이름 -> 그 스킬이 건 디버프. 같은 스킬은 한 칸만 차지하므로 겹치지 않는다.
        private readonly Dictionary<string, Debuff> _armorShreds = new Dictionary<string, Debuff>();
        private readonly Dictionary<string, Debuff> _stuns = new Dictionary<string, Debuff>();
        private readonly Dictionary<string, Debuff> _slows = new Dictionary<string, Debuff>();
        private static readonly List<string> ExpiredKeys = new List<string>();

        /// <param name="healthMultiplier">라운드 성장과 별개로 체력에 곱하는 배율 (레이드 보스 단계 등).</param>
        /// <param name="armorBonus">라운드 성장과 별개로 더하는 방어력 (레이드 보스 단계 등).</param>
        public void Initialize(MonsterData source, int round, float healthMultiplier = 1f, float armorBonus = 0f)
        {
            Source = source;
            SpawnRound = round;
            SpawnOrder = SpawnOrderCounter.Next();

            float growth = Mathf.Pow(source.healthGrowthPerRound, Mathf.Max(0, round - 1));
            MaxHealth = source.baseHealth * growth * healthMultiplier;
            CurrentHealth = MaxHealth;
            BaseArmor = Mathf.Max(0f, source.baseArmor + source.armorGrowthPerRound * Mathf.Max(0, round - 1) + armorBonus);

            _armorShreds.Clear();
            _stuns.Clear();
            _slows.Clear();
        }

        private void Update() => TickDebuffs(Time.deltaTime);

        /// <summary>디버프 남은 시간을 줄이고 끝난 것은 지운다 (Update와 검증 코드에서 같이 쓴다).</summary>
        public void TickDebuffs(float deltaTime)
        {
            Tick(_armorShreds, deltaTime);
            Tick(_stuns, deltaTime);
            Tick(_slows, deltaTime);
        }

        /// <summary>물리 데미지. 몬스터의 방어력에 따라 감쇄된다.</summary>
        public void TakePhysicalDamage(float rawDamage) => ApplyDamage(rawDamage * CombatMath.CalculateMitigation(EffectiveArmor));

        /// <summary>방어력을 무시하는 데미지.</summary>
        public void TakeTrueDamage(float rawDamage) => ApplyDamage(rawDamage);

        public void ApplyArmorShred(string sourceId, float percent, float duration) =>
            Apply(_armorShreds, sourceId, percent, duration);

        public void ApplyStun(string sourceId, float duration) =>
            Apply(_stuns, sourceId, 0f, duration);

        public void ApplySlow(string sourceId, float percent, float duration) =>
            Apply(_slows, sourceId, percent, duration);

        // 같은 스킬이 다시 걸리면 새 칸을 만들지 않고, 더 센 값과 더 긴 남은 시간으로만 갱신한다.
        private static void Apply(Dictionary<string, Debuff> table, string sourceId, float value, float duration)
        {
            if (duration <= 0f) return;
            string key = string.IsNullOrEmpty(sourceId) ? "?" : sourceId;
            if (table.TryGetValue(key, out var existing))
            {
                existing.value = Mathf.Max(existing.value, value);
                existing.remaining = Mathf.Max(existing.remaining, duration);
            }
            else
            {
                table[key] = new Debuff { value = value, remaining = duration };
            }
        }

        private static void Tick(Dictionary<string, Debuff> table, float deltaTime)
        {
            if (table.Count == 0) return;
            ExpiredKeys.Clear();
            foreach (var pair in table)
            {
                pair.Value.remaining -= deltaTime;
                if (pair.Value.remaining <= 0f) ExpiredKeys.Add(pair.Key);
            }
            foreach (var key in ExpiredKeys) table.Remove(key);
        }

        private static float Sum(Dictionary<string, Debuff> table)
        {
            float total = 0f;
            foreach (var debuff in table.Values) total += debuff.value;
            return total;
        }

        private void ApplyDamage(float amount)
        {
            if (IsDead) return;

            CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
            if (IsDead)
                OnDeath?.Invoke(this);
        }
    }
}
