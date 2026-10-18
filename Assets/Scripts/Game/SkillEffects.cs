using System.Collections.Generic;
using UnityEngine;
using MRD.Battle;
using MRD.Data;

namespace MRD.Game
{
    /// <summary>
    /// 스킬이 발동할 때(CombatManager.OnSkillEffect) 화면에 이펙트를 띄운다. 텍스처·머티리얼은 전부 코드로 만든다.
    /// - 액티브 시전: 시전자 발밑에 룬 고리가 돌며 빛이 솟는다.
    /// - 범위 디버프: 시전자에서 사거리 끝까지 충격파 고리가 퍼지고, 맞은 적마다 종류별 표식이 터진다
    ///   (방어력 감소=깨지는 파편, 기절=별, 둔화=바닥에 번지는 냉기).
    /// - 고정 피해: 확률 발동은 대상에 불꽃 섬광, 단일 액티브는 하늘에서 번개가 내리꽂히고, 범위 액티브는 충격파 + 대상마다 폭발.
    /// 색은 SkillData.effectColor (비어 있으면 효과 종류별 기본색).
    /// 지속되는 상태(기절 중인 별, 방어력 감소 표식 등)는 EnemyStatusFx가 따로 보여준다.
    /// </summary>
    public partial class SkillEffects : MonoBehaviour
    {
        // 한 번에 너무 많은 조각이 쌓이면 대상별 표식부터 생략한다 (범위 고리·시전 연출은 항상 보인다).
        private const int MaxActivePieces = 260;
        private const int MaxTargetsPerEvent = 14;
        private const float BillboardPull = 1.2f;

        public static readonly Color TrueDamageColor = new Color(1f, 0.6f, 0.2f);
        public static readonly Color ArmorShredColor = new Color(0.75f, 0.3f, 1f);
        public static readonly Color StunColor = new Color(1f, 0.9f, 0.3f);
        public static readonly Color SlowColor = new Color(0.3f, 0.9f, 1f);

        private static Material _particleMaterial;

        private CombatManager _combat;

        /// <summary>이 이벤트로 만들어진 이펙트 수 (테스트 확인용).</summary>
        public int SpawnedEventCount { get; private set; }

        public void Initialize(CombatManager combat)
        {
            if (_combat != null) _combat.OnSkillEffect -= Handle;
            _combat = combat;
            if (_combat != null) _combat.OnSkillEffect += Handle;
            else Debug.LogError("[MRD] SkillEffects: CombatManager가 없어 스킬 이펙트를 띄울 수 없다.");
        }

        private void OnDestroy()
        {
            if (_combat != null) _combat.OnSkillEffect -= Handle;
        }

        public static Color ColorFor(SkillData skill, TriggerEffectType type)
        {
            if (skill != null && skill.effectColor.a > 0f)
            {
                var c = skill.effectColor;
                c.a = 1f;
                return c;
            }
            switch (type)
            {
                case TriggerEffectType.ArmorShred: return ArmorShredColor;
                case TriggerEffectType.Stun: return StunColor;
                case TriggerEffectType.Slow: return SlowColor;
                default: return TrueDamageColor;
            }
        }

        /// <summary>
        /// 액티브 스킬 시전자가 몸을 쓰는 시전 동작(힘 모으기 → 내려치기)을 할 때, 시전 시작부터 내려치는 순간까지의 시간.
        /// 설정해 두면 시전 표식은 바로 띄우고, 충격파·번개·폭발 같은 본 이펙트는 내려치는 순간에 맞춰 터뜨린다 (판정과는 무관).
        /// </summary>
        public System.Func<BattleUnit, float> ActiveImpactDelay;

        public void Handle(SkillEffectEvent e)
        {
            if (e.Caster == null) return;
            SpawnedEventCount++;

            var color = ColorFor(e.Skill, e.Type);
            var casterPos = e.Caster.Position;
            float casterScale = Mathf.Max(0.5f, e.Caster.transform.lossyScale.x);
            var targets = CollectTargets(e.Targets);

            if (e.IsActive) CastPulse(casterPos, color, casterScale);

            float delay = e.IsActive && ActiveImpactDelay != null && Application.isPlaying ? ActiveImpactDelay(e.Caster) : 0f;
            if (delay > 0f)
            {
                StartCoroutine(SpawnImpactLater(delay, e.Skill, e.Type, e.IsActive, e.Radius, color, casterPos, targets));
                return;
            }
            SpawnImpact(e.Skill, e.Type, e.IsActive, e.Radius, color, casterPos, targets);
        }

