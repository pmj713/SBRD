using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEditor;
using MRD.Data;
using MRD.Battle;
using MRD.Wave;
using MRD.Game;
using MRD.Gacha;
using MRD.Control;
using MRD.UI;
using UnityEditor.SceneManagement;

namespace MRD.EditorTools
{
    /// <summary>
    /// CharacterData 에셋과 BattleUnit 스탯 계산이 정상 동작하는지 확인하는 헤드리스 점검 스크립트.
    /// 유니티 에디터를 열지 않고도 `-executeMethod`로 배치 모드에서 실행할 수 있다.
    /// </summary>
    public static class SmokeTestRunner
    {
        [MenuItem("MRD/Run Character Smoke Test")]
        public static void RunSmokeTest()
        {
            var puppy = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Puppy.asset");
            var werewolf = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Werewolf.asset");
            var whiteTiger = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Feline/WhiteTiger.asset");

            bool ok = true;
            ok &= Check(puppy, "강아지");
            ok &= Check(werewolf, "웨어울프");
            ok &= Check(whiteTiger, "백호");

            if (whiteTiger != null && whiteTiger.fusionRecipe.requiredCharacters != null && whiteTiger.fusionRecipe.requiredCharacters.Length > 0)
            {
                var material = whiteTiger.fusionRecipe.requiredCharacters[0];
                ok &= LogAndCheck("백호 조합 재료 참조", material != null, $"{material?.characterName}");
            }
            else
            {
                Debug.LogError("[SmokeTest] 백호 fusionRecipe.requiredCharacters 참조 실패");
                ok = false;
            }

            // BattleUnit이 CharacterData의 스탯을 그대로 EffectiveStats로 반영하는지, 스킬 마나/쿨타임 판정이 맞는지 검증
            var go = new GameObject("SmokeTest_BattleUnit");
            try
            {
                var unit = go.AddComponent<BattleUnit>();
                unit.Initialize(whiteTiger);

                ok &= ApproxLog("EffectiveStats.attackPower == 기본 스탯", unit.EffectiveStats.attackPower, whiteTiger.stats.attackPower);
                ok &= ApproxLog("EffectiveStats.attackSpeed == 기본 스탯", unit.EffectiveStats.attackSpeed, whiteTiger.stats.attackSpeed);

                bool usedSkill = unit.TryUseActiveSkill();
                ok &= LogAndCheck("쿨타임 준비된 상태에서 스킬 사용 성공해야 함", usedSkill, usedSkill.ToString());

                usedSkill = unit.TryUseActiveSkill();
                ok &= LogAndCheck("쿨타임이 도는 중에는 스킬 재사용 실패해야 함", !usedSkill, usedSkill.ToString());
            }
            finally
            {
                Object.DestroyImmediate(go);
            }

            ok &= CheckFullRoster();
            ok &= CheckCombat(werewolf, whiteTiger);
            ok &= CheckAttackRangeTargeting();
            ok &= CheckWaveSpawner();
            ok &= CheckBattleUnitAttacksEnemyUnit(werewolf);
            ok &= CheckPlacementGrid(puppy, werewolf, whiteTiger);
            ok &= CheckGameManager(puppy, werewolf, whiteTiger);
            ok &= CheckGachaAndFusion();
            ok &= CheckFusionChains();
            ok &= CheckFuseSameMaterialTriple();
            ok &= CheckSummonAutoPlaceAndSell();
            ok &= CheckFuseRemovesFieldMaterials();
            ok &= CheckSelectionMath();
            ok &= CheckMultiSelectionUnitList();
            ok &= CheckUnitMover();
            ok &= CheckMovingUnitDoesNotPushStationary();
            ok &= CheckSingleVsAreaActiveSkill();
            ok &= CheckDebuffStackingRules();
            ok &= CheckDebuffSkillsAreArea();
            ok &= CheckUniquePassivesAndMonsterArmor();
            ok &= CheckWalkAnimationMatchesMoveSpeed();
            ok &= CheckTestLegendSummon();
            ok &= CheckFusionShortageMessage();
            ok &= CheckSkillEffects();
            ok &= CheckAttackMotion();
            ok &= CheckHiddenAttackMotions();
            ok &= CheckSkillCastMotions();
            ok &= CheckActiveSkillWaitsForMonsters();
            ok &= CheckSignatureSkillEffects();
            ok &= CheckGameAudio();
            ok &= CheckFlyingUnitsIgnoreGroundUnits();
            ok &= CheckUnitStorage();
            ok &= CheckSellValueByInvestment();
            ok &= CheckRaidPortalTeleport();
            ok &= CheckRaidBossDeathGrantsGemsAndRespawns();
            // 씬을 다시 로드하면 그 전에 로드해둔 CharacterData 참조가 무효화될 수 있으니 항상 마지막에 실행한다.
            ok &= CheckSceneSetup();

            if (ok)
                Debug.Log("[SmokeTest] 모든 검증 통과");
            else
                Debug.LogError("[SmokeTest] 일부 검증 실패 - 위 로그 확인");
        }

        private static bool Check(CharacterData data, string expectedName)
        {
            if (data == null)
            {
                Debug.LogError($"[SmokeTest] 에셋 로드 실패: {expectedName}");
                return false;
            }

            Debug.Log($"[SmokeTest] 로드됨: {data.characterName} (등급={data.rarity}, 공격력={data.stats.attackPower})");
            return true;
        }

        private static bool ApproxLog(string label, float actual, float expected)
        {
            bool pass = Mathf.Abs(actual - expected) < 0.01f;
            Debug.Log($"[SmokeTest] {label}: actual={actual}, expected={expected}, pass={pass}");
            return pass;
        }

        private static bool LogAndCheck(string label, bool pass, string detail)
        {
            Debug.Log($"[SmokeTest] {label}: {detail}, pass={pass}");
            return pass;
        }

        // 프로젝트에 있는 모든 CharacterData 에셋이 깨짐 없이 로드되고, 등급별 개수가 기대치와 맞는지 검증한다.
        private static bool CheckFullRoster()
        {
            bool ok = true;
            var guids = AssetDatabase.FindAssets("t:CharacterData");
            var countByRarity = new Dictionary<Rarity, int>();

            foreach (var guid in guids)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var data = AssetDatabase.LoadAssetAtPath<CharacterData>(path);
                if (data == null)
                {
                    Debug.LogError($"[SmokeTest] 로드 실패: {path}");
                    ok = false;
                    continue;
                }

                if (string.IsNullOrEmpty(data.characterName))
                {
                    Debug.LogError($"[SmokeTest] characterName 비어있음: {path}");
                    ok = false;
                }

                countByRarity.TryGetValue(data.rarity, out var current);
                countByRarity[data.rarity] = current + 1;
            }

            Debug.Log($"[SmokeTest] 전체 CharacterData 에셋 수: {guids.Length}");
            foreach (var kv in countByRarity)
                Debug.Log($"[SmokeTest]  - {kv.Key}: {kv.Value}개");

            ok &= LogAndCheck("전체 에셋 43개", guids.Length == 43, guids.Length.ToString());

            // 동물 로스터(40) + 부엉이/토끼/다람쥐 조합 체인(3): 노말 10 / 매직 8 / 레어 8 / 유니크 8 / 전설 5 / 히든 4
            var expectedByRarity = new Dictionary<Rarity, int>
            {
                { Rarity.Normal, 10 },
                { Rarity.Magic, 8 },
                { Rarity.Rare, 8 },
                { Rarity.Unique, 8 },
                { Rarity.Legend, 5 },
                { Rarity.Hidden, 4 },
            };
            foreach (var kv in expectedByRarity)
            {
                int actual = countByRarity.GetValueOrDefault(kv.Key);
                ok &= LogAndCheck($"{kv.Key} 등급 유닛 수 ({kv.Value}개 기대)", actual == kv.Value, actual.ToString());
            }

            return ok;
        }

        // CombatManager가 평타 데미지/마나 획득/사망 처리/트리거 패시브를 실제로 처리하는지 검증한다.
        private static bool CheckCombat(CharacterData werewolfData, CharacterData whiteTigerData)
        {
            bool ok = true;
            var managerGo = new GameObject("SmokeTest_CombatManager");
            var allyGo = new GameObject("SmokeTest_Ally_Werewolf");
            var enemyGo = new GameObject("SmokeTest_Enemy_Target");
            var tigerGo = new GameObject("SmokeTest_Ally_WhiteTiger");
            var dummyGo = new GameObject("SmokeTest_Enemy_Dummy");
            MonsterData enemyMonster = null;
            MonsterData dummyMonster = null;

            try
            {
                var manager = managerGo.AddComponent<CombatManager>();

                var werewolfUnit = allyGo.AddComponent<BattleUnit>();
                werewolfUnit.Initialize(werewolfData);

                // 아군(BattleUnit)은 몬스터에게 공격받지 않으므로, 대상 역할은 항상 실제 EnemyUnit(합성 MonsterData)으로 만든다.
                enemyMonster = ScriptableObject.CreateInstance<MonsterData>();
                enemyMonster.monsterName = "전투 테스트용 몬스터";
                enemyMonster.baseHealth = 500f;
                enemyMonster.baseArmor = 0f;
                enemyMonster.healthGrowthPerRound = 1f;
                var enemyUnit = enemyGo.AddComponent<EnemyUnit>();
                enemyUnit.Initialize(enemyMonster, round: 1);

                bool deathFired = false;
                enemyUnit.OnDeath += _ => deathFired = true;

                manager.RegisterAlly(werewolfUnit);
                manager.RegisterEnemyTarget(enemyUnit);

                // 평타 1회: 몬스터는 방어력 0이라 데미지가 [무크리, 크리] 범위 안에 들어야 한다.
                float healthBefore = enemyUnit.CurrentHealth;
                manager.ProcessAttack(werewolfUnit);
                float actualDamage = healthBefore - enemyUnit.CurrentHealth;
                float minDamage = werewolfData.stats.attackPower;
                float maxDamage = werewolfData.stats.attackPower * werewolfData.stats.criticalMultiplier;
                ok &= LogAndCheck("평타 데미지가 기대 범위 내(무크리~크리)",
                    actualDamage >= minDamage - 0.01f && actualDamage <= maxDamage + 0.01f, actualDamage.ToString());

                // 죽을 때까지 반복 공격 -> OnDeath 발생 확인
                for (int i = 0; i < 20 && !enemyUnit.IsDead; i++)
                    manager.ProcessAttack(werewolfUnit);

                ok &= LogAndCheck("적 유닛이 사망 처리됨", enemyUnit.IsDead, enemyUnit.IsDead.ToString());
                ok &= LogAndCheck("OnDeath 이벤트 발생", deathFired, deathFired.ToString());

                // 대상이 사라진 뒤에도 예외 없이 처리되어야 한다 (자동 등록 해제 확인)
                try
                {
                    manager.ProcessAttack(werewolfUnit);
                    ok &= LogAndCheck("대상 없을 때 ProcessAttack 예외 없이 처리", true, "OK");
                }
                catch (System.Exception e)
                {
                    Debug.LogError($"[SmokeTest] 대상 없을 때 예외 발생: {e}");
                    ok = false;
                }

                // 백호의 트리거 패시브(15%)가 통계적으로 실제 발동하는지 확인.
                // 대상은 체력을 사실상 무한으로 부풀린 더미 몬스터로 만들어 도중에 죽지 않게 한다.
                var tigerUnit = tigerGo.AddComponent<BattleUnit>();
                tigerUnit.Initialize(whiteTigerData);

                dummyMonster = ScriptableObject.CreateInstance<MonsterData>();
                dummyMonster.monsterName = "트리거 테스트용 더미";
                dummyMonster.baseHealth = 100000000f;
                dummyMonster.baseArmor = 0f;
                dummyMonster.healthGrowthPerRound = 1f;
                var dummyUnit = dummyGo.AddComponent<EnemyUnit>();
                dummyUnit.Initialize(dummyMonster, round: 1);

                manager.RegisterAlly(tigerUnit);
                manager.RegisterEnemyTarget(dummyUnit);

                float mitigation = 100f / (100f + dummyMonster.baseArmor);
                float maxNoTriggerDamage = tigerUnit.EffectiveStats.attackPower * mitigation * tigerUnit.EffectiveStats.criticalMultiplier;

                // 백호의 트리거는 스턴이라 데미지로는 알 수 없다 -> 대상이 스턴 상태가 됐는지로 확인한다
                // (에디터에선 EnemyUnit.Update가 돌지 않아 스턴이 풀리지 않는다).
                // 다른 효과(추가 피해)로 바뀌어도 잡히도록 최대 평타 데미지를 넘는지도 함께 본다.
                bool triggerObserved = false;
                for (int i = 0; i < 200; i++)
                {
                    float before = dummyUnit.CurrentHealth;
                    manager.ProcessAttack(tigerUnit);
                    float damage = before - dummyUnit.CurrentHealth;
                    if (dummyUnit.IsStunned || damage > maxNoTriggerDamage + 1f)
                    {
                        triggerObserved = true;
                        break;
                    }
                }

                ok &= LogAndCheck("백호 트리거 패시브가 200회 평타 중 최소 1회 발동", triggerObserved, triggerObserved.ToString());
            }
            finally
            {
                Object.DestroyImmediate(managerGo);
                Object.DestroyImmediate(allyGo);
                Object.DestroyImmediate(enemyGo);
                Object.DestroyImmediate(tigerGo);
                Object.DestroyImmediate(dummyGo);
                if (enemyMonster != null) Object.DestroyImmediate(enemyMonster);
                if (dummyMonster != null) Object.DestroyImmediate(dummyMonster);
            }

            return ok;
        }

        // CombatManager가 attackRange(사거리) 안의 대상 중 "가장 먼저 등장한(=가장 오래 살아있는)" 쪽을
        // 고르는지 검증한다. 일부러 먼저 등장한 쪽을 더 멀리(그래도 사거리 안에) 두고, 나중에 등장한 쪽을
        // 더 가깝게 둬서 - "거리"가 아니라 "등장 순서"로 고른다는 걸 구분해서 확인한다.
        // 사거리 밖 대상은 등록돼 있어도(가장 먼저 등장했어도) 무시돼야 한다.
        private static bool CheckAttackRangeTargeting()
        {
            bool ok;
            var managerGo = new GameObject("SmokeTest_RangeCombatManager");
            var attackerGo = new GameObject("SmokeTest_RangeAttacker");
            var oldGo = new GameObject("SmokeTest_RangeOld");
            var newGo = new GameObject("SmokeTest_RangeNew");
            var outOfRangeGo = new GameObject("SmokeTest_RangeOutOfRange");
            CharacterData attackerData = null;
            MonsterData targetMonster = null;

            try
            {
                var manager = managerGo.AddComponent<CombatManager>();

                attackerData = ScriptableObject.CreateInstance<CharacterData>();
                attackerData.characterName = "사거리 테스트용 유닛";
                attackerData.stats = new CharacterStats
                {
                    attackPower = 10f,
                    attackSpeed = 1f,
                    criticalMultiplier = 1f,
                    attackRange = 5f,
                };

                var attacker = attackerGo.AddComponent<BattleUnit>();
                attacker.Initialize(attackerData);
                attackerGo.transform.position = Vector3.zero;

                targetMonster = ScriptableObject.CreateInstance<MonsterData>();
                targetMonster.monsterName = "사거리 테스트용 몬스터";
                targetMonster.baseHealth = 1000f;
                targetMonster.baseArmor = 0f;
                targetMonster.healthGrowthPerRound = 1f;

                // outOfRange를 old/new보다 먼저 등장시켜서, "가장 먼저 등장" 규칙이 사거리 필터보다
                // 우선하지 않는지(=사거리 밖이면 아무리 먼저 나왔어도 제외되는지)까지 같이 확인한다.
                var outOfRange = outOfRangeGo.AddComponent<EnemyUnit>();
                outOfRange.Initialize(targetMonster, round: 1);
                outOfRangeGo.transform.position = new Vector3(10f, 0f, 0f); // 거리 10 (사거리 밖)

                var old = oldGo.AddComponent<EnemyUnit>();
                old.Initialize(targetMonster, round: 1); // outOfRange보다 나중, new보다 먼저 등장 (SpawnOrder가 더 작음)
                oldGo.transform.position = new Vector3(4.5f, 0f, 0f); // 거리 4.5 (사거리 이내, new보다 멂)

                var newer = newGo.AddComponent<EnemyUnit>();
                newer.Initialize(targetMonster, round: 1); // 가장 나중에 등장
                newGo.transform.position = new Vector3(3f, 0f, 0f); // 거리 3 (사거리 이내, old보다 가까움)

                manager.RegisterAlly(attacker);
                manager.RegisterEnemyTarget(newer); // 등록 순서도 일부러 섞어서, 등록 순서가 아니라 SpawnOrder로 고르는지 확인
                manager.RegisterEnemyTarget(outOfRange);
                manager.RegisterEnemyTarget(old);

                float oldHealthBefore = old.CurrentHealth;
                float newHealthBefore = newer.CurrentHealth;
                float outHealthBefore = outOfRange.CurrentHealth;

                manager.ProcessAttack(attacker);

                ok = LogAndCheck("사거리 안에서 더 멀지만 먼저 등장한 대상이 피격됨",
                    old.CurrentHealth < oldHealthBefore, old.CurrentHealth.ToString());
                ok &= LogAndCheck("더 가깝지만 나중에 등장한 대상은 안 맞음",
                    Mathf.Approximately(newer.CurrentHealth, newHealthBefore), newer.CurrentHealth.ToString());
                ok &= LogAndCheck("가장 먼저 등장했어도 사거리 밖이면 안 맞음",
                    Mathf.Approximately(outOfRange.CurrentHealth, outHealthBefore), outOfRange.CurrentHealth.ToString());

                // old가 빠지면 사거리 안에 남은 newer가 다음으로 오래된 대상으로서 맞아야 한다.
                manager.UnregisterEnemyTarget(old);
                float newHealthBefore2 = newer.CurrentHealth;
                manager.ProcessAttack(attacker);
                ok &= LogAndCheck("가장 오래된 대상이 빠지면 다음으로 오래된(사거리 안) 대상이 피격됨",
                    newer.CurrentHealth < newHealthBefore2, newer.CurrentHealth.ToString());

                // 사거리 안에 아무도 안 남으면 아예 공격하지 않아야 한다 (사거리 무제한으로 새지 않는지 확인)
                manager.UnregisterEnemyTarget(newer);
                float outHealthBefore2 = outOfRange.CurrentHealth;
                manager.ProcessAttack(attacker);
                ok &= LogAndCheck("사거리 안에 대상이 없으면 공격하지 않음",
                    Mathf.Approximately(outOfRange.CurrentHealth, outHealthBefore2), outOfRange.CurrentHealth.ToString());
            }
            finally
            {
                Object.DestroyImmediate(managerGo);
                Object.DestroyImmediate(attackerGo);
                Object.DestroyImmediate(oldGo);
                Object.DestroyImmediate(newGo);
                Object.DestroyImmediate(outOfRangeGo);
                if (attackerData != null) Object.DestroyImmediate(attackerData);
                if (targetMonster != null) Object.DestroyImmediate(targetMonster);
            }

            return ok;
        }