        private System.Collections.IEnumerator SpawnImpactLater(float delay, SkillData skill, TriggerEffectType type, bool isActive, float radius,
            Color color, Vector3 casterPos, List<TargetInfo> targets)
        {
            yield return new WaitForSeconds(delay);
            SpawnImpact(skill, type, isActive, radius, color, casterPos, targets);
        }

        private void SpawnImpact(SkillData skill, TriggerEffectType type, bool isActive, float radius, Color color, Vector3 casterPos, List<TargetInfo> targets)
        {
            if (isActive && skill != null && skill.activeVisual != SkillVisual.Default)
            {
                SpawnSignature(skill, type, radius, color, casterPos, targets);
                return;
            }

            if (SkillData.IsDebuff(type))
            {
                if (radius > 0f) Shockwave(casterPos, radius, color, isActive ? 0.55f : 0.42f);
                foreach (var t in targets) DebuffMark(type, t, color);
                return;
            }

            // 고정 피해
            if (!isActive)
            {
                foreach (var t in targets) ImpactFlash(t, color, 1f);
                return;
            }

            if (radius <= 0f)
            {
                foreach (var t in targets) LightningStrike(t, color);
                return;
            }

            Shockwave(casterPos, radius, color, 0.6f);
            for (int i = 0; i < targets.Count; i++)
                Explosion(targets[i], color, delay: 0.05f + 0.03f * i);
        }

        // ---- 대상 정보 ----

        private struct TargetInfo
        {
            public Vector3 Ground;  // 발밑
            public Vector3 Center;  // 몸 가운데
            public float Height;
            public float Width;
        }

        private static List<TargetInfo> CollectTargets(IReadOnlyList<IDamageable> targets)
        {
            var result = new List<TargetInfo>();
            if (targets == null) return result;
            bool crowded = FxPiece.ActiveCount > MaxActivePieces;
            for (int i = 0; i < targets.Count && result.Count < MaxTargetsPerEvent; i++)
            {
                var target = targets[i];
                if (target == null) continue;
                if (target is Object unityObject && unityObject == null) continue; // 이미 파괴된 대상
                if (crowded && result.Count >= 3) break;
                result.Add(Describe(target));
            }
            return result;
        }

        private static TargetInfo Describe(IDamageable target)
        {
            var pos = target.Position;
            var info = new TargetInfo { Ground = new Vector3(pos.x, pos.y, pos.z), Center = pos + Vector3.up * 0.5f, Height = 1f, Width = 1f };
            if (target is Component component)
            {
                var renderer = component.GetComponentInChildren<Renderer>();
                if (renderer != null)
                {
                    var b = renderer.bounds;
                    info.Center = b.center;
                    info.Height = Mathf.Max(0.3f, b.size.y);
                    info.Width = Mathf.Max(0.3f, Mathf.Max(b.size.x, b.size.z));
                    info.Ground = new Vector3(pos.x, b.min.y, pos.z);
                }
            }
            return info;
        }

        /// <summary>
        /// 평타 파동 (주작의 날갯짓): 바닥에 은은한 오오라 고리가 공격 범위(radius) 끝까지 부드럽게 퍼지고, 몸에서 불티가 흩날린다.
        /// 스킬 충격파보다 얇고 흐리게 그려서 스킬 발동과 구분된다.
        /// </summary>
        public void AttackWave(Vector3 bodyPosition, float radius, Color color)
        {
            if (radius <= 0f) return;
            var ground = new Vector3(bodyPosition.x, 0f, bodyPosition.z);
            float full = radius * 2f / 0.82f;
            var bright = Color.Lerp(color, Color.white, 0.25f);
            GroundQuad(ProceduralFx.Ring, ground, 0.09f, bright * 0.75f, 0.6f, full * 0.2f, full).FadeIn = 0.08f;
            GroundQuad(ProceduralFx.Glow, ground, 0.05f, color * 0.16f, 0.6f, full * 0.3f, full * 0.95f).FadeIn = 0.15f;
            if (FxPiece.ActiveCount < MaxActivePieces)
                Burst(bodyPosition, color, 10, 3f, 0.6f, upward: false, gravity: -0.2f);
        }

        // ---- 연출 조합 ----

        // 액티브 시전: 발밑에서 룬 고리가 돌며 넓어지고, 몸에서 빛이 한 번 번쩍인다.
        private void CastPulse(Vector3 casterPos, Color color, float scale)
        {
            var bright = Color.Lerp(color, Color.white, 0.35f);
            var rune = GroundQuad(ProceduralFx.Rune, casterPos, 0.06f, bright, 0.7f, 1.2f * scale, 2.6f * scale);
            rune.SpinDegreesPerSecond = 160f;
            GroundQuad(ProceduralFx.Glow, casterPos, 0.05f, color * 0.7f, 0.5f, 1.5f * scale, 3f * scale);
            Billboard(ProceduralFx.Glow, casterPos + Vector3.up * (0.9f * scale), bright * 0.8f, 0.35f, 1f * scale, 2.8f * scale);
            Burst(casterPos + Vector3.up * 0.2f, color, 14, 2.5f, 0.7f, upward: true);
        }

        // 시전자를 중심으로 사거리 끝까지 퍼지는 충격파 고리 (고리 텍스처는 반지름의 82% 지점이 선이다).
        private void Shockwave(Vector3 center, float radius, Color color, float duration)
        {
            float full = radius * 2f / 0.82f;
            GroundQuad(ProceduralFx.Ring, center, 0.08f, color, duration, full * 0.15f, full).FadeIn = 0.05f;
            GroundQuad(ProceduralFx.Ring, center, 0.07f, color * 0.5f, duration * 1.25f, full * 0.1f, full * 0.85f).FadeIn = 0.05f;
            GroundQuad(ProceduralFx.Glow, center, 0.04f, color * 0.1f, duration, full * 0.3f, full * 0.95f);
        }

        private void DebuffMark(TriggerEffectType type, TargetInfo t, Color color)
        {
            float s = Mathf.Max(t.Width, t.Height * 0.8f);
            switch (type)
            {
                case TriggerEffectType.ArmorShred:
                    // 깨지는 갑옷: 파편 고리가 바깥으로 튀며 돌고, 파편 불티가 사방으로 튄다.
                    var shard = Billboard(ProceduralFx.Shard, t.Center, color, 0.5f, s * 1f, s * 2.6f);
                    shard.SpinDegreesPerSecond = 240f;
                    Burst(t.Center, color, 10, 4f, 0.45f, upward: false);
                    break;
                case TriggerEffectType.Stun:
                    // 머리 위에서 별이 팡 터진다 (기절 지속 중의 빙글빙글 별은 EnemyStatusFx).
                    var star = Billboard(ProceduralFx.Star, t.Center + Vector3.up * (t.Height * 0.6f), color, 0.5f, s * 0.8f, s * 2f);
                    star.SpinDegreesPerSecond = 300f;
                    Billboard(ProceduralFx.Glow, t.Center, color * 0.7f, 0.3f, s * 1f, s * 2.4f);
                    break;
                case TriggerEffectType.Slow:
                    // 발밑으로 냉기가 번지고 차가운 입자가 천천히 가라앉는다.
                    GroundQuad(ProceduralFx.Glow, t.Ground, 0.05f, color * 0.8f, 0.6f, s * 0.8f, s * 2.4f);
                    GroundQuad(ProceduralFx.Rune, t.Ground, 0.07f, color * 0.7f, 0.6f, s * 1.6f, s * 2f).SpinDegreesPerSecond = -90f;
                    Burst(t.Center + Vector3.up * (t.Height * 0.4f), color, 8, 1.2f, 0.8f, upward: false, gravity: 0.6f);
                    break;
            }
        }