        // WaveSpawner가 라운드 진행/보스 등장 규칙/생존 몬스터 상한/필수클리어 게임오버를 올바르게 처리하는지 검증한다.
        private static bool CheckWaveSpawner()
        {
            bool ok = true;

            var defaultConfig = AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/Data/Wave/DefaultWaveConfig.asset");
            var lineMonster = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Data/Monsters/LineMonster_Basic.asset");
            var boss = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Data/Monsters/Boss_ChaosGuardian.asset");

            ok &= LogAndCheck("DefaultWaveConfig 로드", defaultConfig != null, (defaultConfig != null).ToString());
            ok &= LogAndCheck("LineMonster_Basic 로드", lineMonster != null, (lineMonster != null).ToString());
            ok &= LogAndCheck("Boss_ChaosGuardian 로드", boss != null, (boss != null).ToString());
            if (defaultConfig != null)
                ok &= LogAndCheck("DefaultWaveConfig.totalRounds == 85", defaultConfig.totalRounds == 85, defaultConfig.totalRounds.ToString());

            // 빠른 시뮬레이션을 위한 합성 몬스터 템플릿 (진행속도를 크게 올려 라운드 시간 내에 도착하게 함)
            var fastMonster = ScriptableObject.CreateInstance<MonsterData>();
            fastMonster.monsterName = "테스트용 마수";
            fastMonster.baseHealth = 50;
            fastMonster.baseArmor = 0;
            fastMonster.healthGrowthPerRound = 1f;
            fastMonster.moveSpeed = 200f; // 0.5초면 도착
            fastMonster.goldReward = 1;

            var fastBoss = ScriptableObject.CreateInstance<MonsterData>();
            fastBoss.monsterName = "테스트용 보스";
            fastBoss.baseHealth = 50;
            fastBoss.baseArmor = 0;
            fastBoss.healthGrowthPerRound = 1f;
            fastBoss.moveSpeed = 200f;
            fastBoss.goldReward = 10;
            fastBoss.isBoss = true;

            ok &= CheckGoldRewardGrowsWithRound();
            ok &= CheckWaveProgressionAndBossRounds(fastMonster);
            ok &= CheckWaveMaxAliveMonstersGameOver(fastMonster);
            ok &= CheckWaveMandatoryClearFailure(fastMonster);

            Object.DestroyImmediate(fastMonster);
            Object.DestroyImmediate(fastBoss);

            return ok;
        }

        // 쉬움 난이도 설정대로 라운드가 높을수록 처치 골드가 늘어나는지 확인한다.
        private static bool CheckGoldRewardGrowsWithRound()
        {
            var easy = AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/Data/Wave/EasyWaveConfig.asset");
            var line = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Data/Monsters/LineMonster_Basic.asset");
            bool ok = LogAndCheck("EasyWaveConfig 로드", easy != null, (easy != null).ToString());
            if (easy == null || line == null) return ok;

            ok &= LogAndCheck("쉬움 난이도 40라운드", easy.totalRounds == 40, easy.totalRounds.ToString());

            var go = new GameObject("SmokeTest_GoldGrowth");
            try
            {
                var spawner = go.AddComponent<WaveSpawner>();
                spawner.Configure(easy, line, null, null);

                int Reward(int round)
                {
                    var enemyGo = new GameObject("SmokeTest_GoldGrowth_Enemy");
                    enemyGo.transform.SetParent(go.transform);
                    var enemy = enemyGo.AddComponent<EnemyUnit>();
                    enemy.Initialize(line, round);
                    return spawner.GetGoldReward(enemy);
                }

                int r1 = Reward(1), r20 = Reward(20), r40 = Reward(40);
                ok &= LogAndCheck("1라운드 처치 골드 = 기본값", r1 == line.goldReward, r1.ToString());
                ok &= LogAndCheck("라운드가 오를수록 처치 골드 증가 (1 < 20 < 40)", r1 < r20 && r20 < r40, $"{r1} / {r20} / {r40}");
                int r10 = Reward(10), r11 = Reward(11);
                ok &= LogAndCheck("10라운드마다 처치 골드가 크게 뛴다 (11라운드 >= 10라운드 x1.8)", r11 >= r10 * 1.8f, $"{r10} -> {r11}");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }

            return ok;
        }

        // 시나리오 A: 보스 없는 15라운드를 전부 통과하면서, 좌/우 보스 라운드 판정이 맞는지 확인한다.
        private static bool CheckWaveProgressionAndBossRounds(MonsterData fastMonster)
        {
            var config = ScriptableObject.CreateInstance<WaveConfig>();
            config.totalRounds = 15;
            config.monstersPerRound = 2;
            config.earlyRoundThreshold = 0; // 전 라운드 동일한 길이 사용
            config.earlyRoundDuration = 2f;
            config.lateRoundDuration = 2f;
            config.leftBossInterval = 10;
            config.rightBossOffset = 3;
            config.mandatoryClearRounds = new int[0];

            var go = new GameObject("SmokeTest_WaveSpawner_A");
            bool ok;
            try
            {
                var spawner = go.AddComponent<WaveSpawner>();
                spawner.Configure(config, fastMonster, fastMonster, fastMonster);

                var bossRoundsSeen = new Dictionary<int, (bool left, bool right)>();
                int spawnCount = 0;
                spawner.OnRoundStarted += (round, left, right) => bossRoundsSeen[round] = (left, right);
                spawner.OnMonsterSpawned += _ => spawnCount++;

                spawner.StartRun();
                for (int i = 0; i < 2000 && !spawner.IsAllRoundsCleared && !spawner.IsGameOver; i++)
                    spawner.Tick(0.1f);

                ok = LogAndCheck("15라운드 전부 클리어(보스 없음)", spawner.IsAllRoundsCleared, spawner.IsAllRoundsCleared.ToString());
                ok &= LogAndCheck("게임오버 발생 안 함", !spawner.IsGameOver, spawner.IsGameOver.ToString());
                ok &= LogAndCheck("10라운드 = 좌측 보스", bossRoundsSeen.TryGetValue(10, out var r10) && r10.left, bossRoundsSeen.GetValueOrDefault(10).ToString());
                ok &= LogAndCheck("3라운드 = 우측 보스", bossRoundsSeen.TryGetValue(3, out var r3) && r3.right, bossRoundsSeen.GetValueOrDefault(3).ToString());
                ok &= LogAndCheck("13라운드 = 우측 보스", bossRoundsSeen.TryGetValue(13, out var r13) && r13.right, bossRoundsSeen.GetValueOrDefault(13).ToString());
                // 15라운드 * 2마리 + 보스 3회(3,10,13라운드) = 33마리
                ok &= LogAndCheck("총 스폰 수 33마리", spawnCount == 33, spawnCount.ToString());
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(config);
            }

            return ok;
        }

        // 시나리오 B: 몬스터는 죽지 않는 한 계속 순찰하며 쌓이므로, 생존 마릿수가 상한에 도달하면 게임오버가 되어야 한다.
        private static bool CheckWaveMaxAliveMonstersGameOver(MonsterData fastMonster)
        {
            var config = ScriptableObject.CreateInstance<WaveConfig>();
            config.totalRounds = 20;
            config.monstersPerRound = 1;
            config.earlyRoundThreshold = 0;
            config.earlyRoundDuration = 1f;
            config.lateRoundDuration = 1f;
            config.leftBossInterval = 0;
            config.rightBossOffset = 0;
            config.mandatoryClearRounds = new int[0];
            config.maxAliveMonsters = 3;

            var go = new GameObject("SmokeTest_WaveSpawner_B");
            bool ok;
            try
            {
                var spawner = go.AddComponent<WaveSpawner>();
                spawner.Configure(config, fastMonster, null, null);

                string gameOverReason = null;
                spawner.OnGameOver += reason => gameOverReason = reason;

                spawner.StartRun();
                for (int i = 0; i < 2000 && !spawner.IsAllRoundsCleared && !spawner.IsGameOver; i++)
                    spawner.Tick(0.1f);

                ok = LogAndCheck("생존 몬스터 상한 도달로 게임오버 발생", spawner.IsGameOver, spawner.IsGameOver.ToString());
                ok &= LogAndCheck("생존 몬스터 수가 상한과 일치", spawner.AliveMonsterCount == 3, spawner.AliveMonsterCount.ToString());
                ok &= LogAndCheck("게임오버 사유에 '생존 몬스터' 포함", gameOverReason != null && gameOverReason.Contains("생존 몬스터"), gameOverReason ?? "null");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(config);
            }

            return ok;
        }

        // 시나리오 C: 필수 클리어 라운드의 몬스터를 처치하지 못하고 통과시키면 즉시 게임오버가 되어야 한다.
        private static bool CheckWaveMandatoryClearFailure(MonsterData fastMonster)
        {
            var config = ScriptableObject.CreateInstance<WaveConfig>();
            config.totalRounds = 5;
            config.monstersPerRound = 1;
            config.earlyRoundThreshold = 0;
            config.earlyRoundDuration = 1f;
            config.lateRoundDuration = 1f;
            config.leftBossInterval = 0;
            config.rightBossOffset = 0;
            config.mandatoryClearRounds = new[] { 2 };

            var go = new GameObject("SmokeTest_WaveSpawner_C");
            bool ok;
            try
            {
                var spawner = go.AddComponent<WaveSpawner>();
                spawner.Configure(config, fastMonster, null, null);

                string gameOverReason = null;
                spawner.OnGameOver += reason => gameOverReason = reason;

                spawner.StartRun();
                for (int i = 0; i < 200 && !spawner.IsAllRoundsCleared && !spawner.IsGameOver; i++)
                    spawner.Tick(0.1f);

                ok = LogAndCheck("필수 클리어 실패로 게임오버 발생", spawner.IsGameOver, spawner.IsGameOver.ToString());
                ok &= LogAndCheck("게임오버 사유에 '필수 클리어 실패' 포함", gameOverReason != null && gameOverReason.Contains("필수 클리어 실패"), gameOverReason ?? "null");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(config);
            }

            return ok;
        }

        // BattleUnit(아군)이 CombatManager를 통해 실제 EnemyUnit(웨이브 몬스터)을 공격하는지 검증한다.
        private static bool CheckBattleUnitAttacksEnemyUnit(CharacterData werewolfData)
        {
            bool ok = true;
            var lineMonster = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Data/Monsters/LineMonster_Basic.asset");

            var managerGo = new GameObject("SmokeTest_BvE_CombatManager");
            var allyGo = new GameObject("SmokeTest_BvE_Ally");
            var enemyGo = new GameObject("SmokeTest_BvE_Enemy");

            try
            {
                var manager = managerGo.AddComponent<CombatManager>();

                var werewolfUnit = allyGo.AddComponent<BattleUnit>();
                werewolfUnit.Initialize(werewolfData);
                manager.RegisterAlly(werewolfUnit);

                var enemy = enemyGo.AddComponent<EnemyUnit>();
                enemy.Initialize(lineMonster, round: 1);
                manager.RegisterEnemyTarget(enemy);

                // 웨어울프가 평타로 실제 EnemyUnit의 체력을 깎아야 한다 (몬스터 방어력 0 -> 감쇄 없음).
                float healthBefore = enemy.CurrentHealth;
                manager.ProcessAttack(werewolfUnit);
                float damage = healthBefore - enemy.CurrentHealth;
                // 몬스터 체력이 한 방보다 낮으면 남은 체력만큼만 깎이므로 기대 범위도 체력으로 잘라준다.
                float minDamage = Mathf.Min(werewolfData.stats.attackPower, healthBefore);
                float maxDamage = Mathf.Min(werewolfData.stats.attackPower * werewolfData.stats.criticalMultiplier, healthBefore);
                ok &= LogAndCheck("BattleUnit -> EnemyUnit 평타 데미지 범위 내",
                    damage >= minDamage - 0.01f && damage <= maxDamage + 0.01f, damage.ToString());

                // 몬스터가 죽으면 더 이상 유효 타겟이 아니어야 한다.
                enemy.TakeTrueDamage(9999f);
                ok &= LogAndCheck("사망한 몬스터는 IsTargetable == false", !enemy.IsTargetable, enemy.IsTargetable.ToString());

                float healthBeforeSecond = enemy.CurrentHealth;
                manager.ProcessAttack(werewolfUnit);
                ok &= ApproxLog("사망한 몬스터는 더 이상 공격받지 않음", enemy.CurrentHealth, healthBeforeSecond);
            }
            finally
            {
                Object.DestroyImmediate(managerGo);
                Object.DestroyImmediate(allyGo);
                Object.DestroyImmediate(enemyGo);
            }

            ok &= CheckWaveSpawnerAutoRegistersWithCombatManager(werewolfData, lineMonster);

            return ok;
        }

        // WaveSpawner가 스폰한 몬스터를 CombatManager에 자동 등록해서, 실제로 공격 가능한지 확인한다.
        private static bool CheckWaveSpawnerAutoRegistersWithCombatManager(CharacterData werewolfData, MonsterData lineMonster)
        {
            var config = ScriptableObject.CreateInstance<WaveConfig>();
            config.totalRounds = 3;
            config.monstersPerRound = 2; // spawnInterval(=duration/개수)이 라운드 길이보다 짧아야 라운드 도중 스폰됨
            config.earlyRoundThreshold = 0;
            config.earlyRoundDuration = 100f; // 라운드가 끝나기 전에 직접 공격을 시도할 시간을 넉넉히 확보
            config.lateRoundDuration = 100f;
            config.leftBossInterval = 0;
            config.rightBossOffset = 0;
            config.mandatoryClearRounds = new int[0];

            var managerGo = new GameObject("SmokeTest_WaveIntegration_CombatManager");
            var allyGo = new GameObject("SmokeTest_WaveIntegration_Ally");
            var spawnerGo = new GameObject("SmokeTest_WaveIntegration_Spawner");

            bool ok;
            try
            {
                var manager = managerGo.AddComponent<CombatManager>();
                var werewolfUnit = allyGo.AddComponent<BattleUnit>();
                werewolfUnit.Initialize(werewolfData);
                manager.RegisterAlly(werewolfUnit);

                var spawner = spawnerGo.AddComponent<WaveSpawner>();
                spawner.Configure(config, lineMonster, null, null);
                spawner.SetCombatManager(manager);

                EnemyUnit spawnedEnemy = null;
                spawner.OnMonsterSpawned += e => spawnedEnemy = e;

                spawner.StartRun();
                spawner.Tick(60f); // spawnInterval=50초 지점에서 첫 몬스터가 스폰되도록 시간 진행 (라운드는 아직 안 끝남)

                ok = LogAndCheck("웨이브 스폰 이벤트 발생", spawnedEnemy != null, (spawnedEnemy != null).ToString());

                if (spawnedEnemy != null)
                {
                    float before = spawnedEnemy.CurrentHealth;
                    manager.ProcessAttack(werewolfUnit);
                    float damage = before - spawnedEnemy.CurrentHealth;
                    ok &= LogAndCheck("WaveSpawner가 자동 등록한 몬스터를 실제로 공격함", damage > 0f, damage.ToString());
                }
            }
            finally
            {
                Object.DestroyImmediate(managerGo);
                Object.DestroyImmediate(allyGo);
                Object.DestroyImmediate(spawnerGo);
                Object.DestroyImmediate(config);
            }

            return ok;
        }

        // PlacementGrid가 워크래프트3식 격자 배치(배치/이동/해제)를 올바르게 처리하는지 검증한다.
        private static bool CheckPlacementGrid(CharacterData puppyData, CharacterData werewolfData, CharacterData whiteTigerData)
        {
            bool ok = true;

            var managerGo = new GameObject("SmokeTest_Placement_CombatManager");
            var gridGo = new GameObject("SmokeTest_Placement_Grid");

            try
            {
                var combatManager = managerGo.AddComponent<CombatManager>();

                var grid = gridGo.AddComponent<PlacementGrid>();
                grid.Configure(3, 3, combatManager);

                // 배치 / 중복 배치 방지 (더 이상 격자 범위 제한은 없다 - 스폰 지점에서 가장 가까운 빈 자리를 찾는 방식이라
                // 유닛 수에 상한이 없어야 하므로, 아주 먼 좌표에도 배치가 성공해야 한다)
                ok &= LogAndCheck("(0,0)에 강아지 배치 성공", grid.TryPlaceUnit(0, 0, puppyData, out var puppyUnit), "true");
                ok &= LogAndCheck("이미 찬 슬롯에는 배치 실패", !grid.TryPlaceUnit(0, 0, werewolfData, out _), "true");
                ok &= LogAndCheck("(1,0)에 웨어울프 배치 성공", grid.TryPlaceUnit(1, 0, werewolfData, out var werewolfUnit), "true");
                ok &= LogAndCheck("먼 좌표(5,5)에도 배치 성공(상한 없음)", grid.TryPlaceUnit(5, 5, whiteTigerData, out var farUnit), "true");
                ok &= LogAndCheck("GetUnitAt(0,0)이 강아지 유닛 반환", grid.GetUnitAt(0, 0) == puppyUnit, "true");

                grid.TryRemoveUnit(5, 5); // 이후 (1,0) 재사용 테스트와 겹치지 않도록 바로 정리

                // 이동
                ok &= LogAndCheck("(1,0)->(2,0) 이동 성공", grid.TryMoveUnit(1, 0, 2, 0), "true");
                ok &= LogAndCheck("이동 후 원래 슬롯은 비어있음", !grid.IsSlotOccupied(1, 0), "true");
                ok &= LogAndCheck("찬 슬롯으로는 이동 실패", !grid.TryMoveUnit(2, 0, 0, 0), "true");

                // 세 번째 유닛 배치
                ok &= LogAndCheck("(1,0)에 백호 배치 성공", grid.TryPlaceUnit(1, 0, whiteTigerData, out var whiteTigerUnit), "true");
                ok &= LogAndCheck("배치된 백호의 EffectiveStats가 기본 스탯과 일치", whiteTigerUnit.EffectiveStats.attackSpeed == whiteTigerData.stats.attackSpeed,
                    whiteTigerUnit.EffectiveStats.attackSpeed.ToString());

                // 명시적 해제 (판매 등) 시 OnUnitRemoved 이벤트가 발생하는지 확인
                bool removedEventFired = false;
                grid.OnUnitRemoved += (_, _, _) => removedEventFired = true;
                ok &= LogAndCheck("(2,0) 유닛 해제 성공", grid.TryRemoveUnit(2, 0), "true");
                ok &= LogAndCheck("해제 후 슬롯이 비어있음", !grid.IsSlotOccupied(2, 0), "true");
                ok &= LogAndCheck("해제 시 OnUnitRemoved 이벤트 발생", removedEventFired, removedEventFired.ToString());
            }
            finally
            {
                Object.DestroyImmediate(managerGo);
                Object.DestroyImmediate(gridGo);
            }

            return ok;
        }