        // 확률 발동 고정 피해: 맞은 자리에서 섬광과 불티가 튄다.
        private void ImpactFlash(TargetInfo t, Color color, float power)
        {
            float s = Mathf.Max(t.Width, t.Height) * power;
            Billboard(ProceduralFx.Glow, t.Center, Color.Lerp(color, Color.white, 0.65f), 0.28f, s * 1f, s * 2.6f);
            Billboard(ProceduralFx.Ring, t.Center, color, 0.32f, s * 0.6f, s * 2.4f).FadeIn = 0.05f;
            Burst(t.Center, color, 12, 5f, 0.4f, upward: false);
        }

        // 단일 대상 액티브 고정 피해: 하늘에서 번개 줄기가 꽂히고 땅에 충격 고리가 남는다.
        private void LightningStrike(TargetInfo t, Color color)
        {
            var bright = Color.Lerp(color, Color.white, 0.5f);
            var top = t.Ground + new Vector3(Random.Range(-1f, 1f), 9f, Random.Range(-1f, 1f));
            Bolt(top, t.Center, bright, 0.42f, width: 0.55f, jitter: 0.6f);
            Bolt(top, t.Center, color, 0.42f, width: 1.4f, jitter: 0.6f); // 바깥 번짐
            float s = Mathf.Max(t.Width, t.Height);
            Billboard(ProceduralFx.Glow, t.Center, bright, 0.35f, s * 1f, s * 3f);
            GroundQuad(ProceduralFx.Ring, t.Ground, 0.08f, color, 0.5f, s * 0.6f, s * 3.4f).FadeIn = 0.04f;
            Burst(t.Center, color, 22, 6f, 0.5f, upward: false);
        }

        // 범위 액티브 고정 피해: 대상마다 차례로 폭발한다.
        private void Explosion(TargetInfo t, Color color, float delay)
        {
            float s = Mathf.Max(t.Width, t.Height);
            var core = Billboard(ProceduralFx.Glow, t.Center, Color.Lerp(color, Color.white, 0.6f), 0.4f, s * 0.8f, s * 3f);
            core.Delay = delay;
            var ring = Billboard(ProceduralFx.Ring, t.Center, Color.Lerp(color, Color.white, 0.25f), 0.4f, s * 0.4f, s * 2.8f);
            ring.Delay = delay;
            ring.FadeIn = 0.05f;
            var flame = Billboard(ProceduralFx.Spark, t.Center + Vector3.up * (t.Height * 0.3f), color * 0.8f, 0.6f, s * 0.8f, s * 1.6f);
            flame.Delay = delay;
            flame.Velocity = Vector3.up * 1.5f;
            Burst(t.Center, color, 12, 5f, 0.5f, upward: true, delay: delay);
        }

        // ---- 조각 만들기 ----

        private FxPiece GroundQuad(Texture2D texture, Vector3 at, float lift, Color color, float duration, float startSize, float endSize)
        {
            var piece = Quad("FxGround", texture, at + Vector3.up * lift, color, duration, startSize, endSize);
            piece.OnGround = true;
            return piece;
        }

        private FxPiece Billboard(Texture2D texture, Vector3 at, Color color, float duration, float startSize, float endSize)
        {
            // 대상 몸통 한가운데에 두면 몸에 반쯤 가려지므로 카메라 쪽으로 당겨서 앞에 그린다.
            var cam = Camera.main;
            if (cam != null) at += (cam.transform.position - at).normalized * BillboardPull;
            var piece = Quad("FxBillboard", texture, at, color, duration, startSize, endSize);
            piece.Billboard = true;
            return piece;
        }

        private FxPiece Quad(string name, Texture2D texture, Vector3 at, Color color, float duration, float startSize, float endSize, bool alpha = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            var collider = go.GetComponent<Collider>();
            if (collider != null) DestroyNow(collider);
            go.transform.SetParent(transform, false);
            go.transform.position = at;
            var cam = Camera.main;
            if (cam != null) go.transform.rotation = cam.transform.rotation;

            var renderer = go.GetComponent<MeshRenderer>();
            var material = alpha ? ProceduralFx.CreateAlphaMaterial(texture, color) : ProceduralFx.CreateAdditiveMaterial(texture, color);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var piece = go.AddComponent<FxPiece>();
            piece.AlphaFade = alpha;
            piece.Material = material;
            piece.Color = color;
            piece.Duration = duration;
            piece.StartScale = Vector3.one * startSize;
            piece.EndScale = Vector3.one * endSize;
            go.transform.localScale = piece.StartScale;
            return piece;
        }

        private FxPiece Bolt(Vector3 from, Vector3 to, Color color, float duration, float width, float jitter)
        {
            var go = new GameObject("FxBolt");
            go.transform.SetParent(transform, false);
            go.transform.position = to;
            var line = go.AddComponent<LineRenderer>();
            var material = ProceduralFx.CreateAdditiveMaterial(ProceduralFx.Beam, color, forParticles: true);
            line.sharedMaterial = material;
            line.useWorldSpace = true;
            line.widthMultiplier = width;
            line.widthCurve = new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.8f, 1f), new Keyframe(1f, 0.6f));
            line.textureMode = LineTextureMode.Stretch;
            line.alignment = LineAlignment.View;
            line.numCapVertices = 2;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.startColor = line.endColor = Color.white;
            FillBoltPoints(line, from, to, jitter);

            var piece = go.AddComponent<FxPiece>();
            piece.Material = material;
            piece.Color = color;
            piece.Duration = duration;
            piece.FadeIn = 0.04f;
            piece.Line = line;
            piece.LineFrom = from;
            piece.LineTo = to;
            piece.LineJitter = jitter;
            return piece;
        }

        /// <summary>from에서 to까지 지그재그로 꺾인 번개 꼭짓점을 새로 뽑는다 (양 끝은 고정).</summary>
        public static void FillBoltPoints(LineRenderer line, Vector3 from, Vector3 to, float jitter)
        {
            const int segments = 12;
            var dir = to - from;
            var side = Vector3.Cross(dir.normalized, Vector3.up);
            if (side.sqrMagnitude < 0.01f) side = Vector3.right;
            side.Normalize();
            var side2 = Vector3.Cross(dir.normalized, side).normalized;

            line.positionCount = segments + 1;
            for (int i = 0; i <= segments; i++)
            {
                float u = i / (float)segments;
                var p = from + dir * u;
                if (i > 0 && i < segments)
                {
                    float envelope = Mathf.Sin(u * Mathf.PI); // 가운데가 가장 크게 꺾인다
                    p += (side * Random.Range(-1f, 1f) + side2 * Random.Range(-0.5f, 0.5f)) * (jitter * envelope);
                }
                line.SetPosition(i, p);
            }
        }

        // 불티 터짐: 한 번에 count개를 뿌리고, 다 사라지면 파티클 시스템도 스스로 지워진다.
        private void Burst(Vector3 at, Color color, int count, float speed, float lifetime, bool upward,
            float gravity = 0f, float delay = 0f)
        {
            if (FxPiece.ActiveCount > MaxActivePieces) count = Mathf.Max(3, count / 3);

            var go = new GameObject("FxBurst");
            go.transform.SetParent(transform, false);
            go.transform.position = at;
            if (upward) go.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = false;
            main.duration = 0.1f;
            main.startDelay = delay;
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.6f, lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startColor = new ParticleSystem.MinMaxGradient(color, Color.Lerp(color, Color.white, 0.6f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            main.maxParticles = count;
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.playOnAwake = false;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            var shape = ps.shape;
            if (upward)
            {
                shape.shapeType = ParticleSystemShapeType.Cone;
                shape.angle = 25f;
                shape.radius = 0.3f;
            }
            else
            {
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.15f;
            }

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.15f));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = SharedParticleMaterial();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            ps.Play();
        }

        // 파티클은 입자 색(startColor)으로 물들이므로 머티리얼은 흰색 하나를 같이 쓴다.
        private static Material SharedParticleMaterial()
        {
            if (_particleMaterial == null)
                _particleMaterial = ProceduralFx.CreateAdditiveMaterial(ProceduralFx.Spark, Color.white, forParticles: true);
            return _particleMaterial;
        }

        private static void DestroyNow(Object obj)
        {
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }
    }
}