        // GameManager가 배치/전투/웨이브/골드/승패 판정을 실제로 하나로 엮어 돌리는지 검증한다.
        private static bool CheckGameManager(CharacterData puppyData, CharacterData werewolfData, CharacterData whiteTigerData)
        {
            var lineMonster = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Data/Monsters/LineMonster_Basic.asset");

            var fastConfig = ScriptableObject.CreateInstance<WaveConfig>();
            fastConfig.totalRounds = 3;
            fastConfig.monstersPerRound = 1;
            fastConfig.earlyRoundThreshold = 0;
            fastConfig.earlyRoundDuration = 100f;
            fastConfig.lateRoundDuration = 100f;
            fastConfig.leftBossInterval = 0;
            fastConfig.rightBossOffset = 0;
            fastConfig.mandatoryClearRounds = new int[0];

            bool ok = CheckGameManagerPlacementAndKillReward(puppyData, werewolfData, whiteTigerData, lineMonster, fastConfig);
            ok &= CheckGameManagerVictory(lineMonster);
            ok &= CheckGameManagerDefeat(lineMonster);

            Object.DestroyImmediate(fastConfig);
            return ok;
        }

        private static bool CheckGameManagerPlacementAndKillReward(CharacterData puppyData, CharacterData werewolfData,
            CharacterData whiteTigerData, MonsterData lineMonster, WaveConfig fastConfig)
        {
            var go = new GameObject("SmokeTest_GameManager_Main");
            bool ok;
            try
            {
                var game = go.AddComponent<GameManager>();
                game.Configure(3, 3, fastConfig, lineMonster, null, null);

                // 웨이브 시작 전에도 배치가 가능해야 한다.
                game.PlaceUnit(0, 0, puppyData, out var puppyUnit);
                game.PlaceUnit(1, 0, werewolfData, out var werewolfUnit);
                game.PlaceUnit(2, 0, whiteTigerData, out var whiteTigerUnit);

                ok = LogAndCheck("웨이브 시작 전에도 3체 배치 성공",
                    puppyUnit != null && werewolfUnit != null && whiteTigerUnit != null, "true");

                int goldSeen = -1;
                game.OnGoldChanged += g => goldSeen = g;

                EnemyUnit spawnedEnemy = null;
                game.WaveSpawner.OnMonsterSpawned += e => spawnedEnemy = e;

                game.StartGame();
                game.WaveSpawner.Tick(60f); // monstersPerRound=1, earlyRoundDuration=100 -> spawnInterval=100. 넉넉히 진행만 시켜 스폰 대기

                // monstersPerRound가 1이면 spawnInterval == 라운드 길이라 라운드가 끝나야 스폰된다.
                // 그래서 라운드가 끝나는 시점까지 마저 진행시킨다.
                for (int i = 0; i < 50 && spawnedEnemy == null; i++)
                    game.WaveSpawner.Tick(1f);

                ok &= LogAndCheck("게임 시작 후 몬스터 스폰됨", spawnedEnemy != null, (spawnedEnemy != null).ToString());

                if (spawnedEnemy != null)
                {
                    for (int i = 0; i < 20 && !spawnedEnemy.IsDead; i++)
                        game.CombatManager.ProcessAttack(werewolfUnit);

                    ok &= LogAndCheck("배치된 아군이 스폰된 몬스터를 처치함", spawnedEnemy.IsDead, spawnedEnemy.IsDead.ToString());
                    ok &= LogAndCheck("처치 보상으로 골드 지급됨", game.Gold == lineMonster.goldReward, game.Gold.ToString());
                    ok &= LogAndCheck("OnGoldChanged 이벤트 발생", goldSeen == lineMonster.goldReward, goldSeen.ToString());
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }

            return ok;
        }

        private static bool CheckGameManagerVictory(MonsterData lineMonster)
        {
            var config = ScriptableObject.CreateInstance<WaveConfig>();
            config.totalRounds = 2;
            config.monstersPerRound = 1;
            config.earlyRoundThreshold = 0;
            config.earlyRoundDuration = 1f;
            config.lateRoundDuration = 1f;
            config.leftBossInterval = 0;
            config.rightBossOffset = 0;
            config.mandatoryClearRounds = new int[0];

            var fastMonster = ScriptableObject.CreateInstance<MonsterData>();
            fastMonster.monsterName = "빠른 마수";
            fastMonster.baseHealth = 10;
            fastMonster.moveSpeed = 200f;

            var go = new GameObject("SmokeTest_GameManager_Victory");
            bool ok;
            try
            {
                var game = go.AddComponent<GameManager>();
                game.Configure(3, 3, config, fastMonster, null, null);

                bool? victoryResult = null;
                string reason = null;
                game.OnGameEnded += (victory, r) => { victoryResult = victory; reason = r; };

                game.StartGame();
                for (int i = 0; i < 500 && !game.IsGameOver; i++)
                    game.WaveSpawner.Tick(0.1f);

                ok = LogAndCheck("전체 라운드 클리어 시 게임 종료", game.IsGameOver, game.IsGameOver.ToString());
                ok &= LogAndCheck("승리로 판정됨", game.IsVictory, game.IsVictory.ToString());
                ok &= LogAndCheck("OnGameEnded(true, ...)로 발생", victoryResult == true, (victoryResult ?? false).ToString());
                Debug.Log($"[SmokeTest] 승리 사유: {reason}");
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(config);
                Object.DestroyImmediate(fastMonster);
            }

            return ok;
        }

        private static bool CheckGameManagerDefeat(MonsterData lineMonster)
        {
            var config = ScriptableObject.CreateInstance<WaveConfig>();
            config.totalRounds = 20;
            config.monstersPerRound = 1;
            config.earlyRoundThreshold = 0;
            config.earlyRoundDuration = 1f;
            config.lateRoundDuration = 1f;
            config.leftBossInterval = 0;
            config.rightBossOffset = 0;
            config.mandatoryClearRounds = new int[0];
            config.maxAliveMonsters = 2;

            var fastMonster = ScriptableObject.CreateInstance<MonsterData>();
            fastMonster.monsterName = "빠른 마수";
            fastMonster.baseHealth = 10;
            fastMonster.moveSpeed = 200f;

            var go = new GameObject("SmokeTest_GameManager_Defeat");
            bool ok;
            try
            {
                var game = go.AddComponent<GameManager>();
                game.Configure(3, 3, config, fastMonster, null, null);

                bool? victoryResult = null;
                game.OnGameEnded += (victory, _) => victoryResult = victory;

                game.StartGame(); // 아무도 배치하지 않아서 몬스터가 죽지 않고 계속 쌓임
                for (int i = 0; i < 500 && !game.IsGameOver; i++)
                    game.WaveSpawner.Tick(0.1f);

                ok = LogAndCheck("생존 몬스터 상한 도달 시 게임 종료", game.IsGameOver, game.IsGameOver.ToString());
                ok &= LogAndCheck("패배로 판정됨", !game.IsVictory, game.IsVictory.ToString());
                ok &= LogAndCheck("OnGameEnded(false, ...)로 발생", victoryResult == false, (victoryResult ?? true).ToString());
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(config);
                Object.DestroyImmediate(fastMonster);
            }

            return ok;
        }

        // SampleScene.unity에 추가한 GameBootstrap 오브젝트가 실제로 씬에 존재하고
        // 스크립트 참조가 깨지지 않았는지(= 손으로 수정한 씬 YAML이 유효한지) 확인한다.
        private static bool CheckSceneSetup()
        {
            var scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity", OpenSceneMode.Single);
            bool ok = LogAndCheck("SampleScene 로드 성공", scene.IsValid(), scene.IsValid().ToString());

            var bootstrapGo = GameObject.Find("GameBootstrap");
            ok &= LogAndCheck("GameBootstrap 오브젝트 존재", bootstrapGo != null, (bootstrapGo != null).ToString());

            if (bootstrapGo != null)
            {
                var bootstrap = bootstrapGo.GetComponent<GameBootstrap>();
                ok &= LogAndCheck("GameBootstrap 컴포넌트 스크립트 참조 정상", bootstrap != null, (bootstrap != null).ToString());
            }

            return ok;
        }

        // 클릭/드래그 선택 판정(SelectionMath)이 화면 좌표 기준으로 올바르게 동작하는지 검증한다.
        // 실제 마우스 입력 없이, 같은 카메라의 WorldToScreenPoint로부터 좌표를 역산해서 해상도에 무관하게 검증한다.
        private static bool CheckSelectionMath()
        {
            bool ok;
            var camGo = new GameObject("SmokeTest_SelectionCamera");
            var leftGo = new GameObject("SmokeTest_Left");
            var midGo = new GameObject("SmokeTest_Mid");
            var rightGo = new GameObject("SmokeTest_Right");

            try
            {
                var cam = camGo.AddComponent<Camera>();
                cam.orthographic = true;
                cam.orthographicSize = 5f;
                camGo.transform.position = new Vector3(0f, 0f, -10f);

                leftGo.transform.position = new Vector3(-3f, 0f, 0f);
                midGo.transform.position = new Vector3(0f, 0f, 0f);
                rightGo.transform.position = new Vector3(3f, 0f, 0f);

                var left = leftGo.AddComponent<Selectable>();
                var mid = midGo.AddComponent<Selectable>();
                var right = rightGo.AddComponent<Selectable>();
                left.Initialize(null, null);
                mid.Initialize(null, null);
                right.Initialize(null, null);

                var all = new List<Selectable> { left, mid, right };

                Vector2 midScreen = cam.WorldToScreenPoint(midGo.transform.position);
                var nearest = SelectionMath.FindNearest(all, cam, midScreen, 10f);
                ok = LogAndCheck("클릭 지점과 가장 가까운 유닛(가운데) 선택", nearest == mid, (nearest == mid).ToString());

                Vector2 farPoint = midScreen + new Vector2(10000f, 10000f);
                var nothingNearby = SelectionMath.FindNearest(all, cam, farPoint, 10f);
                ok &= LogAndCheck("반경 밖 클릭은 아무것도 선택하지 않음", nothingNearby == null, (nothingNearby == null).ToString());

                Vector2 leftScreen = cam.WorldToScreenPoint(leftGo.transform.position);
                float xMin = Mathf.Min(leftScreen.x, midScreen.x) - 5f;
                float xMax = Mathf.Max(leftScreen.x, midScreen.x) + 5f;
                var dragRect = new Rect(xMin, -1e6f, xMax - xMin, 2e6f); // y는 전부 포함시키고 x만으로 왼쪽/가운데만 가려냄

                var found = SelectionMath.FindInRect(all, cam, dragRect);
                ok &= LogAndCheck("드래그 선택 범위: 왼쪽+가운데만 포함, 오른쪽 제외",
                    found.Contains(left) && found.Contains(mid) && !found.Contains(right),
                    $"count={found.Count}");
            }
            finally
            {
                Object.DestroyImmediate(camGo);
                Object.DestroyImmediate(leftGo);
                Object.DestroyImmediate(midGo);
                Object.DestroyImmediate(rightGo);
            }

            return ok;
        }

        // UnitMover가 실제로 목표 지점까지 이동하고, 도착하면 멈추는지 검증한다.
        private static bool CheckUnitMover()
        {
            bool ok;
            var go = new GameObject("SmokeTest_UnitMover");
            try
            {
                go.transform.position = Vector3.zero;
                var mover = go.AddComponent<UnitMover>();

                var destination = new Vector3(5f, 0f, 0f);
                mover.MoveTo(destination);
                ok = LogAndCheck("이동 명령 직후 IsMoving == true", mover.IsMoving, mover.IsMoving.ToString());

                for (int i = 0; i < 200 && mover.IsMoving; i++)
                    mover.Tick(0.1f);

                ok &= ApproxLog("충분한 시간 후 목표 지점에 도달", go.transform.position.x, destination.x);
                ok &= LogAndCheck("도착 후 IsMoving == false", !mover.IsMoving, mover.IsMoving.ToString());
            }
            finally
            {
                Object.DestroyImmediate(go);
            }

            return ok;
        }

        // 이동 중인 유닛이 멈춘 유닛과 부딪혀도 멈춘 유닛은 밀리지 않고, 이동 중인 유닛이 옆으로 돌아서 목적지에 가는지,
        // 목적지를 멈춘 유닛이 차지하고 있으면 계속 비비지 않고 그 앞에서 멈추는지 검증한다.
        // (에디터에선 OnEnable/Update가 돌지 않아 등록과 프레임 처리를 리플렉션으로 직접 호출한다.)
        private static bool CheckMovingUnitDoesNotPushStationary()
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var onEnable = typeof(UnitMover).GetMethod("OnEnable", flags);
            var onDisable = typeof(UnitMover).GetMethod("OnDisable", flags);
            var resolve = typeof(UnitMover).GetMethod("ResolveOverlap", flags);
            var blockedState = typeof(UnitMover).GetMethod("UpdateBlockedState", flags);

            var stationaryGo = new GameObject("SmokeTest_Push_Stationary");
            var movingGo = new GameObject("SmokeTest_Push_Moving");
            var stationary = stationaryGo.AddComponent<UnitMover>();
            var moving = movingGo.AddComponent<UnitMover>();
            bool ok = true;
            try
            {
                onEnable.Invoke(stationary, null);
                onEnable.Invoke(moving, null);
                moving.SetMoveSpeed(5f);

                void Frame()
                {
                    const float dt = 1f / 60f;
                    stationary.Tick(dt);
                    moving.Tick(dt);
                    bool sBlocked = (bool)resolve.Invoke(stationary, null);
                    blockedState.Invoke(stationary, new object[] { sBlocked, dt });
                    bool mBlocked = (bool)resolve.Invoke(moving, null);
                    blockedState.Invoke(moving, new object[] { mBlocked, dt });
                }

                // 1) 정면으로 지나가기: 멈춘 유닛(원점)을 관통하는 직선 경로
                stationaryGo.transform.position = Vector3.zero;
                movingGo.transform.position = new Vector3(-4f, 0f, 0f);
                var destination = new Vector3(4f, 0f, 0f);
                moving.MoveTo(destination);
                float minDistance = float.MaxValue;
                for (int i = 0; i < 600 && moving.IsMoving; i++)
                {
                    Frame();
                    minDistance = Mathf.Min(minDistance, Vector3.Distance(movingGo.transform.position, stationaryGo.transform.position));
                }
                ok &= LogAndCheck("부딪혀도 멈춘 유닛은 제자리 (밀리지 않음)", stationaryGo.transform.position == Vector3.zero,
                    stationaryGo.transform.position.ToString("F3"));
                ok &= LogAndCheck("이동 중인 유닛은 돌아서 목적지에 도착", !moving.IsMoving &&
                    Vector3.Distance(movingGo.transform.position, destination) < 0.05f, movingGo.transform.position.ToString("F2"));
                ok &= LogAndCheck("지나가는 동안 서로 겹치지 않음", minDistance > UnitMover.SeparationDistance - 0.15f, minDistance.ToString("F2"));

                // 2) 목적지를 멈춘 유닛이 차지하고 있는 경우: 그 앞에서 포기하고 멈춘다
                movingGo.transform.position = new Vector3(-4f, 0f, 0f);
                moving.MoveTo(Vector3.zero);
                int frames = 0;
                for (; frames < 600 && moving.IsMoving; frames++) Frame();
                ok &= LogAndCheck("차지된 목적지 앞에서 멈춤 (계속 비비지 않음)", !moving.IsMoving, $"frames={frames}");
                ok &= LogAndCheck("차지된 목적지에서도 멈춘 유닛은 제자리", stationaryGo.transform.position == Vector3.zero,
                    stationaryGo.transform.position.ToString("F3"));
            }
            finally
            {
                onDisable.Invoke(stationary, null);
                onDisable.Invoke(moving, null);
                Object.DestroyImmediate(stationaryGo);
                Object.DestroyImmediate(movingGo);
            }

            return ok;
        }

        // 하늘을 나는 유닛은 지상 유닛과 겹쳐 있어도 서로 밀어내지 않고, 같은 층끼리만 밀어내는지 검증한다.
        private static bool CheckFlyingUnitsIgnoreGroundUnits()
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            var onEnable = typeof(UnitMover).GetMethod("OnEnable", flags);
            var onDisable = typeof(UnitMover).GetMethod("OnDisable", flags);
            var resolve = typeof(UnitMover).GetMethod("ResolveOverlap", flags);

            var groundGo = new GameObject("SmokeTest_Fly_Ground");
            var flyerGo = new GameObject("SmokeTest_Fly_Flyer");
            var flyer2Go = new GameObject("SmokeTest_Fly_Flyer2");
            var ground = groundGo.AddComponent<UnitMover>();
            var flyer = flyerGo.AddComponent<UnitMover>();
            var flyer2 = flyer2Go.AddComponent<UnitMover>();
            bool ok = true;
            try
            {
                foreach (var m in new[] { ground, flyer, flyer2 }) onEnable.Invoke(m, null);
                flyer.SetFlying(true);
                flyer2.SetFlying(true);

                groundGo.transform.position = Vector3.zero;
                flyerGo.transform.position = new Vector3(0.1f, 0f, 0f); // 지상 유닛과 겹친 자리
                flyer2Go.transform.position = new Vector3(20f, 0f, 0f); // 두 번째 나는 유닛은 처음엔 멀리
                for (int i = 0; i < 10; i++) { resolve.Invoke(ground, null); resolve.Invoke(flyer, null); }
                ok &= LogAndCheck("나는 유닛과 지상 유닛은 겹쳐도 서로 밀지 않음",
                    groundGo.transform.position == Vector3.zero && Mathf.Abs(flyerGo.transform.position.x - 0.1f) < 0.0001f,
                    $"{groundGo.transform.position.x:F3} / {flyerGo.transform.position.x:F3}");

                flyer2Go.transform.position = new Vector3(0.2f, 0f, 0f); // 나는 유닛끼리 겹친 자리
                for (int i = 0; i < 30; i++) { resolve.Invoke(flyer, null); resolve.Invoke(flyer2, null); }
                float gap = Vector3.Distance(flyerGo.transform.position, flyer2Go.transform.position);
                ok &= LogAndCheck("나는 유닛끼리는 서로 밀어냄", gap > UnitMover.SeparationDistance - 0.05f, gap.ToString("F2"));
                ok &= LogAndCheck("지상 유닛 바로 위는 지상 유닛에게 빈자리가 아님", !UnitMover.IsSpotFree(Vector3.zero, 0.6f, false), "false");
                var farFromFlyers = groundGo.transform.position + new Vector3(0f, 0f, -3f);
                groundGo.transform.position = farFromFlyers;
                ok &= LogAndCheck("지상 유닛 바로 위도 나는 유닛에게는 빈자리 (층이 다름)", UnitMover.IsSpotFree(farFromFlyers, 0.6f, true), "true");
            }
            finally
            {
                foreach (var m in new[] { ground, flyer, flyer2 }) onDisable.Invoke(m, null);
                Object.DestroyImmediate(groundGo);
                Object.DestroyImmediate(flyerGo);
                Object.DestroyImmediate(flyer2Go);
            }
            return ok;
        }

        // 창고: 필드의 같은 유닛을 전부 보관 -> 보유 수는 그대로, 필드에서는 사라짐 -> 꺼내면 다시 필드에 섬 ->
        // 창고 정보창에서 조합하면 창고 재료부터 쓰고 결과는 필드에 나타나는지 검증한다.
        private static bool CheckUnitStorage()
        {
            var puppy = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Puppy.asset");
            var rabbit = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Misc/Rabbit.asset");
            var wolf = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Wolf.asset");
            var tiger = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Feline/WhiteTiger.asset");

            var go = new GameObject("SmokeTest_Storage");
            bool ok = true;
            try
            {
                var game = go.AddComponent<GameManager>();
                game.Configure(3, 3, null, null, null, null);
                int FieldCount(CharacterData d)
                {
                    int n = 0;
                    foreach (var u in go.GetComponentsInChildren<BattleUnit>()) if (u.Source == d) n++;
                    return n;
                }

                for (int i = 0; i < 3; i++) { game.PlaceUnit(i, 0, puppy, out _); game.Inventory.Add(puppy); }
                game.PlaceUnit(0, 1, rabbit, out _); game.Inventory.Add(rabbit);

                ok &= LogAndCheck("히든 등급은 창고에 넣을 수 없음", !UnitStorage.CanStore(tiger) && UnitStorage.CanStore(puppy), "ok");
                int stored = game.StoreAllOnField(puppy);
                ok &= LogAndCheck("필드의 강아지 3마리 전부 창고로", stored == 3 && game.Storage.GetCount(puppy) == 3 && FieldCount(puppy) == 0,
                    $"stored={stored} storage={game.Storage.GetCount(puppy)} field={FieldCount(puppy)}");
                ok &= LogAndCheck("창고에 있어도 보유 수는 그대로", game.Inventory.GetCount(puppy) == 3, game.Inventory.GetCount(puppy).ToString());

                int taken = game.WithdrawFromStorage(puppy, 1);
                ok &= LogAndCheck("1마리 꺼내면 필드에 다시 섬", taken == 1 && game.Storage.GetCount(puppy) == 2 && FieldCount(puppy) == 1,
                    $"storage={game.Storage.GetCount(puppy)} field={FieldCount(puppy)}");

                game.GrantGold(50);
                bool fused = game.TryFuseCharacter(wolf, null, true);
                ok &= LogAndCheck("창고에서 조합: 늑대 성공, 강아지는 창고에서 소모", fused && game.Storage.GetCount(puppy) == 1 && FieldCount(puppy) == 1,
                    $"fused={fused} storage={game.Storage.GetCount(puppy)} field={FieldCount(puppy)}");
                ok &= LogAndCheck("조합 결과 늑대는 필드에 나타남", FieldCount(wolf) == 1, FieldCount(wolf).ToString());

                int back = game.WithdrawFromStorage(puppy, int.MaxValue);
                ok &= LogAndCheck("모두 꺼내기", back == 1 && game.Storage.GetCount(puppy) == 0 && FieldCount(puppy) == 2,
                    $"back={back} field={FieldCount(puppy)}");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
            return ok;
        }

        // 청룡(단일 딜러) 액티브는 사거리 안 적 하나에게만, 주작(범위 딜러) 액티브는 사거리 안 모든 적에게 들어가는지 검증한다.
        private static bool CheckSingleVsAreaActiveSkill()
        {
            var dragon = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Dragon/AzureDragon.asset");
            var bird = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Avian/VermilionBird.asset");
            var processActive = typeof(CombatManager).GetMethod("ProcessActiveSkill", BindingFlags.NonPublic | BindingFlags.Instance);

            var dummy = ScriptableObject.CreateInstance<MonsterData>();
            dummy.monsterName = "스킬 테스트 더미";
            dummy.baseHealth = 1000000f;
            dummy.healthGrowthPerRound = 1f;

            var root = new GameObject("SmokeTest_ActiveTargets");
            bool ok = true;
            try
            {
                int CountHit(CharacterData data)
                {
                    var manager = new GameObject("Manager").AddComponent<CombatManager>();
                    manager.transform.SetParent(root.transform);
                    var unit = new GameObject("Unit").AddComponent<BattleUnit>();
                    unit.transform.SetParent(root.transform);
                    unit.Initialize(data);
                    var enemies = new List<EnemyUnit>();
                    for (int i = 0; i < 3; i++)
                    {
                        var e = new GameObject("Enemy" + i).AddComponent<EnemyUnit>();
                        e.transform.SetParent(root.transform);
                        e.transform.position = new Vector3(0.5f * i, 0f, 1f); // 셋 다 사거리 안
                        e.Initialize(dummy, 1);
                        manager.RegisterEnemyTarget(e);
                        enemies.Add(e);
                    }
                    processActive.Invoke(manager, new object[] { unit });
                    int hit = 0;
                    foreach (var e in enemies) if (e.CurrentHealth < e.MaxHealth) hit++;
                    return hit;
                }

                int dragonHits = CountHit(dragon);
                int birdHits = CountHit(bird);
                ok &= LogAndCheck("청룡 액티브(단일)는 적 하나만 맞힘", dragonHits == 1, dragonHits.ToString());
                ok &= LogAndCheck("주작 액티브(범위)는 사거리 안 적 전부 맞힘", birdHits == 3, birdHits.ToString());
                ok &= LogAndCheck("청룡 액티브 피해 배율이 0이 아님", dragon.activeSkill.activeEffectValue > 0f, dragon.activeSkill.activeEffectValue.ToString());
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(dummy);
            }

            return ok;
        }

        // 디버프 규칙: 방어력 감소는 %로 걸리고, 같은 스킬은 겹치지 않고(더 센 값/더 긴 시간으로 갱신),
        // 다른 스킬끼리는 더해지며(최대 100%), 시간이 지나면 풀린다. 둔화·기절도 같은 규칙을 따른다.
        private static bool CheckDebuffStackingRules()
        {
            var monster = ScriptableObject.CreateInstance<MonsterData>();
            monster.baseHealth = 1000f;
            monster.baseArmor = 100f;
            monster.healthGrowthPerRound = 1f;
            var go = new GameObject("SmokeTest_Debuff");
            bool ok = true;
            try
            {
                var enemy = go.AddComponent<EnemyUnit>();
                enemy.Initialize(monster, 1);

                enemy.ApplyArmorShred("A", 25f, 4f);
                enemy.ApplyArmorShred("A", 25f, 4f);
                ok &= ApproxLog("같은 스킬 방어력 감소 두 번 = 25% (중첩 안 됨)", enemy.ArmorShredPercent, 25f);
                ok &= ApproxLog("방어력 감소는 % 적용 (100 -> 75)", enemy.EffectiveArmor, 75f);

                enemy.ApplyArmorShred("A", 10f, 1f);
                ok &= ApproxLog("같은 스킬이 약하게 다시 걸려도 센 값 유지", enemy.ArmorShredPercent, 25f);

                enemy.ApplyArmorShred("B", 30f, 2f);
                ok &= ApproxLog("다른 스킬 방어력 감소는 더해짐 (25+30)", enemy.ArmorShredPercent, 55f);

                enemy.ApplyArmorShred("C", 40f, 2f);
                enemy.ApplyArmorShred("D", 40f, 2f);
                ok &= ApproxLog("방어력 감소 합계는 100%까지만", enemy.ArmorShredPercent, 100f);
                ok &= LogAndCheck("방어력이 음수가 되지 않음", enemy.EffectiveArmor >= 0f, enemy.EffectiveArmor.ToString());

                enemy.TickDebuffs(2.5f); // B/C/D(2초)는 끝나고 A(4초)만 남는다
                ok &= ApproxLog("짧은 디버프가 끝나면 남은 것만 적용", enemy.ArmorShredPercent, 25f);
                enemy.TickDebuffs(2f);
                ok &= ApproxLog("모든 방어력 감소가 끝나면 원래 방어력", enemy.EffectiveArmor, 100f);

                enemy.ApplySlow("S1", 30f, 2f);
                enemy.ApplySlow("S1", 30f, 2f);
                ok &= ApproxLog("같은 스킬 둔화는 중첩 안 됨 (속도 70%)", enemy.SpeedMultiplier, 0.7f);
                enemy.ApplySlow("S2", 60f, 2f);
                ok &= ApproxLog("다른 스킬 둔화는 더해지되 최대 70%", enemy.SpeedMultiplier, 0.3f);

                enemy.ApplyStun("X", 1f);
                enemy.ApplyStun("Y", 3f);
                enemy.TickDebuffs(1.5f);
                ok &= LogAndCheck("다른 스킬의 기절은 서로 덮어쓰지 않음 (긴 쪽이 남음)", enemy.IsStunned, enemy.IsStunned.ToString());
                enemy.TickDebuffs(2f);
                ok &= LogAndCheck("기절 시간이 지나면 풀림", !enemy.IsStunned, enemy.IsStunned.ToString());
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(monster);
            }
            return ok;
        }

        // 디버프 스킬(트리거·액티브)은 맞은 적 하나가 아니라 사거리 안의 모든 적에게 걸린다.
        private static bool CheckDebuffSkillsAreArea()
        {
            var lion = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Feline/WhiteLion.asset");       // 단일 공격 + 기절 트리거
            var tortoise = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Turtle/BlackTortoise.asset"); // 방어력 감소 액티브
            var processActive = typeof(CombatManager).GetMethod("ProcessActiveSkill", BindingFlags.NonPublic | BindingFlags.Instance);

            var dummy = ScriptableObject.CreateInstance<MonsterData>();
            dummy.baseHealth = 100000000f;
            dummy.baseArmor = 50f;
            dummy.healthGrowthPerRound = 1f;
            var root = new GameObject("SmokeTest_AreaDebuff");
            bool ok = true;
            try
            {
                var manager = new GameObject("Manager").AddComponent<CombatManager>();
                manager.transform.SetParent(root.transform);
                List<EnemyUnit> Spawn()
                {
                    var list = new List<EnemyUnit>();
                    for (int i = 0; i < 3; i++)
                    {
                        var e = new GameObject("Enemy" + i).AddComponent<EnemyUnit>();
                        e.transform.SetParent(root.transform);
                        e.transform.position = new Vector3(0.6f * i, 0f, 1f); // 셋 다 사거리 안
                        e.Initialize(dummy, 1);
                        manager.RegisterEnemyTarget(e);
                        list.Add(e);
                    }
                    return list;
                }

                var lionEnemies = Spawn();
                var lionUnit = new GameObject("Lion").AddComponent<BattleUnit>();
                lionUnit.transform.SetParent(root.transform);
                lionUnit.Initialize(lion);
                bool anyStunned = false;
                for (int i = 0; i < 300 && !anyStunned; i++)
                {
                    manager.ProcessAttack(lionUnit);
                    foreach (var e in lionEnemies) anyStunned |= e.IsStunned;
                }
                int stunned = 0;
                foreach (var e in lionEnemies) if (e.IsStunned) stunned++;
                ok &= LogAndCheck("백사자 기절 트리거가 발동하면 사거리 안 적 셋 모두 기절", anyStunned && stunned == 3, stunned.ToString());
                foreach (var e in lionEnemies) manager.UnregisterEnemyTarget(e);

                var tortoiseEnemies = Spawn();
                var tortoiseUnit = new GameObject("Tortoise").AddComponent<BattleUnit>();
                tortoiseUnit.transform.SetParent(root.transform);
                tortoiseUnit.Initialize(tortoise);
                processActive.Invoke(manager, new object[] { tortoiseUnit });
                int shredded = 0;
                foreach (var e in tortoiseEnemies) if (Mathf.Abs(e.ArmorShredPercent - tortoise.activeSkill.activeEffectValue) < 0.01f) shredded++;
                ok &= LogAndCheck("현무 액티브 방어력 감소가 사거리 안 적 셋 모두에게 %로 걸림", shredded == 3, shredded.ToString());
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(dummy);
            }
            return ok;
        }

        // 유니크 유닛은 모두 이름 있는 패시브(발동) 스킬을 갖고, 몬스터 방어력은 라운드·레이드 단계에 따라 오른다.
        private static bool CheckUniquePassivesAndMonsterArmor()
        {
            bool ok = true;
            int uniques = 0, withPassive = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:CharacterData", new[] { "Assets/Data/Characters" }))
            {
                var data = AssetDatabase.LoadAssetAtPath<CharacterData>(AssetDatabase.GUIDToAssetPath(guid));
                if (data == null || data.rarity != Rarity.Unique) continue;
                uniques++;
                var p = data.passiveSkill;
                if (p != null && !string.IsNullOrEmpty(p.skillName) && p.skillType == SkillType.Trigger && p.triggerChancePercent > 0f)
                    withPassive++;
                else
                    Debug.LogError($"[SmokeTest] 유니크 {data.characterName}에 패시브 스킬이 없음");
            }
            ok &= LogAndCheck("유니크 유닛 전원이 패시브 스킬 보유", uniques > 0 && withPassive == uniques, $"{withPassive}/{uniques}");

            var line = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Data/Monsters/LineMonster_Basic.asset");
            var raidBoss = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Data/Monsters/RaidBoss_AncientColossus.asset");
            var easy = AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/Data/Wave/EasyWaveConfig.asset");
            var go = new GameObject("SmokeTest_Armor");
            try
            {
                var enemy = go.AddComponent<EnemyUnit>();
                enemy.Initialize(line, 1);
                float armor1 = enemy.BaseArmor;
                enemy.Initialize(line, 40);
                float armor40 = enemy.BaseArmor;
                ok &= LogAndCheck("라인 몬스터 방어력이 라운드에 따라 오름", armor40 > armor1 && armor1 > 0f, $"{armor1} -> {armor40}");

                enemy.Initialize(raidBoss, 1, easy.GetRaidHealthMultiplier(3), easy.GetRaidArmorBonus(3));
                ok &= ApproxLog("레이드 3단계 방어력 = 기본 + 단계당 x 2", enemy.BaseArmor, raidBoss.baseArmor + easy.raidBossArmorPerLevel * 2f);
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
            return ok;
        }

        // 걷기 클립이 있는 지상 유닛은 모두 이동 중 재생 속도가 "이동 속도 / (보폭 속도 x 모델 크기)"가 되어
        // 발이 미끄러지지 않는다 (보폭 속도는 MRD/Sync Walk Animations To Move Speed 도구가 잰 값).
        private static bool CheckWalkAnimationMatchesMoveSpeed()
        {
            bool ok = true;
            int checkedUnits = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:CharacterData", new[] { "Assets/Data/Characters" }))
            {
                var data = AssetDatabase.LoadAssetAtPath<CharacterData>(AssetDatabase.GUIDToAssetPath(guid));
                if (data == null || data.visualPrefab == null || data.isFlying || data.proceduralBirdFlight) continue;
                if (data.visualPrefab.GetComponentInChildren<Animator>(true) == null) continue;

                float size = data.rarity == Rarity.Hidden ? GameBootstrap.DefaultHiddenUnitVisualSize : GameBootstrap.DefaultUnitVisualSize;
                var unitGo = new GameObject("SmokeTest_Walk");
                try
                {
                    UnitVisual.AttachVisual(unitGo.transform, data.visualPrefab, Color.white, size);
                    var mover = unitGo.AddComponent<UnitMover>();
                    mover.SetMoveSpeed(5f);
                    var animator = unitGo.GetComponentInChildren<Animator>();
                    var sync = unitGo.AddComponent<UnitAnimatorSync>();
                    sync.Initialize(animator, mover, data.walkGroundSpeed);
                    float expected = data.walkGroundSpeed > 0f ? 5f / (data.walkGroundSpeed * size) : -1f;
                    float actual = sync.GetPlaybackSpeed(true);
                    bool pass = data.walkGroundSpeed > 0f && Mathf.Abs(actual - expected) < 0.01f && Mathf.Approximately(sync.GetPlaybackSpeed(false), 1f);
                    if (!pass) Debug.LogError($"[SmokeTest] {data.characterName} 걷기 재생 속도 동기화 안 됨 (보폭 {data.walkGroundSpeed}, 재생 {actual})");
                    ok &= pass;
                    checkedUnits++;
                }
                finally
                {
                    Object.DestroyImmediate(unitGo);
                }
            }
            ok &= LogAndCheck("걷는 지상 유닛 전부 걷기 재생 속도가 이동 속도에 맞춰짐 (멈추면 1배속)", ok && checkedUnits >= 20, checkedUnits + "종");
            return ok;
        }

        // 조합 실패 시 모자란 재료/재화를 "웨어울프 1, 보석 100"처럼 알려준다 (구미호 = 웨어울프 + 다이어울프 + 백택 + 보석 100).
        private static bool CheckFusionShortageMessage()
        {
            var database = AssetDatabase.LoadAssetAtPath<CharacterDatabase>("Assets/Data/CharacterDatabase.asset");
            var fox = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/NineTailedFox.asset");
            var werewolf = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Werewolf.asset");
            var direWolf = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/DireWolf.asset");
            var baektaek = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Misc/Baektaek.asset");
            var go = new GameObject("SmokeTest_FusionShortage");
            bool ok = true;
            try
            {
                var game = go.AddComponent<GameManager>();
                game.Configure(3, 3, null, null, null, null);
                game.SetCharacterDatabase(database);

                string all = game.DescribeFusionShortage(fox);
                ok &= LogAndCheck("재료가 하나도 없으면 재료 셋과 보석이 모두 부족으로 나옴",
                    all.Contains($"{werewolf.characterName} 1") && all.Contains($"{direWolf.characterName} 1") &&
                    all.Contains($"{baektaek.characterName} 1") && all.Contains($"보석 {fox.fusionRecipe.gemCost}"), all);

                game.Inventory.Add(werewolf, 1);
                game.Inventory.Add(direWolf, 1);
                game.GrantGems(fox.fusionRecipe.gemCost - 30);
                string some = game.DescribeFusionShortage(fox);
                ok &= LogAndCheck("가진 재료는 빠지고 모자란 것만 나옴",
                    !some.Contains(werewolf.characterName) && some.Contains($"{baektaek.characterName} 1") && some.Contains("보석 30"), some);

                game.Inventory.Add(baektaek, 1);
                game.GrantGems(30);
                ok &= LogAndCheck("모두 충분하면 부족 문구가 비어 있음", game.DescribeFusionShortage(fox) == "", "'" + game.DescribeFusionShortage(fox) + "'");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
            return ok;
        }

        // 평타 동작: 공격이 실제로 들어갈 때만 OnAttackPerformed가 나가고(대상 위치 포함), UnitAttackMotion은 대상 쪽으로 돌아서
        // 몸을 덮쳤다가 끝나면 원래 자세로 정확히 돌아온다. 이동을 시작하면 바로 끊긴다. 모든 유닛이 동작 종류를 하나씩 갖는다.
        private static bool CheckAttackMotion()
        {
            var wolf = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Wolf.asset");
            var dummy = ScriptableObject.CreateInstance<MonsterData>();
            dummy.baseHealth = 100000000f;
            dummy.healthGrowthPerRound = 1f;
            var root = new GameObject("SmokeTest_AttackMotion");
            bool ok = true;
            try
            {
                var manager = new GameObject("Manager").AddComponent<CombatManager>();
                manager.transform.SetParent(root.transform);
                var calls = new List<Vector3>();
                manager.OnAttackPerformed += (unit, pos) => calls.Add(pos);

                var attacker = new GameObject("Wolf").AddComponent<BattleUnit>();
                attacker.transform.SetParent(root.transform);
                attacker.Initialize(wolf);
                manager.ProcessAttack(attacker);
                ok &= LogAndCheck("대상이 없으면 공격 동작 이벤트 없음", calls.Count == 0, calls.Count.ToString());

                var enemy = new GameObject("Enemy").AddComponent<EnemyUnit>();
                enemy.transform.SetParent(root.transform);
                enemy.transform.position = new Vector3(1f, 0f, 0f); // 오른쪽 옆
                enemy.Initialize(dummy, 1);
                manager.RegisterEnemyTarget(enemy);
                manager.ProcessAttack(attacker);
                ok &= LogAndCheck("평타가 들어가면 대상 위치와 함께 공격 동작 이벤트 1회", calls.Count == 1 && (calls[0] - enemy.Position).sqrMagnitude < 1e-6f,
                    calls.Count.ToString());

                // 실제 모델로 동작 확인
                UnitVisual.AttachVisual(attacker.transform, wolf.visualPrefab, Color.blue, 2.4f);
                var visual = attacker.transform.Find("Visual");
                foreach (var animator in visual.GetComponentsInChildren<Animator>()) animator.enabled = false;
                var head = System.Array.Find(visual.GetComponentsInChildren<Transform>(), t => t.name == "Head");
                var restPos = visual.localPosition;
                var restRot = visual.localRotation;
                var headRest = head != null ? head.localRotation : Quaternion.identity;
                var motion = attacker.gameObject.AddComponent<UnitAttackMotion>();
                motion.Initialize(visual, null, wolf.attackStyle);
                ok &= LogAndCheck("늑대 공격 동작은 물기", motion.Style == AttackStyle.Bite, motion.Style.ToString());

                motion.Play(enemy.Position, 1f);
                motion.Tick(0.2f);
                ok &= LogAndCheck("공격 중 대상 쪽(오른쪽)으로 돌아섬", Vector3.Dot(attacker.transform.forward, Vector3.right) > 0.95f, attacker.transform.forward.ToString());
                bool moved = (visual.localPosition - restPos).sqrMagnitude > 1e-4f || Quaternion.Angle(visual.localRotation, restRot) > 1f;
                ok &= LogAndCheck("공격 중 몸통이 움직임", motion.IsPlaying && moved, $"{visual.localPosition} / {visual.localRotation.eulerAngles}");
                if (head != null)
                    ok &= LogAndCheck("공격 중 고개가 움직임", Quaternion.Angle(head.localRotation, headRest) > 3f, Quaternion.Angle(head.localRotation, headRest).ToString("0.0"));
                for (int i = 0; i < 20; i++) motion.Tick(0.05f);
                ok &= LogAndCheck("동작이 끝나면 원래 자세로 정확히 돌아옴", !motion.IsPlaying && (visual.localPosition - restPos).sqrMagnitude < 1e-8f &&
                    Quaternion.Angle(visual.localRotation, restRot) < 0.01f && (head == null || Quaternion.Angle(head.localRotation, headRest) < 0.01f),
                    $"{visual.localPosition} / 머리 {(head != null ? Quaternion.Angle(head.localRotation, headRest) : 0f):0.000}");

                // 이동 명령을 받으면 바로 끊는다.
                var moverGo = new GameObject("Mover");
                moverGo.transform.SetParent(root.transform);
                var mover = moverGo.AddComponent<UnitMover>();
                var moverMotion = moverGo.AddComponent<UnitAttackMotion>();
                var moverVisual = new GameObject("Visual").transform;
                moverVisual.SetParent(moverGo.transform, false);
                moverMotion.Initialize(moverVisual, mover, AttackStyle.Bite);
                moverMotion.Play(new Vector3(0f, 0f, 5f), 1f);
                moverMotion.Tick(0.1f);
                mover.MoveTo(new Vector3(10f, 0f, 0f));
                moverMotion.Tick(0.05f);
                ok &= LogAndCheck("이동을 시작하면 공격 동작이 끊기고 자세가 돌아옴", !moverMotion.IsPlaying && moverVisual.localPosition.sqrMagnitude < 1e-8f,
                    moverMotion.IsPlaying.ToString());

                // 전 유닛: 모델이 있으면 동작 종류가 정해지고, 지정한 종류가 모델과 맞는다 (뱀 동작인데 척추가 없거나 하는 일 없음).
                var database = AssetDatabase.LoadAssetAtPath<CharacterDatabase>("Assets/Data/CharacterDatabase.asset");
                int checkedCount = 0;
                var bad = new List<string>();
                foreach (var data in database.allCharacters)
                {
                    if (data == null || data.visualPrefab == null) continue;
                    var unitGo = new GameObject("Unit_" + data.name);
                    unitGo.transform.SetParent(root.transform);
                    UnitVisual.AttachVisual(unitGo.transform, data.visualPrefab, Color.blue, 2.4f);
                    var m = unitGo.AddComponent<UnitAttackMotion>();
                    m.Initialize(unitGo.transform.Find("Visual"), null, data.attackStyle);
                    if (m.Style == AttackStyle.Auto || (data.attackStyle != AttackStyle.Auto && m.Style != data.attackStyle)) bad.Add(data.name + ":" + m.Style);
                    checkedCount++;
                }
                ok &= LogAndCheck("전 유닛 공격 동작 종류 결정", bad.Count == 0 && checkedCount > 40, $"{checkedCount}종, 문제 {string.Join(",", bad)}");
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(dummy);
            }
            return ok;
        }

        // 히든 4신수 평타: 백호·현무는 고개만 살짝 내밀어 물고, 청룡은 고개를 살짝 들고, 주작은 날개로 홰치며 그 순간 파동을 알린다.
        // 그리고 숨쉬기 연출(CreatureIdleMotion)과 겹쳐도, 공격이 중간에 끊겨도 자세가 쌓이거나 굳지 않아야 한다.
        private static bool CheckHiddenAttackMotions()
        {
            var tiger = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Feline/WhiteTiger.asset");
            var tortoise = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Turtle/BlackTortoise.asset");
            var dragon = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Dragon/AzureDragon.asset");
            var bird = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Avian/VermilionBird.asset");
            var root = new GameObject("SmokeTest_HiddenAttack");
            bool ok = true;
            try
            {
                UnitAttackMotion Build(CharacterData data, string name, out Transform visual)
                {
                    var go = new GameObject(name);
                    go.transform.SetParent(root.transform);
                    UnitVisual.AttachVisual(go.transform, data.visualPrefab, Color.blue, 3.6f);
                    visual = go.transform.Find("Visual");
                    foreach (var animator in visual.GetComponentsInChildren<Animator>()) animator.enabled = false;
                    var m = go.AddComponent<UnitAttackMotion>();
                    m.Initialize(visual, null, data.attackStyle);
                    return m;
                }

                var tigerMotion = Build(tiger, "Tiger", out var tigerVisual);
                var tortoiseMotion = Build(tortoise, "Tortoise", out _);
                var dragonMotion = Build(dragon, "Dragon", out _);
                var birdMotion = Build(bird, "Bird", out _);
                ok &= LogAndCheck("백호·현무 평타는 고개만 내밀어 물기, 청룡은 고개 들기, 주작은 날개 홰치기",
                    tigerMotion.Style == AttackStyle.Nip && tortoiseMotion.Style == AttackStyle.Nip &&
                    dragonMotion.Style == AttackStyle.HeadLift && birdMotion.Style == AttackStyle.WingBeat,
                    $"{tigerMotion.Style}/{tortoiseMotion.Style}/{dragonMotion.Style}/{birdMotion.Style}");

                // 백호 물기는 몸통을 크게 움직이지 않는다 (가장 많이 움직일 때도 몸길이의 8% 이내, 기울기 4도 이내).
                var restPos = tigerVisual.localPosition;
                var restRot = tigerVisual.localRotation;
                tigerMotion.Play(tigerMotion.transform.position + Vector3.forward * 3f, 1f);
                float maxMove = 0f, maxTilt = 0f;
                var bounds = tigerVisual.GetComponentInChildren<Renderer>().bounds;
                float length = Mathf.Max(bounds.size.x, bounds.size.z);
                for (int i = 0; i < 30; i++)
                {
                    tigerMotion.Tick(0.02f);
                    maxMove = Mathf.Max(maxMove, (tigerVisual.localPosition - restPos).magnitude / length);
                    maxTilt = Mathf.Max(maxTilt, Quaternion.Angle(tigerVisual.localRotation, restRot));
                }
                ok &= LogAndCheck("백호 물기는 몸통을 거의 움직이지 않음", maxMove < 0.08f && maxTilt < 4f, $"이동 {maxMove:0.000} 기울기 {maxTilt:0.0}");

                // 주작: 타격 순간 한 번만 OnStrike (날갯짓 파동)
                int strikes = 0;
                birdMotion.OnStrike += m => strikes++;
                birdMotion.Play(birdMotion.transform.position + Vector3.forward * 3f, 1f);
                for (int i = 0; i < 40; i++) birdMotion.Tick(0.02f);
                ok &= LogAndCheck("주작 날갯짓 한 번에 파동 신호 한 번", strikes == 1 && !birdMotion.IsPlaying, strikes.ToString());

                // 숨쉬기 연출과 겹친 채 공격이 중간에 끊겨도, 끝나고 나면 숨쉬기만 한 유닛과 같은 자세여야 한다.
                var update = typeof(UnitAttackMotion).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
                var idleLate = typeof(CreatureIdleMotion).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance);
                var idleTime = typeof(CreatureIdleMotion).GetField("_time", BindingFlags.NonPublic | BindingFlags.Instance);
                var idleWeight = typeof(CreatureIdleMotion).GetField("_weight", BindingFlags.NonPublic | BindingFlags.Instance);

                var aGo = new GameObject("IdleOnly"); aGo.transform.SetParent(root.transform);
                UnitVisual.AttachVisual(aGo.transform, tiger.visualPrefab, Color.blue, 3.6f);
                var aVisual = aGo.transform.Find("Visual");
                foreach (var animator in aVisual.GetComponentsInChildren<Animator>()) animator.enabled = false;
                var aIdle = aGo.AddComponent<CreatureIdleMotion>();
                aIdle.Initialize(null, aVisual);

                var bGo = new GameObject("IdleAndAttack"); bGo.transform.SetParent(root.transform);
                UnitVisual.AttachVisual(bGo.transform, tiger.visualPrefab, Color.blue, 3.6f);
                var bVisual = bGo.transform.Find("Visual");
                foreach (var animator in bVisual.GetComponentsInChildren<Animator>()) animator.enabled = false;
                var bIdle = bGo.AddComponent<CreatureIdleMotion>();
                bIdle.Initialize(null, bVisual);
                var bMotion = bGo.AddComponent<UnitAttackMotion>();
                bMotion.Initialize(bVisual, null, AttackStyle.Bite); // 크게 움직이는 동작으로 시험

                foreach (var idle in new[] { aIdle, bIdle })
                {
                    idleTime.SetValue(idle, 1.3f);
                    idleWeight.SetValue(idle, 1f);
                }
                var aHead = System.Array.Find(aVisual.GetComponentsInChildren<Transform>(), t => t.name == "Head");
                var bHead = System.Array.Find(bVisual.GetComponentsInChildren<Transform>(), t => t.name == "Head");

                // Time.deltaTime이 에디터에서 일정하지 않으므로 두 유닛을 같은 프레임 안에서 같이 돌린다.
                for (int frame = 0; frame < 80; frame++)
                {
                    if (frame == 2 || frame == 16 || frame == 30) bMotion.Play(bGo.transform.position + Vector3.forward * 3f, 1f); // 타격 전에 다시 눌러 끊기
                    update.Invoke(bMotion, null);
                    idleLate.Invoke(aIdle, null);
                    idleLate.Invoke(bIdle, null);
                    bMotion.Tick(0.02f);
                }
                update.Invoke(bMotion, null);
                idleLate.Invoke(aIdle, null);
                idleLate.Invoke(bIdle, null);
                float headDiff = aHead != null && bHead != null ? Quaternion.Angle(aHead.localRotation, bHead.localRotation) : 0f;
                float bodyDiff = (aVisual.localPosition - bVisual.localPosition).magnitude + Quaternion.Angle(aVisual.localRotation, bVisual.localRotation);
                ok &= LogAndCheck("숨쉬기와 겹쳐 공격이 끊겨도 끝나면 자세가 쌓이지 않음", !bMotion.IsPlaying && headDiff < 0.5f && bodyDiff < 0.01f,
                    $"머리 차이 {headDiff:0.00}도, 몸통 차이 {bodyDiff:0.0000}");
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
            return ok;
        }

        // 액티브 스킬 시전 동작: 주작은 날아올라 내려치고, 청룡은 고개를 치켜들어 포효하고, 백호는 일어섰다 덮치고, 현무는 땅을 구른다.
        // 시전 중엔 평타 동작이 끼어들지 않고, 끝나면 자세가 정확히 돌아온다. 이펙트는 내려치는 순간(시작 후 SkillStrikeDelay초)에 맞춘다.
        private static bool CheckSkillCastMotions()
        {
            var expected = new (string path, SkillMotion motion)[]
            {
                ("Assets/Data/Characters/Avian/VermilionBird.asset", SkillMotion.PhoenixRise),
                ("Assets/Data/Characters/Dragon/AzureDragon.asset", SkillMotion.DragonRoar),
                ("Assets/Data/Characters/Feline/WhiteTiger.asset", SkillMotion.RoarPounce),
                ("Assets/Data/Characters/Turtle/BlackTortoise.asset", SkillMotion.ShellStomp),
            };
            var root = new GameObject("SmokeTest_SkillCast");
            bool ok = true;
            try
            {
                foreach (var (path, motionType) in expected)
                {
                    var data = AssetDatabase.LoadAssetAtPath<CharacterData>(path);
                    var go = new GameObject(data.name);
                    go.transform.SetParent(root.transform);
                    UnitVisual.AttachVisual(go.transform, data.visualPrefab, Color.blue, 3.6f);
                    var visual = go.transform.Find("Visual");
                    foreach (var animator in visual.GetComponentsInChildren<Animator>()) animator.enabled = false;
                    var motion = go.AddComponent<UnitAttackMotion>();
                    motion.Initialize(visual, null, data.attackStyle, data.skillMotion);
                    ok &= LogAndCheck($"{data.characterName} 스킬 시전 동작 종류", motion.SkillMotion == motionType, motion.SkillMotion.ToString());

                    var restPos = visual.localPosition;
                    var restRot = visual.localRotation;
                    var bones = visual.GetComponentsInChildren<Transform>();
                    var restBones = System.Array.ConvertAll(bones, t => t.localRotation);
                    motion.PlaySkill(go.transform.position + Vector3.forward * 3f);
                    motion.Tick(0.3f);
                    float maxBone = 0f;
                    for (int i = 0; i < bones.Length; i++) maxBone = Mathf.Max(maxBone, Quaternion.Angle(bones[i].localRotation, restBones[i]));
                    bool moved = (visual.localPosition - restPos).sqrMagnitude > 1e-4f || Quaternion.Angle(visual.localRotation, restRot) > 1f || maxBone > 5f;
                    motion.Play(go.transform.position + Vector3.forward * 3f, 1f); // 평타가 끼어들어도 무시돼야 한다
                    ok &= LogAndCheck($"{data.characterName} 시전 중 크게 움직이고 평타가 끼어들지 않음",
                        moved && motion.IsCastingSkill && motion.Progress > 0.3f, $"뼈 최대 {maxBone:0.0}도, 진행 {motion.Progress:0.00}");

                    for (int i = 0; i < 40; i++) motion.Tick(0.025f);
                    float worstBone = 0f;
                    for (int i = 0; i < bones.Length; i++) worstBone = Mathf.Max(worstBone, Quaternion.Angle(bones[i].localRotation, restBones[i]));
                    ok &= LogAndCheck($"{data.characterName} 시전이 끝나면 자세가 정확히 돌아옴",
                        !motion.IsPlaying && (visual.localPosition - restPos).sqrMagnitude < 1e-8f && Quaternion.Angle(visual.localRotation, restRot) < 0.01f && worstBone < 0.01f,
                        $"뼈 차이 {worstBone:0.000}도");
                    ok &= LogAndCheck($"{data.characterName} 이펙트는 시전 시작 후 내려치는 순간에 맞춤",
                        motion.SkillStrikeDelay > 0.1f && motion.SkillStrikeDelay < UnitAttackMotion.SkillDuration, motion.SkillStrikeDelay.ToString("0.000"));
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
            return ok;
        }

        // 액티브 스킬은 쿨타임이 돌아도 사거리 안에 몬스터가 있을 때만 쓴다 (없으면 찬 채로 기다렸다가 들어오면 바로 쓴다).
        private static bool CheckActiveSkillWaitsForMonsters()
        {
            var tiger = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Feline/WhiteTiger.asset");
            var dummy = ScriptableObject.CreateInstance<MonsterData>();
            dummy.baseHealth = 100000000f;
            dummy.healthGrowthPerRound = 1f;
            var root = new GameObject("SmokeTest_ActiveWait");
            bool ok = true;
            try
            {
                var manager = new GameObject("Manager").AddComponent<CombatManager>();
                manager.transform.SetParent(root.transform);
                var unit = new GameObject("Tiger").AddComponent<BattleUnit>();
                unit.transform.SetParent(root.transform);
                unit.Initialize(tiger);
                manager.RegisterAlly(unit);
                int casts = 0;
                unit.OnActiveSkillCast += u => casts++;
                var update = typeof(BattleUnit).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);

                for (int i = 0; i < 5; i++) update.Invoke(unit, null);
                ok &= LogAndCheck("주위에 몬스터가 없으면 액티브 스킬을 쓰지 않음", casts == 0, casts.ToString());

                var far = new GameObject("Far").AddComponent<EnemyUnit>();
                far.transform.SetParent(root.transform);
                far.transform.position = new Vector3(tiger.stats.attackRange + 5f, 0f, 0f);
                far.Initialize(dummy, 1);
                manager.RegisterEnemyTarget(far);
                for (int i = 0; i < 5; i++) update.Invoke(unit, null);
                ok &= LogAndCheck("몬스터가 사거리 밖이면 액티브 스킬을 쓰지 않음", casts == 0, casts.ToString());

                var near = new GameObject("Near").AddComponent<EnemyUnit>();
                near.transform.SetParent(root.transform);
                near.transform.position = new Vector3(1f, 0f, 0f);
                near.Initialize(dummy, 1);
                manager.RegisterEnemyTarget(near);
                update.Invoke(unit, null);
                ok &= LogAndCheck("몬스터가 사거리에 들어오면 기다리던 액티브 스킬을 바로 씀", casts == 1, casts.ToString());
                update.Invoke(unit, null);
                ok &= LogAndCheck("쓴 뒤엔 다시 쿨타임을 기다림", casts == 1, casts.ToString());
                manager.UnregisterAlly(unit);
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(dummy);
            }
            return ok;
        }

        // 4신수 전용 액티브 이펙트: 주작 화염 폭풍, 청룡 거대 번개, 백호 얼음 영역(가시 포함), 현무 땅 갈라짐(바위 포함)이 생기고, 시간이 지나면 모두 사라진다.
        private static bool CheckSignatureSkillEffects()
        {
            var cases = new (string path, SkillVisual visual)[]
            {
                ("Assets/Data/Characters/Avian/VermilionBird.asset", SkillVisual.Firestorm),
                ("Assets/Data/Characters/Dragon/AzureDragon.asset", SkillVisual.ThunderStrike),
                ("Assets/Data/Characters/Feline/WhiteTiger.asset", SkillVisual.IceField),
                ("Assets/Data/Characters/Turtle/BlackTortoise.asset", SkillVisual.EarthCrack),
            };
            var dummy = ScriptableObject.CreateInstance<MonsterData>();
            dummy.baseHealth = 100000000f;
            dummy.healthGrowthPerRound = 1f;
            var root = new GameObject("SmokeTest_SignatureFx");
            bool ok = true;
            try
            {
                var manager = new GameObject("Manager").AddComponent<CombatManager>();
                manager.transform.SetParent(root.transform);
                var fxGo = new GameObject("Fx");
                fxGo.transform.SetParent(root.transform);
                var fx = fxGo.AddComponent<SkillEffects>();
                fx.Initialize(manager);
                var enemy = new GameObject("Enemy").AddComponent<EnemyUnit>();
                enemy.transform.SetParent(root.transform);
                enemy.transform.position = new Vector3(1f, 0f, 1f);
                enemy.Initialize(dummy, 1);
                manager.RegisterEnemyTarget(enemy);
                var processActive = typeof(CombatManager).GetMethod("ProcessActiveSkill", BindingFlags.NonPublic | BindingFlags.Instance);

                foreach (var (path, visual) in cases)
                {
                    var data = AssetDatabase.LoadAssetAtPath<CharacterData>(path);
                    var unit = new GameObject(data.name).AddComponent<BattleUnit>();
                    unit.transform.SetParent(root.transform);
                    unit.Initialize(data);
                    processActive.Invoke(manager, new object[] { unit });
                    var pieces = fxGo.GetComponentsInChildren<FxPiece>();
                    int bolts = fxGo.GetComponentsInChildren<LineRenderer>().Length;
                    int meshes = 0;
                    foreach (var mf in fxGo.GetComponentsInChildren<MeshFilter>()) if (mf.sharedMesh == ProceduralFx.Spike) meshes++;
                    int rocks = 0;
                    foreach (var piece in pieces) if (piece.name == "FxRock" || piece.name == "FxRockSlab") rocks++;
                    int emitters = fxGo.GetComponentsInChildren<ParticleSystem>().Length;
                    bool shaped = visual == SkillVisual.ThunderStrike ? bolts >= 9
                        : visual == SkillVisual.IceField ? meshes >= 18
                        : visual == SkillVisual.EarthCrack ? rocks >= 20
                        : emitters >= 2 && pieces.Length >= 8;
                    ok &= LogAndCheck($"{data.characterName} 액티브 이펙트 = {visual}",
                        data.activeSkill.activeVisual == visual && shaped,
                        $"조각 {pieces.Length}, 번개 {bolts}, 얼음 가시 {meshes}, 바위 {rocks}, 파티클 {emitters}");
                    for (int i = 0; i < 120; i++)
                        foreach (var piece in fxGo.GetComponentsInChildren<FxPiece>()) piece.Tick(0.05f);
                    ok &= LogAndCheck($"{data.characterName} 액티브 이펙트가 6초 안에 모두 사라짐", fxGo.GetComponentsInChildren<FxPiece>().Length == 0,
                        fxGo.GetComponentsInChildren<FxPiece>().Length.ToString());
                    for (int c = fxGo.transform.childCount - 1; c >= 0; c--) Object.DestroyImmediate(fxGo.transform.GetChild(c).gameObject);
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(dummy);
            }
            return ok;
        }

        // 사운드: 배경음이 들어 있고, 4신수 액티브는 각자 전용 소리, 발동형 기절/방어력 감소는 공통 소리, 소환하면 소환음이 난다.
        private static bool CheckGameAudio()
        {
            var library = AssetDatabase.LoadAssetAtPath<AudioLibrary>("Assets/Data/Audio/AudioLibrary.asset");
            bool ok = LogAndCheck("오디오 라이브러리와 전투 배경음 연결", library != null && library.battleBgm != null && library.battleBgm.length > 60f,
                library != null && library.battleBgm != null ? library.battleBgm.length.ToString("0") + "초" : "없음");
            if (library == null) return ok;

            var root = new GameObject("SmokeTest_Audio");
            try
            {
                var audio = root.AddComponent<GameAudio>();
                audio.Initialize(library, null, null, null, () => true); // 레이드 음악이 없으면 레이드 쪽을 봐도 전투 음악 유지
                ok &= LogAndCheck("레이드 음악이 없으면 전투 음악을 계속 틀어 둠", audio.AudibleBgm == library.battleBgm, audio.AudibleBgm != null ? audio.AudibleBgm.name : "없음");

                var expected = new (string path, AudioClip clip)[]
                {
                    ("Assets/Data/Characters/Avian/VermilionBird.asset", library.fireStorm),
                    ("Assets/Data/Characters/Dragon/AzureDragon.asset", library.thunderStrike),
                    ("Assets/Data/Characters/Feline/WhiteTiger.asset", library.iceField),
                    ("Assets/Data/Characters/Turtle/BlackTortoise.asset", library.earthCrack),
                };
                foreach (var (path, clip) in expected)
                {
                    var data = AssetDatabase.LoadAssetAtPath<CharacterData>(path);
                    var e = new SkillEffectEvent { Skill = data.activeSkill, Type = data.activeSkill.activeEffectType, IsActive = true };
                    var chosen = audio.ClipFor(e).clip;
                    ok &= LogAndCheck($"{data.characterName} 액티브 스킬음", chosen != null && chosen == clip, chosen != null ? chosen.name : "없음");
                }
                ok &= LogAndCheck("액티브 스킬음은 쿨타임(3초) 안에 끝나도록 끊음", GameAudio.ActiveSfxMaxSeconds <= 3f, GameAudio.ActiveSfxMaxSeconds.ToString());

                var lion = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Feline/WhiteLion.asset");
                var werewolf = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Werewolf.asset");
                var stun = audio.ClipFor(new SkillEffectEvent { Skill = lion.passiveSkill, Type = TriggerEffectType.Stun, IsActive = false });
                var shred = audio.ClipFor(new SkillEffectEvent { Skill = werewolf.passiveSkill, Type = TriggerEffectType.ArmorShred, IsActive = false });
                ok &= LogAndCheck("발동형 기절/방어력 감소는 공통 소리를 작게",
                    stun.clip == library.stunHit && shred.clip == library.armorBreak && stun.volume < 1f && shred.volume < 1f,
                    $"{(stun.clip != null ? stun.clip.name : "없음")} {stun.volume:0.00} / {(shred.clip != null ? shred.clip.name : "없음")} {shred.volume:0.00}");

                ok &= LogAndCheck("배경음 기본 음량을 낮춤 (20% 이하)", library.bgmVolume <= 0.2f, library.bgmVolume.ToString("0.00"));

                // 설정창: 열면 게임이 멈추고, 음량 막대를 움직이면 바로 적용되고, 닫으면 원래 속도로 돌아간다. 조합서는 Tab.
                float savedBgm = audio.BgmVolume, savedSfx = audio.SfxVolume, savedScale = Time.timeScale;
                bool hadBgmPref = PlayerPrefs.HasKey("MRD.BgmVolume"), hadSfxPref = PlayerPrefs.HasKey("MRD.SfxVolume");
                var book = root.AddComponent<FusionBookUI>();
                var bookKey = (KeyCode)typeof(FusionBookUI).GetField("toggleKey", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(book);
                ok &= LogAndCheck("조합서 여닫기 키는 Tab", bookKey == KeyCode.Tab, bookKey.ToString());
                var settings = root.AddComponent<SettingsUI>();
                settings.Initialize(audio, null);
                try
                {
                    Time.timeScale = 1f;
                    settings.Open();
                    ok &= LogAndCheck("설정창을 열면 게임이 멈춤", settings.IsOpen && Time.timeScale == 0f, Time.timeScale.ToString());
                    var sliders = Object.FindObjectsByType<UnityEngine.UI.Slider>(FindObjectsSortMode.None);
                    var bgmSlider = System.Array.Find(sliders, x => x.name == "배경음Slider");
                    var sfxSlider = System.Array.Find(sliders, x => x.name == "효과음Slider");
                    bgmSlider.value = 0.05f;
                    sfxSlider.value = 0.5f;
                    ok &= LogAndCheck("설정창 음량 막대가 바로 적용됨", Mathf.Approximately(audio.BgmVolume, 0.05f) && Mathf.Approximately(audio.SfxVolume, 0.5f),
                        $"{audio.BgmVolume:0.00} / {audio.SfxVolume:0.00}");
                    settings.Close();
                    ok &= LogAndCheck("설정창을 닫으면 게임이 다시 흐름", !settings.IsOpen && Time.timeScale == 1f, Time.timeScale.ToString());
                }
                finally
                {
                    audio.BgmVolume = savedBgm; // 테스트가 저장된 사용자 음량을 바꾸지 않게 되돌린다
                    audio.SfxVolume = savedSfx;
                    if (!hadBgmPref) PlayerPrefs.DeleteKey("MRD.BgmVolume");
                    if (!hadSfxPref) PlayerPrefs.DeleteKey("MRD.SfxVolume");
                    Time.timeScale = savedScale;
                    foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                        if (c.name == "Settings_Canvas" || c.name == "FusionBook_Canvas") Object.DestroyImmediate(c.gameObject);
                }
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
            return ok;
        }

        // 스킬 이펙트: 스킬이 실제로 발동할 때만 OnSkillEffect가 나가고, SkillEffects가 이펙트 조각을 만들어 시간이 지나면 지운다.
        // 적에게 걸린 디버프는 EnemyStatusFx가 지속 시간 동안 보여주고 풀리면 끈다.
        private static bool CheckSkillEffects()
        {
            var dragon = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Dragon/AzureDragon.asset");  // 단일 고정 피해 액티브
            var tortoise = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Turtle/BlackTortoise.asset"); // 방어력 감소 액티브
            var lion = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Feline/WhiteLion.asset");        // 기절 트리거
            var processActive = typeof(CombatManager).GetMethod("ProcessActiveSkill", BindingFlags.NonPublic | BindingFlags.Instance);

            var dummy = ScriptableObject.CreateInstance<MonsterData>();
            dummy.baseHealth = 100000000f;
            dummy.baseArmor = 50f;
            dummy.healthGrowthPerRound = 1f;
            var root = new GameObject("SmokeTest_SkillEffects");
            bool ok = true;
            try
            {
                var manager = new GameObject("Manager").AddComponent<CombatManager>();
                manager.transform.SetParent(root.transform);
                var fxGo = new GameObject("SkillEffects");
                fxGo.transform.SetParent(root.transform);
                var fx = fxGo.AddComponent<SkillEffects>();
                fx.Initialize(manager);
                var events = new List<SkillEffectEvent>();
                manager.OnSkillEffect += e => events.Add(e);

                var enemies = new List<EnemyUnit>();
                for (int i = 0; i < 3; i++)
                {
                    var e = new GameObject("Enemy" + i).AddComponent<EnemyUnit>();
                    e.transform.SetParent(root.transform);
                    e.transform.position = new Vector3(0.6f * i, 0f, 1f);
                    e.Initialize(dummy, 1);
                    var cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Object.DestroyImmediate(cube.GetComponent<Collider>());
                    cube.transform.SetParent(e.transform, false);
                    cube.transform.localPosition = new Vector3(0f, 0.4f, 0f);
                    cube.transform.localScale = Vector3.one * 0.8f;
                    manager.RegisterEnemyTarget(e);
                    enemies.Add(e);
                }

                var dragonUnit = new GameObject("Dragon").AddComponent<BattleUnit>();
                dragonUnit.transform.SetParent(root.transform);
                dragonUnit.Initialize(dragon);
                processActive.Invoke(manager, new object[] { dragonUnit });
                ok &= LogAndCheck("청룡 액티브 발동 시 이펙트 이벤트 1회 (단일 대상, 고정 피해)",
                    events.Count == 1 && events[0].IsActive && events[0].Targets.Count == 1 && events[0].Radius == 0f &&
                    events[0].Type == TriggerEffectType.TrueDamage, events.Count.ToString());
                int pieces = fxGo.GetComponentsInChildren<FxPiece>().Length;
                bool hasBolt = fxGo.GetComponentInChildren<LineRenderer>() != null;
                ok &= LogAndCheck("청룡 액티브 이펙트 조각 생성 (번개 줄기 포함)", pieces > 0 && hasBolt, $"조각 {pieces}, 번개 {hasBolt}");
                ok &= LogAndCheck("청룡 이펙트 색은 스킬 지정색", SkillEffects.ColorFor(dragon.activeSkill, TriggerEffectType.TrueDamage) != SkillEffects.TrueDamageColor,
                    SkillEffects.ColorFor(dragon.activeSkill, TriggerEffectType.TrueDamage).ToString());

                // 시간이 충분히 지나면 조각이 모두 사라진다 (파티클은 끝나면 스스로 지워지는 설정인지 확인).
                for (int i = 0; i < 80; i++)
                    foreach (var piece in fxGo.GetComponentsInChildren<FxPiece>()) piece.Tick(0.05f);
                ok &= LogAndCheck("4초 뒤 이펙트 조각이 모두 사라짐 (번개 그을음 포함)", fxGo.GetComponentsInChildren<FxPiece>().Length == 0,
                    fxGo.GetComponentsInChildren<FxPiece>().Length.ToString());
                bool burstsSelfDestroy = true;
                foreach (var ps in fxGo.GetComponentsInChildren<ParticleSystem>())
                    burstsSelfDestroy &= !ps.main.loop && ps.main.stopAction == ParticleSystemStopAction.Destroy;
                ok &= LogAndCheck("불티 파티클은 한 번 터지고 스스로 지워지는 설정", burstsSelfDestroy, burstsSelfDestroy.ToString());

                events.Clear();
                var tortoiseUnit = new GameObject("Tortoise").AddComponent<BattleUnit>();
                tortoiseUnit.transform.SetParent(root.transform);
                tortoiseUnit.Initialize(tortoise);
                processActive.Invoke(manager, new object[] { tortoiseUnit });
                ok &= LogAndCheck("현무 액티브(방어력 감소) 이펙트는 범위형 (대상 3, 반지름 = 사거리)",
                    events.Count == 1 && events[0].Targets.Count == 3 && Mathf.Approximately(events[0].Radius, tortoiseUnit.EffectiveStats.attackRange),
                    events.Count > 0 ? $"대상 {events[0].Targets.Count}, 반지름 {events[0].Radius}" : "이벤트 없음");

                // 평타만 하고 트리거가 안 터진 경우에는 이벤트가 없어야 하고, 기절이 터지면 한 번만 나간다.
                events.Clear();
                foreach (var e in enemies) manager.UnregisterEnemyTarget(e);
                var lionUnit = new GameObject("Lion").AddComponent<BattleUnit>();
                lionUnit.transform.SetParent(root.transform);
                lionUnit.Initialize(lion);
                manager.ProcessAttack(lionUnit);
                ok &= LogAndCheck("사거리 안에 적이 없으면 이펙트 이벤트 없음", events.Count == 0, events.Count.ToString());
                foreach (var e in enemies) manager.RegisterEnemyTarget(e);
                bool stunned = false;
                for (int i = 0; i < 300 && !stunned; i++)
                {
                    events.Clear();
                    manager.ProcessAttack(lionUnit);
                    stunned = enemies[0].IsStunned;
                }
                ok &= LogAndCheck("백사자 기절 발동 시 이펙트 이벤트 1회", stunned && events.Count == 1 && events[0].Type == TriggerEffectType.Stun && !events[0].IsActive,
                    events.Count.ToString());

                // 상태 표식: 기절(현무 방어력 감소도 걸려 있음) 중에는 켜지고, 풀리면 꺼진다.
                var status = enemies[0].gameObject.AddComponent<EnemyStatusFx>();
                status.Tick(0.016f);
                ok &= LogAndCheck("기절·방어력 감소 중 상태 표식 켜짐", status.StunVisible && status.ShredVisible && !status.SlowVisible,
                    $"기절 {status.StunVisible}, 방깎 {status.ShredVisible}, 둔화 {status.SlowVisible}");
                enemies[0].ApplySlow("SmokeSlow", 30f, 1f);
                status.Tick(0.016f);
                ok &= LogAndCheck("둔화 중 상태 표식 켜짐", status.SlowVisible, status.SlowVisible.ToString());
                enemies[0].TickDebuffs(30f);
                status.Tick(0.016f);
                ok &= LogAndCheck("디버프가 풀리면 상태 표식 꺼짐", !status.StunVisible && !status.ShredVisible && !status.SlowVisible,
                    $"기절 {status.StunVisible}, 방깎 {status.ShredVisible}, 둔화 {status.SlowVisible}");
            }
            finally
            {
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(dummy);
            }
            return ok;
        }

        // [테스트] 전설 소환 버튼: 재화 없이 전설 유닛 하나를 보유 목록에 넣고 필드에 배치한다.
        private static bool CheckTestLegendSummon()
        {
            var database = AssetDatabase.LoadAssetAtPath<CharacterDatabase>("Assets/Data/CharacterDatabase.asset");
            var go = new GameObject("SmokeTest_LegendSummon");
            bool ok = true;
            try
            {
                var game = go.AddComponent<GameManager>();
                game.Configure(3, 3, null, null, null, null);
                game.SetCharacterDatabase(database);
                int goldBefore = game.Gold, gemsBefore = game.Gems;
                bool summoned = game.TrySummonFreeOfRarity(Rarity.Legend, out var legend);
                ok &= LogAndCheck("테스트 전설 소환 성공", summoned && legend != null && legend.rarity == Rarity.Legend,
                    legend != null ? $"{legend.characterName} ({legend.rarity})" : "null");
                ok &= LogAndCheck("테스트 전설 소환은 재화를 쓰지 않음", game.Gold == goldBefore && game.Gems == gemsBefore, $"{game.Gold}G {game.Gems}보석");
                if (legend != null)
                {
                    ok &= LogAndCheck("테스트 전설 소환 유닛이 보유 목록에 추가됨", game.Inventory.GetCount(legend) == 1, game.Inventory.GetCount(legend).ToString());
                    var placed = game.PlacementGrid.GetUnitAt(0, 0);
                    ok &= LogAndCheck("테스트 전설 소환 유닛이 필드에 배치됨", placed != null && placed.Source == legend, placed != null ? placed.Source.characterName : "null");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
            return ok;
        }

        // 판매가가 "만드는 데 들어간 골드/보석"의 절반인지, 고등급일수록 크게 오르고 보석이 든 유닛은 보석도 돌려주는지 검증한다.
        private static bool CheckSellValueByInvestment()
        {
            var puppy = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Puppy.asset");
            var wolf = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Wolf.asset");
            var werewolf = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Werewolf.asset");
            var fox = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/NineTailedFox.asset");
            var tiger = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Feline/WhiteTiger.asset");

            var go = new GameObject("SmokeTest_SellValue");
            bool ok = true;
            try
            {
                var game = go.AddComponent<GameManager>();
                game.Configure(3, 3, null, null, null, null);

                // 늑대 = 강아지 + 토끼 + 골드 50 -> 만드는 데 250 -> 판매 125
                ok &= LogAndCheck("강아지 판매 = 50G, 보석 0", game.GetSellValue(puppy) == 50 && game.GetSellGems(puppy) == 0,
                    $"{game.GetSellValue(puppy)}G/{game.GetSellGems(puppy)}");
                ok &= LogAndCheck("늑대 판매 = (100+100+50)/2 = 125G", game.GetSellValue(wolf) == 125, game.GetSellValue(wolf).ToString());
                ok &= LogAndCheck("등급이 오를수록 판매가 증가 (늑대 < 웨어울프 < 구미호 < 백호)",
                    game.GetSellValue(wolf) < game.GetSellValue(werewolf) && game.GetSellValue(werewolf) < game.GetSellValue(fox)
                    && game.GetSellValue(fox) < game.GetSellValue(tiger),
                    $"{game.GetSellValue(wolf)} / {game.GetSellValue(werewolf)} / {game.GetSellValue(fox)} / {game.GetSellValue(tiger)}");
                ok &= LogAndCheck("보석 조합 없는 유닛은 보석 환급 없음 (웨어울프)", game.GetSellGems(werewolf) == 0, game.GetSellGems(werewolf).ToString());
                ok &= LogAndCheck("전설(보석 100 조합)은 보석 50 환급", game.GetSellGems(fox) == fox.fusionRecipe.gemCost / 2, game.GetSellGems(fox).ToString());
                ok &= LogAndCheck("히든은 재료 전설의 보석까지 포함해 절반 환급", game.GetSellGems(tiger) > tiger.fusionRecipe.gemCost / 2,
                    game.GetSellGems(tiger).ToString());

                game.PlaceUnit(0, 0, fox, out var foxUnit);
                int goldBefore = game.Gold, gemsBefore = game.Gems;
                bool sold = game.SellUnit(foxUnit);
                ok &= LogAndCheck("구미호 판매 시 골드와 보석 모두 지급", sold && game.Gold - goldBefore == game.GetSellValue(fox)
                    && game.Gems - gemsBefore == game.GetSellGems(fox), $"+{game.Gold - goldBefore}G +{game.Gems - gemsBefore}보석");
            }
            finally
            {
                Object.DestroyImmediate(go);
            }

            return ok;
        }

        // RaidPortal이 반경 안에 들어온 유닛만 목적지로 순간이동시키고, 반경 밖의 유닛은 그대로 두는지 검증한다.
        private static bool CheckRaidPortalTeleport()
        {
            bool ok;
            var portalGo = new GameObject("SmokeTest_RaidPortal");
            var nearGo = new GameObject("SmokeTest_RaidPortal_Near");
            var farGo = new GameObject("SmokeTest_RaidPortal_Far");

            try
            {
                portalGo.transform.position = Vector3.zero;
                var portal = portalGo.AddComponent<RaidPortal>();
                var target = new Vector3(100f, 0f, 0f);
                portal.Setup(target);

                nearGo.transform.position = new Vector3(0.5f, 0f, 0f); // 포탈 기본 반경(1.5) 안
                var nearUnit = nearGo.AddComponent<BattleUnit>();

                farGo.transform.position = new Vector3(20f, 0f, 0f); // 포탈 반경 밖
                var farUnit = farGo.AddComponent<BattleUnit>();

                portal.Tick(new List<BattleUnit> { nearUnit, farUnit });

                ok = LogAndCheck("반경 안의 유닛이 목적지로 순간이동함", nearGo.transform.position == target, nearGo.transform.position.ToString());
                ok &= LogAndCheck("반경 밖의 유닛은 그대로 있음", farGo.transform.position != target, farGo.transform.position.ToString());
            }
            finally
            {
                Object.DestroyImmediate(portalGo);
                Object.DestroyImmediate(nearGo);
                Object.DestroyImmediate(farGo);
            }

            return ok;
        }

        // RaidManager가 (레이드 시작 라운드 설정이 없으면) 바로 보스를 등장시키고, 보스를 처치하면 보석을 지급한 뒤
        // 대기시간 없이 다음 단계 보스를 바로 등장시키는지 검증한다.
        private static bool CheckRaidBossDeathGrantsGemsAndRespawns()
        {
            var bossTemplate = AssetDatabase.LoadAssetAtPath<MonsterData>("Assets/Data/Monsters/RaidBoss_AncientColossus.asset");

            bool ok = LogAndCheck("RaidBoss_AncientColossus 에셋 로드", bossTemplate != null, (bossTemplate != null).ToString());
            if (bossTemplate == null) return ok;

            var gameGo = new GameObject("SmokeTest_Raid_GameManager");
            var entranceGo = new GameObject("SmokeTest_Raid_Entrance");
            var returnGo = new GameObject("SmokeTest_Raid_Return");
            var managerGo = new GameObject("SmokeTest_Raid_Manager");
            RaidManager raidManager = null;

            try
            {
                var game = gameGo.AddComponent<GameManager>();
                game.Configure(3, 3, null, null, null, null);
                game.PlaceUnit(0, 0, null, out _); // GameManager의 지연 초기화(EnsureInitialized)를 미리 확실히 트리거해둔다 (data==null이라 실제로 배치되진 않음)

                var entrancePortal = entranceGo.AddComponent<RaidPortal>();
                entrancePortal.Setup(Vector3.zero);
                var returnPortal = returnGo.AddComponent<RaidPortal>();
                returnPortal.Setup(Vector3.zero);

                var easyConfig = AssetDatabase.LoadAssetAtPath<WaveConfig>("Assets/Data/Wave/EasyWaveConfig.asset");
                var testConfig = Object.Instantiate(easyConfig);
                testConfig.raidStartRound = 0; // 웨이브를 시작하지 않는 테스트라 바로 열리게 한다

                raidManager = managerGo.AddComponent<RaidManager>();
                raidManager.Setup(game, bossTemplate, Vector3.zero, entrancePortal, returnPortal, testConfig);

                var firstBoss = raidManager.CurrentBoss;
                ok &= LogAndCheck("레이드 보스가 시작과 함께 등장함", firstBoss != null, (firstBoss != null).ToString());

                int gemsBefore = game.Gems;
                float firstHealth = firstBoss != null ? firstBoss.MaxHealth : 0f;
                if (firstBoss != null)
                    firstBoss.TakeTrueDamage(999999f);

                ok &= LogAndCheck("1단계 보스 처치 시 1단계 보석 지급됨", game.Gems - gemsBefore == testConfig.GetRaidGemReward(1),
                    (game.Gems - gemsBefore).ToString());
                var nextBoss = raidManager.CurrentBoss;
                ok &= LogAndCheck("처치 직후 대기 없이 2단계 보스 등장", nextBoss != null && raidManager.BossLevel == 2,
                    $"boss={(nextBoss != null)} level={raidManager.BossLevel}");
                ok &= LogAndCheck("2단계 보스 체력이 1단계보다 높음", nextBoss != null && nextBoss.MaxHealth > firstHealth,
                    nextBoss != null ? $"{firstHealth} -> {nextBoss.MaxHealth}" : "null");

                Object.DestroyImmediate(testConfig);
            }
            finally
            {
                if (raidManager != null && raidManager.CurrentBoss != null)
                    Object.DestroyImmediate(raidManager.CurrentBoss.gameObject);
                Object.DestroyImmediate(gameGo);
                Object.DestroyImmediate(entranceGo);
                Object.DestroyImmediate(returnGo);
                Object.DestroyImmediate(managerGo);
            }

            return ok;
        }

        // 동물 로스터의 조합식(늑대과 체인 전체 + 다른 계열 일부)이 올바르게 채워졌는지 확인한다.
        private static bool CheckFusionChains()
        {
            bool ok = true;

            ok &= CheckFusionRecipe("Assets/Data/Characters/Canine/Wolf.asset", "늑대",
                new[] { ("Assets/Data/Characters/Canine/Puppy.asset", "강아지"),
                        ("Assets/Data/Characters/Misc/Rabbit.asset", "토끼") }, 50);
            ok &= CheckFusionRecipe("Assets/Data/Characters/Canine/DireWolf.asset", "다이어울프",
                new[] { ("Assets/Data/Characters/Canine/Wolf.asset", "늑대"),
                        ("Assets/Data/Characters/Canine/Puppy.asset", "강아지") }, 100);
            ok &= CheckFusionRecipe("Assets/Data/Characters/Canine/Werewolf.asset", "웨어울프",
                new[] { ("Assets/Data/Characters/Canine/DireWolf.asset", "다이어울프"),
                        ("Assets/Data/Characters/Primate/Gorilla.asset", "고릴라"),
                        ("Assets/Data/Characters/Canine/Wolf.asset", "늑대") }, 200);
            ok &= CheckFusionRecipe("Assets/Data/Characters/Canine/NineTailedFox.asset", "구미호",
                new[] { ("Assets/Data/Characters/Canine/Werewolf.asset", "웨어울프"),
                        ("Assets/Data/Characters/Canine/DireWolf.asset", "다이어울프"),
                        ("Assets/Data/Characters/Misc/Baektaek.asset", "백택") }, 0);

            ok &= CheckFusionRecipe("Assets/Data/Characters/Feline/WhiteTiger.asset", "백호",
                new[] { ("Assets/Data/Characters/Feline/Taotie.asset", "도철"),
                        ("Assets/Data/Characters/Avian/Qiongqi.asset", "궁기"),
                        ("Assets/Data/Characters/Dragon/Taowu.asset", "도올") }, 0);

            ok &= CheckNoDuplicateMaterials();

            return ok;
        }

        // 조합식이 단조로워지지 않도록 어떤 조합식도 같은 유닛을 두 번 이상 요구하지 않는지 확인한다.
        private static bool CheckNoDuplicateMaterials()
        {
            var database = AssetDatabase.LoadAssetAtPath<CharacterDatabase>("Assets/Data/CharacterDatabase.asset");
            if (database == null) return LogAndCheck("CharacterDatabase 로드(중복 재료 검사)", false, "null");

            var duplicated = new List<string>();
            foreach (var character in database.allCharacters)
            {
                var materials = character?.fusionRecipe?.requiredCharacters;
                if (materials == null || materials.Length == 0) continue;
                if (new HashSet<CharacterData>(materials).Count != materials.Length)
                    duplicated.Add(character.characterName);
            }
            return LogAndCheck("같은 유닛을 중복으로 요구하는 조합식 없음", duplicated.Count == 0,
                duplicated.Count == 0 ? "0" : string.Join(", ", duplicated));
        }

        // 재료 개수만큼 실제로 보유해야 조합되는지(재료 일부만 있으면 실패) GameManager로 확인한다.
        // 늑대 = 강아지 + 토끼.
        private static bool CheckFuseSameMaterialTriple()
        {
            var puppy = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Puppy.asset");
            var rabbit = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Misc/Rabbit.asset");
            var wolf = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Wolf.asset");

            var go = new GameObject("SmokeTest_FuseSameMaterial");
            bool ok;
            try
            {
                var game = go.AddComponent<GameManager>();
                game.Configure(3, 3, null, null, null, null);

                bool fusedWithOne = false;
                if (puppy != null && wolf != null)
                {
                    game.Inventory.Add(puppy, 2); // 강아지만 있고 토끼가 없으면 부족해야 한다
                    game.GrantGold(50);
                    fusedWithOne = game.TryFuseCharacter(wolf);
                }
                ok = LogAndCheck("재료 일부(강아지)만으로는 조합 실패", !fusedWithOne, fusedWithOne.ToString());

                bool fusedWithAll = false;
                if (puppy != null && rabbit != null && wolf != null)
                {
                    game.Inventory.Add(rabbit, 1);
                    fusedWithAll = game.TryFuseCharacter(wolf);
                }
                ok &= LogAndCheck("강아지 + 토끼 + 골드로 조합 성공", fusedWithAll, fusedWithAll.ToString());
                ok &= LogAndCheck("조합 후 강아지 1마리만 소모", puppy == null || game.Inventory.GetCount(puppy) == 1,
                    puppy == null ? "asset missing" : game.Inventory.GetCount(puppy).ToString());
                ok &= LogAndCheck("조합 후 토끼 소모", rabbit == null || game.Inventory.GetCount(rabbit) == 0,
                    rabbit == null ? "asset missing" : game.Inventory.GetCount(rabbit).ToString());
                ok &= LogAndCheck("조합 결과 늑대가 보유 목록에 추가됨", wolf == null || game.Inventory.GetCount(wolf) == 1,
                    wolf == null ? "asset missing" : game.Inventory.GetCount(wolf).ToString());
            }
            finally
            {
                Object.DestroyImmediate(go);
            }

            return ok;
        }

        private static bool CheckFusionRecipe(string targetPath, string expectedTargetName,
            (string path, string expectedName)[] expectedMaterials, int expectedGold)
        {
            bool ok = true;
            var target = AssetDatabase.LoadAssetAtPath<CharacterData>(targetPath);
            ok &= LogAndCheck($"{expectedTargetName} 에셋 로드", target != null, (target != null).ToString());
            if (target == null) return ok;

            var recipe = target.fusionRecipe;
            ok &= LogAndCheck($"{expectedTargetName} 조합 재료 개수", recipe.requiredCharacters != null && recipe.requiredCharacters.Length == expectedMaterials.Length,
                recipe.requiredCharacters?.Length.ToString() ?? "null");
            ok &= LogAndCheck($"{expectedTargetName} 조합 골드 비용", recipe.goldCost == expectedGold, recipe.goldCost.ToString());

            if (recipe.requiredCharacters != null)
            {
                for (int i = 0; i < expectedMaterials.Length && i < recipe.requiredCharacters.Length; i++)
                {
                    var actualName = recipe.requiredCharacters[i]?.characterName;
                    ok &= LogAndCheck($"{expectedTargetName} 재료[{i}] = {expectedMaterials[i].expectedName}",
                        actualName == expectedMaterials[i].expectedName, actualName ?? "null");
                }
            }

            return ok;
        }

        // 소환(가챠)과 조합이 재화 차감/보유 목록/등급 확률대로 실제로 동작하는지 검증한다.
        private static bool CheckGachaAndFusion()
        {
            bool ok = true;

            var database = AssetDatabase.LoadAssetAtPath<CharacterDatabase>("Assets/Data/CharacterDatabase.asset");
            var goldSummon = AssetDatabase.LoadAssetAtPath<GachaTable>("Assets/Data/Gacha/GoldSummon.asset");
            var gemMidSummon = AssetDatabase.LoadAssetAtPath<GachaTable>("Assets/Data/Gacha/GemMidSummon.asset");
            var werewolf = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Werewolf.asset");
            var nineTailedFox = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/NineTailedFox.asset");

            ok &= LogAndCheck("CharacterDatabase 로드", database != null, (database != null).ToString());
            ok &= LogAndCheck("CharacterDatabase 전체 43개 등록", database != null && database.allCharacters.Count == 43,
                database?.allCharacters.Count.ToString() ?? "null");
            ok &= LogAndCheck("GoldSummon 테이블 로드", goldSummon != null, (goldSummon != null).ToString());
            ok &= LogAndCheck("GemMidSummon 테이블 로드", gemMidSummon != null, (gemMidSummon != null).ToString());

            // GachaManager: 100% 레어 테이블은 항상 레어만 뽑아야 한다.
            var gachaGo = new GameObject("SmokeTest_GachaManager");
            try
            {
                var gacha = gachaGo.AddComponent<GachaManager>();
                gacha.SetDatabase(database);

                bool allRare = true;
                for (int i = 0; i < 30; i++)
                {
                    var rolled = gacha.Roll(gemMidSummon);
                    if (rolled == null || rolled.rarity != Rarity.Rare) { allRare = false; break; }
                }
                ok &= LogAndCheck("100% 레어 테이블은 30회 전부 레어", allRare, allRare.ToString());
            }
            finally
            {
                Object.DestroyImmediate(gachaGo);
            }

            ok &= CheckGameManagerSummonAndFusion(database, werewolf, nineTailedFox, goldSummon);

            return ok;
        }

        // 구미호는 웨어울프 + 다이어울프 + 백택 + 보석 100이 필요하다 (소환/조합 통합 검증).
        private static bool CheckGameManagerSummonAndFusion(CharacterDatabase database, CharacterData werewolfData,
            CharacterData nineTailedFoxData, GachaTable goldSummon)
        {
            var go = new GameObject("SmokeTest_GameManager_Gacha");
            bool ok;
            try
            {
                var game = go.AddComponent<GameManager>();
                game.Configure(3, 3, null, null, null, null);
                game.SetCharacterDatabase(database);

                // 재화 없이는 소환 실패, 아무것도 차감되지 않아야 한다.
                bool summonedWithoutGold = game.TrySummon(goldSummon, out _);
                ok = LogAndCheck("골드 없이 소환 시도하면 실패", !summonedWithoutGold, summonedWithoutGold.ToString());

                game.GrantGold(1000);
                bool summoned = game.TrySummon(goldSummon, out var summonedCharacter);
                ok &= LogAndCheck("골드 소환 성공", summoned, summoned.ToString());
                ok &= LogAndCheck("소환 후 골드 100 차감", game.Gold == 900, game.Gold.ToString());
                if (summonedCharacter != null)
                {
                    ok &= LogAndCheck("골드 소환은 노말 등급만 나옴",
                        summonedCharacter.rarity == Rarity.Normal,
                        summonedCharacter.rarity.ToString());
                    ok &= LogAndCheck("소환된 캐릭터가 보유 목록에 추가됨", game.Inventory.GetCount(summonedCharacter) == 1,
                        game.Inventory.GetCount(summonedCharacter).ToString());
                }

                // 조합: 구미호는 웨어울프 + 다이어울프 + 백택 + 보석 100이 필요하다.
                var direWolfData = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/DireWolf.asset");
                var baektaekData = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Misc/Baektaek.asset");

                bool fusedWithoutMaterial = game.TryFuseCharacter(nineTailedFoxData);
                ok &= LogAndCheck("재료 없이 조합 시도하면 실패", !fusedWithoutMaterial, fusedWithoutMaterial.ToString());

                game.Inventory.Add(werewolfData, 1);
                game.Inventory.Add(direWolfData, 1);
                game.Inventory.Add(baektaekData, 1); // 구미호 조합 재료(웨어울프+다이어울프+백택)를 보유하고 있다고 가정
                bool fusedWithoutGems = game.TryFuseCharacter(nineTailedFoxData);
                ok &= LogAndCheck("보석 없이 조합 시도하면 실패(재료는 소모 안 됨)", !fusedWithoutGems, fusedWithoutGems.ToString());
                ok &= LogAndCheck("실패한 조합은 재료를 소모하지 않음", game.Inventory.GetCount(werewolfData) == 1, game.Inventory.GetCount(werewolfData).ToString());

                game.GrantGems(100);
                bool fused = game.TryFuseCharacter(nineTailedFoxData);
                ok &= LogAndCheck("재료+재화 충분하면 조합 성공", fused, fused.ToString());
                ok &= LogAndCheck("조합 후 보석 100 소모", game.Gems == 0, game.Gems.ToString());
                ok &= LogAndCheck("조합 후 웨어울프 재료 소모됨", game.Inventory.GetCount(werewolfData) == 0, game.Inventory.GetCount(werewolfData).ToString());
                ok &= LogAndCheck("조합 결과 구미호가 보유 목록에 추가됨", game.Inventory.GetCount(nineTailedFoxData) == 1, game.Inventory.GetCount(nineTailedFoxData).ToString());
            }
            finally
            {
                Object.DestroyImmediate(go);
            }

            return ok;
        }

        // 소환/조합으로 얻은 유닛이 실제로 격자에 자동 배치되는지, 판매 시 골드가 환급되고 슬롯이 비워지는지,
        // CharacterDatabase의 조합 역방향 조회(어떤 재료가 어느 유닛으로 조합되는지)가 맞는지 검증한다.
        private static bool CheckSummonAutoPlaceAndSell()
        {
            var database = AssetDatabase.LoadAssetAtPath<CharacterDatabase>("Assets/Data/CharacterDatabase.asset");
            var goldSummon = AssetDatabase.LoadAssetAtPath<GachaTable>("Assets/Data/Gacha/GoldSummon.asset");
            var werewolfData = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Werewolf.asset");
            var nineTailedFoxData = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/NineTailedFox.asset");

            bool ok = true;

            // 웨어울프는 구미호 조합 재료이므로, 역방향 조회 시 구미호가 나와야 한다.
            var targets = database.FindFusionTargetsUsing(werewolfData);
            ok &= LogAndCheck("웨어울프를 재료로 쓰는 조합 대상에 구미호 포함", targets.Contains(nineTailedFoxData),
                string.Join(", ", targets.ConvertAll(t => t.characterName)));

            var go = new GameObject("SmokeTest_GameManager_AutoPlaceSell");
            try
            {
                var game = go.AddComponent<GameManager>();
                game.Configure(3, 3, null, null, null, null);
                game.SetCharacterDatabase(database);

                game.GrantGold(1000);
                bool summoned = game.TrySummon(goldSummon, out var summonedCharacter);
                ok &= LogAndCheck("소환 성공", summoned, summoned.ToString());

                // 격자가 비어있는 상태에서 첫 소환이므로 (0,0) 슬롯에 자동 배치되어야 한다.
                var placedUnit = game.PlacementGrid.GetUnitAt(0, 0);
                ok &= LogAndCheck("소환된 유닛이 격자(0,0)에 자동 배치됨",
                    placedUnit != null && placedUnit.Source == summonedCharacter,
                    placedUnit != null ? placedUnit.Source.characterName : "null");

                if (placedUnit != null)
                {
                    int expectedRefund = game.GetSellValue(summonedCharacter);
                    ok &= LogAndCheck("판매 가치가 0보다 큼", expectedRefund > 0, expectedRefund.ToString());

                    int goldBeforeSell = game.Gold;
                    bool sold = game.SellUnit(placedUnit);
                    ok &= LogAndCheck("배치된 유닛 판매 성공", sold, sold.ToString());
                    ok &= LogAndCheck("판매 시 가치의 절반만큼 골드 환급",
                        game.Gold == goldBeforeSell + expectedRefund, game.Gold.ToString());
                    ok &= LogAndCheck("판매 후 슬롯에서 제거됨",
                        !game.PlacementGrid.TryFindSlotOf(placedUnit, out _, out _), "slot cleared");
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }

            return ok;
        }

        // 다중 선택 시 유닛 정보창에 선택된 유닛 이름이 나열되고, 그중 하나를 누르면 그 유닛만 선택되어
        // 단일 선택 정보창(사거리/치명타/공격속도 없이)으로 바뀌는지 검증한다.
        private static bool CheckMultiSelectionUnitList()
        {
            var database = AssetDatabase.LoadAssetAtPath<CharacterDatabase>("Assets/Data/CharacterDatabase.asset");
            var puppy = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Puppy.asset");
            var tiger = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Feline/WhiteTiger.asset");
            bool hadEventSystem = Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() != null;
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;

            var root = new GameObject("SmokeTest_HudSelection");
            GameObject canvas = null;
            bool ok = true;
            try
            {
                var game = root.AddComponent<GameManager>();
                game.Configure(3, 3, null, null, null, null);
                var selection = root.AddComponent<SelectionController>();
                var hud = root.AddComponent<MRD.UI.GameHud>();
                hud.Initialize(game, selection, database, null, null, null, null);
                // 씬에 있는 다른 캔버스를 지우지 않도록, 이 HUD가 만든 캔버스만 정리 대상으로 잡는다.
                var infoPanel = (GameObject)typeof(MRD.UI.GameHud).GetField("_unitInfoPanel", flags).GetValue(hud);
                canvas = infoPanel.transform.root.gameObject;

                var selectables = new List<Selectable>();
                foreach (var data in new[] { puppy, tiger })
                {
                    var go = new GameObject("SmokeTest_HudUnit_" + data.name);
                    go.transform.SetParent(root.transform);
                    var unit = go.AddComponent<BattleUnit>();
                    unit.Initialize(data);
                    var s = go.AddComponent<Selectable>();
                    s.Initialize(unit, null);
                    selectables.Add(s);
                }

                typeof(SelectionController).GetMethod("SetSelection", flags).Invoke(selection, new object[] { selectables });

                var hudType = typeof(MRD.UI.GameHud);
                var listRoot = (GameObject)hudType.GetField("_selectedListRoot", flags).GetValue(hud);
                var content = (Transform)hudType.GetField("_selectedListContent", flags).GetValue(hud);
                var infoText = (UnityEngine.UI.Text)hudType.GetField("_unitInfoText", flags).GetValue(hud);

                var names = new List<string>();
                UnityEngine.UI.Button tigerButton = null;
                foreach (Transform child in content)
                {
                    if (!child.gameObject.activeSelf) continue;
                    var label = child.GetComponentInChildren<UnityEngine.UI.Text>().text;
                    names.Add(label);
                    if (label == tiger.characterName) tigerButton = child.GetComponent<UnityEngine.UI.Button>();
                }
                string joined = string.Join(", ", names);
                ok &= LogAndCheck("다중 선택 시 이름 목록 표시", listRoot.activeSelf && !infoText.gameObject.activeSelf, listRoot.activeSelf.ToString());
                ok &= LogAndCheck("목록에 선택된 유닛 이름이 모두 나열됨",
                    names.Count == 2 && names.Contains(puppy.characterName) && names.Contains(tiger.characterName), joined);

                if (tigerButton != null) tigerButton.onClick.Invoke();
                hudType.GetMethod("RefreshUnitInfoPanel", flags).Invoke(hud, null);

                ok &= LogAndCheck("목록에서 누른 유닛만 선택됨", selectables[1].IsSelected && !selectables[0].IsSelected,
                    $"{selectables[0].IsSelected}/{selectables[1].IsSelected}");
                ok &= LogAndCheck("단일 선택 정보창으로 전환됨", !listRoot.activeSelf && infoText.gameObject.activeSelf
                    && infoText.text.StartsWith(tiger.characterName), infoText.text.Replace("\n", " | "));
                ok &= LogAndCheck("단일 정보창에 사거리/치명타/공격속도 없음",
                    !infoText.text.Contains("사거리") && !infoText.text.Contains("치명타") && !infoText.text.Contains("공격속도"),
                    infoText.text.Replace("\n", " | "));

                // 스킬 칸: 백호는 액티브 + 트리거 패시브 2개. 마우스를 올리면 툴팁이 뜨고 효과 설명이 들어 있어야 한다.
                var skillRow = (Transform)hudType.GetField("_unitSkillRow", flags).GetValue(hud);
                var chips = new List<MRD.UI.SkillTooltipTrigger>();
                foreach (Transform child in skillRow)
                    if (child.gameObject.activeSelf && child.TryGetComponent<MRD.UI.SkillTooltipTrigger>(out var chip)) chips.Add(chip);
                ok &= LogAndCheck("백호 스킬 칸 2개 표시", chips.Count == 2, chips.Count.ToString());

                if (chips.Count > 0)
                {
                    var tooltipRect = (RectTransform)hudType.GetField("_tooltipRect", flags).GetValue(hud);
                    var tooltipText = (UnityEngine.UI.Text)hudType.GetField("_tooltipText", flags).GetValue(hud);
                    var activeSkill = tiger.activeSkill;

                    chips[0].OnPointerEnter(null);
                    string tip = tooltipText.text;
                    ok &= LogAndCheck("스킬 칸에 마우스를 올리면 툴팁 표시", tooltipRect.gameObject.activeSelf, tooltipRect.gameObject.activeSelf.ToString());
                    ok &= LogAndCheck("툴팁에 스킬 이름과 쿨타임 설명 포함",
                        tip.Contains(activeSkill.skillName) && tip.Contains("쿨타임"), tip.Replace("\n", " | "));

                    chips[0].OnPointerExit(null);
                    ok &= LogAndCheck("마우스가 벗어나면 툴팁 숨김", !tooltipRect.gameObject.activeSelf, tooltipRect.gameObject.activeSelf.ToString());

                    if (chips.Count > 1)
                    {
                        chips[1].OnPointerEnter(null);
                        ok &= LogAndCheck("트리거 패시브 툴팁에 발동 확률 포함", tooltipText.text.Contains("확률"), tooltipText.text.Replace("\n", " | "));
                        chips[1].OnPointerExit(null);
                    }
                }

                // HUD에서 클릭을 가로채는 건 버튼과 스킬 칸뿐이어야 한다. 글자/배경이 클릭을 막으면
                // 그 아래(왼쪽 위 골드 줄 주변, 유닛 정보창 빈 곳)에 있는 유닛을 선택하거나 이동시킬 수 없다.
                var blockers = new List<string>();
                // (게임오버 화면처럼 평소 꺼져 있는 UI는 제외, 버튼 안의 글자는 버튼 영역 안이라 허용)
                foreach (var graphic in canvas.GetComponentsInChildren<UnityEngine.UI.Graphic>(false))
                {
                    if (!graphic.raycastTarget) continue;
                    bool interactive = graphic.GetComponentInParent<UnityEngine.UI.Button>() != null
                        || graphic.GetComponentInParent<MRD.UI.SkillTooltipTrigger>() != null;
                    if (!interactive) blockers.Add(graphic.name + "(" + graphic.GetType().Name + ")");
                }
                ok &= LogAndCheck("HUD 글자/배경은 클릭을 막지 않음 (버튼·스킬 칸만 클릭 대상)", blockers.Count == 0,
                    blockers.Count == 0 ? "0" : string.Join(", ", blockers));

                // 조합 대상이 많은 유닛(토끼: 4개)을 골라도 판매/조합 버튼이 전부 정보창 안에 들어와야 한다.
                var rabbit = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Misc/Rabbit.asset");
                var rabbitGo = new GameObject("SmokeTest_HudUnit_Rabbit");
                rabbitGo.transform.SetParent(root.transform);
                var rabbitUnit = rabbitGo.AddComponent<BattleUnit>();
                rabbitUnit.Initialize(rabbit);
                var rabbitSelectable = rabbitGo.AddComponent<Selectable>();
                rabbitSelectable.Initialize(rabbitUnit, null);
                selection.Select(rabbitSelectable);

                var actionRow = (Transform)hudType.GetField("_unitActionRow", flags).GetValue(hud);
                var panelRect = infoPanel.GetComponent<RectTransform>();
                // 판매 + 창고에 보관(노말~레어만) + 조합 버튼들
                int expectedButtons = (UnitStorage.CanStore(rabbit) ? 2 : 1) + database.FindFusionTargetsUsing(rabbit).Count;
                int buttonCount = 0;
                bool allInside = true;
                var corners = new Vector3[4];
                var panelCorners = new Vector3[4];
                panelRect.GetWorldCorners(panelCorners);
                foreach (Transform child in actionRow)
                {
                    if (!child.gameObject.activeSelf) continue;
                    buttonCount++;
                    ((RectTransform)child).GetWorldCorners(corners);
                    foreach (var c in corners)
                        if (c.x < panelCorners[0].x - 0.01f || c.x > panelCorners[2].x + 0.01f ||
                            c.y < panelCorners[0].y - 0.01f || c.y > panelCorners[2].y + 0.01f)
                            allInside = false;
                }
                ok &= LogAndCheck("토끼: 판매 + 창고 보관 + 조합 버튼 개수", buttonCount == expectedButtons, $"{buttonCount}/{expectedButtons}");
                ok &= LogAndCheck("토끼: 모든 버튼이 정보창 안에 들어옴", allInside, allInside.ToString());
            }
            finally
            {
                Object.DestroyImmediate(root);
                if (canvas != null) Object.DestroyImmediate(canvas);
                if (!hadEventSystem)
                {
                    var es = Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>();
                    if (es != null) Object.DestroyImmediate(es.gameObject);
                }
            }

            return ok;
        }

        // 조합 재료로 소모된 유닛이 필드에 배치돼 있었다면 화면(격자)에서도 사라지는지 검증한다.
        // 재료 요구량(3)보다 1마리 많은 4마리를 필드에 두고, 그중 특정 유닛을 지정해서 조합하면
        // 그 유닛이 반드시(다른 동일 유닛보다 우선해서) 사라지는지도 함께 확인한다.
        // 실제 조합표는 이제 재료 3종이 전부 다르게 섞여 있어서 "같은 재료 여러 마리 중 하나를
        // 우선 소모" 상황을 데이터로는 재현할 수 없다 - 그 로직만 따로 검증하기 위해 강아지 3마리를
        // 요구하는 합성 조합 데이터를 테스트 전용으로 만들어서 쓴다.
        private static bool CheckFuseRemovesFieldMaterials()
        {
            var puppy = AssetDatabase.LoadAssetAtPath<CharacterData>("Assets/Data/Characters/Canine/Puppy.asset");

            var syntheticTarget = ScriptableObject.CreateInstance<CharacterData>();
            syntheticTarget.characterName = "SmokeTest_Synthetic";
            syntheticTarget.rarity = Rarity.Magic;
            syntheticTarget.fusionRecipe = new FusionRecipe
            {
                requiredCharacters = new[] { puppy, puppy, puppy },
                goldCost = 50,
                gemCost = 0,
            };

            var go = new GameObject("SmokeTest_FuseFieldRemoval");
            bool ok;
            try
            {
                var game = go.AddComponent<GameManager>();
                game.Configure(4, 1, null, null, null, null);

                game.PlaceUnit(0, 0, puppy, out var unitA);
                game.PlaceUnit(1, 0, puppy, out _);
                game.PlaceUnit(2, 0, puppy, out _);
                game.PlaceUnit(3, 0, puppy, out _);
                game.Inventory.Add(puppy, 4);
                game.GrantGold(50);

                bool fused = game.TryFuseCharacter(syntheticTarget, unitA);
                ok = LogAndCheck("지정 유닛을 재료로 조합 성공", fused, fused.ToString());
                ok &= LogAndCheck("지정했던 유닛(unitA)이 화면(필드)에서 파괴됨", unitA == null, (unitA == null).ToString());

                int remainingPuppy = 0;
                for (int x = 0; x < 4; x++)
                {
                    var u = game.PlacementGrid.GetUnitAt(x, 0);
                    if (u != null && u.Source == puppy) remainingPuppy++;
                }
                ok &= LogAndCheck("필드에 강아지가 1마리만 남음(4마리 중 3마리 소모)",
                    remainingPuppy == 1, remainingPuppy.ToString());
            }
            finally
            {
                Object.DestroyImmediate(go);
                Object.DestroyImmediate(syntheticTarget);
            }

            return ok;
        }
    }
}
