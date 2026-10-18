using System.Collections.Generic;
using UnityEngine;
using MRD.Data;

namespace MRD.Game
{
    /// <summary>
    /// 4신수 액티브 스킬 전용 대형 이펙트 (SkillData.activeVisual).
    /// - 주작 화염 폭풍: 사거리 전체에 불바다가 깔리고 불꽃 고리가 휘돌며, 불길이 소용돌이치며 치솟는다.
    /// - 청룡 거대 번개: 하늘 높이에서 굵은 번개가 세 번 내리꽂히고 곁가지가 갈라지며, 땅에 충격파와 그을음이 남는다.
    /// - 백호 얼음 영역: 사거리만큼 얼음판이 순식간에 깔리고 얼음 가시가 바깥으로 차례로 솟았다가, 기절이 풀릴 즈음 녹아 사라진다.
    /// - 현무 땅 갈라짐: 현무 발밑에서 바깥으로 금이 쩍쩍 뻗어 나가고, 금을 따라 바위판이 솟고 돌 조각이 튄다.
    /// </summary>
    public partial class SkillEffects
    {
        private static Material _alphaParticleMaterial;

        private void SpawnSignature(SkillData skill, TriggerEffectType type, float radius, Color color, Vector3 casterPos, List<TargetInfo> targets)
        {
            var ground = new Vector3(casterPos.x, 0f, casterPos.z);
            switch (skill.activeVisual)
            {
                case SkillVisual.Firestorm:
                    Firestorm(ground, Mathf.Max(radius, 3f), color, targets);
                    break;
                case SkillVisual.ThunderStrike:
                    foreach (var t in targets) ThunderStrike(t, color);
                    break;
                case SkillVisual.IceField:
                    float stun = skill.activeEffectType == TriggerEffectType.Stun ? skill.activeEffectValue : skill.debuffDuration;
                    IceField(ground, Mathf.Max(radius, 2f), color, targets, stun);
                    foreach (var t in targets) DebuffMark(type, t, color);
                    break;
                case SkillVisual.EarthCrack:
                    EarthCrack(ground, Mathf.Max(radius, 2f), color);
                    foreach (var t in targets) DebuffMark(type, t, color);
                    break;
            }
        }

        // ---- 주작: 화염 폭풍 ----

        private void Firestorm(Vector3 ground, float radius, Color color, List<TargetInfo> targets)
        {
            float r = radius * 1.15f;          // 사거리보다 조금 더 넓게 휘감는다
            float full = r * 2f / 0.82f;
            var hot = Color.Lerp(color, new Color(1f, 0.85f, 0.35f), 0.55f);

            // 바닥 불바다 (바깥 붉은 기운 + 가운데 뜨거운 노란 기운)
            var sea = GroundQuad(ProceduralFx.Glow, ground, 0.05f, color * 0.6f, 1.9f, full * 0.4f, full * 1.05f);
            sea.ScaleTime = 0.2f; sea.FadeIn = 0.06f; sea.HoldUntil = 0.6f;
            var core = GroundQuad(ProceduralFx.Glow, ground, 0.06f, hot * 0.55f, 1.4f, full * 0.2f, full * 0.6f);
            core.ScaleTime = 0.3f; core.HoldUntil = 0.4f;

            // 서로 반대로 휘도는 불꽃 고리 세 겹 + 룬 고리
            for (int i = 0; i < 3; i++)
            {
                var ring = GroundQuad(ProceduralFx.Ring, ground, 0.08f + 0.01f * i, (i == 0 ? hot : color) * 0.95f, 1.5f + 0.2f * i,
                    full * 0.15f, full * (0.7f + 0.15f * i));
                ring.SpinDegreesPerSecond = (i % 2 == 0 ? 1f : -1f) * (140f + 60f * i);
                ring.FadeIn = 0.05f; ring.HoldUntil = 0.5f; ring.ScaleTime = 0.35f; ring.Delay = 0.06f * i;
            }
            var rune = GroundQuad(ProceduralFx.Rune, ground, 0.11f, hot * 0.8f, 1.6f, full * 0.5f, full * 0.95f);
            rune.SpinDegreesPerSecond = 220f; rune.HoldUntil = 0.5f; rune.ScaleTime = 0.3f;

            // 가운데 치솟는 불기둥 빛
            var pillar = Billboard(ProceduralFx.Glow, ground + Vector3.up * (r * 0.45f), hot * 0.9f, 1.2f, r * 0.6f, r * 2.2f);
            pillar.HoldUntil = 0.35f; pillar.FadeIn = 0.08f;

            // 소용돌이치며 치솟는 불길 (사거리 원판 전체에서 위로, 가운데를 축으로 휘돈다)
            float scale = r / 5f;
            var flames = Emitter(ground + Vector3.up * 0.1f, Quaternion.Euler(-90f, 0f, 0f), 1.1f, 380f * scale,
                new Vector2(0.7f, 1.4f), new Vector2(2f * scale, 6f * scale), new Vector2(0.7f * scale, 2.0f * scale),
                hot, color, r * 0.95f, 8f, alpha: false, gravity: -0.15f, max: 900);
            var orbit = flames.velocityOverLifetime;
            orbit.enabled = true;
            orbit.space = ParticleSystemSimulationSpace.Local;
            orbit.orbitalZ = new ParticleSystem.MinMaxCurve(2.2f);
            orbit.radial = new ParticleSystem.MinMaxCurve(-0.6f * scale);

            // 흩날리는 불티
            Emitter(ground + Vector3.up * 0.2f, Quaternion.Euler(-90f, 0f, 0f), 1.0f, 160f * scale,
                new Vector2(0.8f, 1.6f), new Vector2(5f * scale, 10f * scale), new Vector2(0.12f, 0.3f),
                new Color(1f, 0.9f, 0.5f), hot, r * 0.8f, 20f, alpha: false, gravity: -0.1f, max: 400);

            for (int i = 0; i < targets.Count; i++)
                Explosion(targets[i], color, delay: 0.1f + 0.05f * i);
        }

        // ---- 청룡: 거대 번개 ----

        private void ThunderStrike(TargetInfo t, Color color)
        {
            var bright = Color.Lerp(color, Color.white, 0.6f);
            var impact = t.Center;
            var groundPos = new Vector3(t.Ground.x, 0f, t.Ground.z);
            // 번개 시작점은 화면 위쪽 밖이 되도록 높게 잡되, 카메라보다는 낮게 둔다 (카메라를 지나치면 줄기가 화면을 덮는다).
            float height = 22f;
            var cam = Camera.main;
            if (cam != null) height = Mathf.Clamp(cam.transform.position.y - groundPos.y - 4f, 8f, 22f);
            var top = groundPos + new Vector3(Random.Range(-2f, 2f), height, Random.Range(1f, 3f)); // 카메라 반대쪽으로 살짝 기울인다
            float[] strikes = { 0f, 0.14f, 0.32f }; // 세 번 연달아 내리꽂는다

            foreach (float d in strikes)
            {
                Bolt(top, impact, bright, 0.24f, width: 2f, jitter: 2.6f).Delay = d;       // 하얗게 타는 심
                Bolt(top, impact, color, 0.3f, width: 7.5f, jitter: 2.6f).Delay = d;       // 굵은 번짐
                for (int b = 0; b < 3; b++)
                {
                    // 곁가지: 줄기 중간에서 비스듬히 아래로 갈라진다.
                    var from = Vector3.Lerp(top, impact, Random.Range(0.2f, 0.7f));
                    var side = Random.insideUnitCircle.normalized * Random.Range(3f, 7f);
                    var to = from + new Vector3(side.x, -Random.Range(4f, 9f), side.y);
                    Bolt(from, to, color, 0.2f, width: 1.3f, jitter: 1.4f).Delay = d;
                }
                var flash = Billboard(ProceduralFx.Glow, impact + Vector3.up * 1.5f, bright, 0.35f, 4f, 9f);
                flash.FadeIn = 0.03f; flash.Delay = d;
                var lit = GroundQuad(ProceduralFx.Glow, groundPos, 0.05f, bright * 0.8f, 0.4f, 6f, 18f); // 번개 빛에 땅이 환해진다
                lit.FadeIn = 0.03f; lit.Delay = d;
                var ring = GroundQuad(ProceduralFx.Ring, groundPos, 0.08f, bright, 0.6f, 1.5f, 16f);
                ring.FadeIn = 0.03f; ring.Delay = d;
            }

            // 땅에 남는 전기 기운과 그을음
            var charge = GroundQuad(ProceduralFx.Glow, groundPos, 0.05f, color * 0.7f, 1.2f, 4f, 13f);
            charge.HoldUntil = 0.3f; charge.ScaleTime = 0.2f;
            var scorch = Quad("FxScorch", ProceduralFx.Glow, groundPos + Vector3.up * 0.03f, new Color(0.03f, 0.04f, 0.08f, 0.75f), 2.8f, 3f, 8f, alpha: true);
            scorch.OnGround = true; scorch.ScaleTime = 0.1f; scorch.FadeIn = 0.02f; scorch.HoldUntil = 0.55f;

            Burst(impact, bright, 60, 18f, 0.7f, upward: false);
            Burst(groundPos + Vector3.up * 0.2f, color, 30, 9f, 0.8f, upward: true, gravity: 1f, delay: 0.14f);
        }

        // ---- 백호: 얼음 영역 ----

        private void IceField(Vector3 ground, float radius, Color color, List<TargetInfo> targets, float stunSeconds)
        {
            float life = Mathf.Clamp(stunSeconds + 0.8f, 2.2f, 4.5f);
            radius *= 1.35f;                         // 기절 범위(사거리)보다 넓게 얼어붙는다
            float full = radius * 2f / 0.9f;
            float grow = 0.25f / life;               // 0.25초 만에 사거리 끝까지 얼어붙는다
            float melt = 1f - 0.7f / life;           // 마지막 0.7초 동안 녹는다
            var ice = new Color(0.78f, 0.94f, 1f, 0.85f);
            var bright = Color.Lerp(color, Color.white, 0.5f);

            var frost = Quad("FxIceField", ProceduralFx.Frost, ground + Vector3.up * 0.04f, ice, life, full * 0.2f, full, alpha: true);
            frost.OnGround = true; frost.ScaleTime = grow; frost.FadeIn = 0.02f; frost.HoldUntil = melt;
            var shimmer = GroundQuad(ProceduralFx.Frost, ground, 0.05f, color * 0.45f, life, full * 0.2f, full);
            shimmer.ScaleTime = grow; shimmer.FadeIn = 0.02f; shimmer.HoldUntil = melt;
            var rim = GroundQuad(ProceduralFx.Ring, ground, 0.07f, bright, 0.6f, full * 0.15f, full * 1.0f);
            rim.FadeIn = 0.04f;
            var rune = GroundQuad(ProceduralFx.Rune, ground, 0.06f, color * 0.5f, life, full * 0.85f, full * 0.9f);
            rune.SpinDegreesPerSecond = 12f; rune.ScaleTime = grow; rune.HoldUntil = melt;

            // 얼음 가시: 바깥쪽에 더 많이, 가운데에서 바깥으로 차례로 솟는다. 맞은 적 발밑에도 큰 가시를 하나씩 세운다.
            float sizeScale = radius / 3.5f;
            int count = Mathf.Clamp(Mathf.RoundToInt(radius * 8f), 18, 44);
            var iceMaterialColor = new Color(0.7f, 0.9f, 1f, 0.8f);
            for (int i = 0; i < count; i++)
            {
                float a = Random.Range(0f, Mathf.PI * 2f);
                float d = radius * Mathf.Lerp(0.25f, 0.95f, Mathf.Sqrt(Random.value));
                var pos = ground + new Vector3(Mathf.Cos(a) * d, 0f, Mathf.Sin(a) * d);
                IceSpike(pos, ground, Random.Range(0.9f, 2.1f) * sizeScale, iceMaterialColor, life, grow, melt, delay: d / radius * 0.18f);
            }
            foreach (var t in targets)
                IceSpike(new Vector3(t.Ground.x, 0f, t.Ground.z), ground, 2.6f * sizeScale, iceMaterialColor, life, grow, melt, delay: 0.05f);

            // 낮게 깔리는 냉기와 반짝이는 서리
            Emitter(ground + Vector3.up * 0.15f, Quaternion.Euler(-90f, 0f, 0f), life * 0.7f, 70f * sizeScale,
                new Vector2(1.2f, 2f), new Vector2(0.2f, 0.6f), new Vector2(1.2f * sizeScale, 2.6f * sizeScale),
                new Color(0.85f, 0.95f, 1f, 0.35f), new Color(0.6f, 0.85f, 1f, 0.25f), radius * 0.9f, 30f, alpha: true, max: 300);
            Emitter(ground + Vector3.up * 0.3f, Quaternion.Euler(-90f, 0f, 0f), life * 0.8f, 60f * sizeScale,
                new Vector2(0.4f, 0.9f), new Vector2(0.3f, 1.2f), new Vector2(0.15f, 0.35f),
                Color.white, bright, radius * 0.95f, 10f, alpha: false, max: 200);
        }

        private void IceSpike(Vector3 pos, Vector3 center, float height, Color iceColor, float life, float grow, float melt, float delay)
        {
            var go = new GameObject("FxIceSpike");
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            // 가운데에서 바깥쪽으로 비스듬히 기울어 솟는다.
            var outward = pos - center;
            outward.y = 0f;
            var tiltAxis = outward.sqrMagnitude > 0.0001f ? Vector3.Cross(Vector3.up, outward.normalized) : Vector3.right;
            go.transform.rotation = Quaternion.AngleAxis(Random.Range(12f, 32f), tiltAxis) * Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

            go.AddComponent<MeshFilter>().sharedMesh = ProceduralFx.Spike;
            var renderer = go.AddComponent<MeshRenderer>();
            var material = ProceduralFx.CreateAlphaMaterial(null, iceColor, lit: true);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.85f);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            float width = height * 0.45f;
            var piece = go.AddComponent<FxPiece>();
            piece.Material = material;
            piece.AlphaFade = true;
            piece.Color = iceColor;
            piece.Duration = life;
            piece.Delay = delay;
            piece.StartScale = new Vector3(width * 0.6f, 0.01f, width * 0.6f);
            piece.EndScale = new Vector3(width, height, width);
            piece.ScaleTime = Mathf.Max(0.02f, grow * 0.6f);
            piece.FadeIn = 0.01f;
            piece.HoldUntil = melt;
            go.transform.localScale = piece.StartScale;
        }

        // ---- 현무: 땅 갈라짐 ----

        private void EarthCrack(Vector3 ground, float radius, Color color)
        {
            const float life = 2.8f;
            radius *= 1.6f;                          // 현무 몸집 밖으로 멀리까지 쩍쩍 갈라진다
            float full = radius * 2f / 0.94f;       // 금이 텍스처 반지름의 94%까지 뻗어 있다
            float yaw = Random.Range(0f, 360f);
            float spread = 0.4f / life;              // 0.4초 동안 금이 바깥으로 쩍쩍 뻗어 나간다

            var dark = Quad("FxCrack", ProceduralFx.Crack, ground + Vector3.up * 0.035f, new Color(0.1f, 0.07f, 0.04f, 0.95f), life, full * 0.12f, full, alpha: true);
            dark.OnGround = true; dark.RandomYaw = false; dark.Yaw = yaw;
            dark.ScaleTime = spread; dark.FadeIn = 0.01f; dark.HoldUntil = 0.75f;
            // 금 속에서 기운이 빛나다가 먼저 사그라든다.
            var glow = GroundQuad(ProceduralFx.Crack, ground, 0.045f, Color.Lerp(color, Color.white, 0.2f) * 1.6f, 1.6f, full * 0.12f, full);
            glow.RandomYaw = false; glow.Yaw = yaw;
            glow.ScaleTime = spread * life / 1.5f; glow.FadeIn = 0.02f; glow.HoldUntil = 0.35f;

            var flash = GroundQuad(ProceduralFx.Glow, ground, 0.05f, color * 0.5f, 0.6f, 1f, full * 0.5f);
            flash.FadeIn = 0.03f;
            var dustRing = GroundQuad(ProceduralFx.Ring, ground, 0.07f, new Color(0.55f, 0.45f, 0.3f) * 0.6f, 0.8f, full * 0.2f, full * 1.1f);
            dustRing.FadeIn = 0.04f;

            // 금을 따라 바위판이 솟고 돌 조각이 튄다 (금이 그 자리에 닿을 때 맞춰서).
            float sizeScale = radius / 4f;
            var rock = new Color(0.36f, 0.3f, 0.24f, 1f);
            var rot = Quaternion.Euler(0f, yaw, 0f);
            foreach (float a in ProceduralFx.CrackAngles)
            {
                var dir = rot * new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                float slabDist = radius * Random.Range(0.45f, 0.7f);
                RockSlab(ground + dir * slabDist, dir, sizeScale, rock, life, delay: slabDist / radius * 0.4f);
                for (int k = 0; k < 4; k++)
                {
                    float d = radius * Random.Range(0.2f, 0.95f);
                    RockChunk(ground + dir * d, dir, sizeScale, rock, delay: d / radius * 0.4f);
                }
            }

            // 흙먼지
            Emitter(ground + Vector3.up * 0.1f, Quaternion.Euler(-90f, 0f, 0f), 0.5f, 120f * sizeScale,
                new Vector2(0.8f, 1.5f), new Vector2(1f, 3f), new Vector2(1f * sizeScale, 2.2f * sizeScale),
                new Color(0.55f, 0.46f, 0.34f, 0.45f), new Color(0.4f, 0.34f, 0.26f, 0.3f), radius * 0.9f, 45f, alpha: true, max: 250);
        }

        private void RockSlab(Vector3 pos, Vector3 outward, float sizeScale, Color rockColor, float life, float delay)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "FxRockSlab";
            var collider = go.GetComponent<Collider>();
            if (collider != null) DestroyNow(collider);
            go.transform.SetParent(transform, false);
            go.transform.position = pos;
            // 금 방향을 따라 눕고, 바깥쪽으로 비스듬히 들려 솟는다.
            go.transform.rotation = Quaternion.LookRotation(outward, Vector3.up) * Quaternion.Euler(-Random.Range(25f, 45f), 0f, Random.Range(-10f, 10f));

            var renderer = go.GetComponent<MeshRenderer>();
            var material = ProceduralFx.CreateAlphaMaterial(null, rockColor, lit: true);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var size = new Vector3(Random.Range(0.9f, 1.3f), Random.Range(0.35f, 0.55f), Random.Range(1.3f, 2f)) * sizeScale;
            var piece = go.AddComponent<FxPiece>();
            piece.Material = material;
            piece.AlphaFade = true;
            piece.Color = rockColor;
            piece.Duration = life * 0.85f;
            piece.Delay = delay;
            piece.StartScale = new Vector3(size.x, size.y, 0.05f);
            piece.EndScale = size;
            piece.ScaleTime = 0.06f;
            piece.FadeIn = 0.01f;
            piece.HoldUntil = 0.8f;
            go.transform.localScale = piece.StartScale;
        }

        private void RockChunk(Vector3 pos, Vector3 outward, float sizeScale, Color rockColor, float delay)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "FxRock";
            var collider = go.GetComponent<Collider>();
            if (collider != null) DestroyNow(collider);
            go.transform.SetParent(transform, false);
            go.transform.position = pos + Vector3.up * 0.1f;
            go.transform.rotation = Random.rotation;

            var renderer = go.GetComponent<MeshRenderer>();
            var shade = rockColor * Random.Range(0.8f, 1.15f);
            shade.a = 1f;
            var material = ProceduralFx.CreateAlphaMaterial(null, shade, lit: true);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            float s = Random.Range(0.25f, 0.6f) * sizeScale;
            var piece = go.AddComponent<FxPiece>();
            piece.Material = material;
            piece.AlphaFade = true;
            piece.Color = shade;
            piece.Duration = 0.95f;
            piece.Delay = delay;
            piece.StartScale = piece.EndScale = new Vector3(s, s * Random.Range(0.6f, 1f), s * Random.Range(0.7f, 1.2f));
            piece.FadeIn = 0.01f;
            piece.HoldUntil = 0.75f;
            piece.Velocity = Vector3.up * Random.Range(4f, 7.5f) * Mathf.Sqrt(sizeScale) + outward * Random.Range(0.8f, 2.2f);
            piece.Acceleration = new Vector3(0f, -18f, 0f);
            piece.AngularVelocity = Random.insideUnitSphere * 400f;
            go.transform.localScale = piece.StartScale;
        }

        // ---- 공용: 일정 시간 동안 계속 뿜는 파티클 ----

        /// <summary>
        /// emitSeconds 동안 초당 rate개를 원뿔(바닥 원 반지름 coneRadius, 퍼짐 coneAngle) 모양으로 뿜는다. 다 사라지면 스스로 지워진다.
        /// alpha면 빛나지 않는 반투명(흙먼지, 냉기), 아니면 빛나는 가산(불길, 불티).
        /// </summary>
        private ParticleSystem Emitter(Vector3 at, Quaternion rotation, float emitSeconds, float rate, Vector2 lifetime, Vector2 speed,
            Vector2 size, Color from, Color to, float coneRadius, float coneAngle, bool alpha, float gravity = 0f, int max = 500)
        {
            var go = new GameObject("FxEmitter");
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(at, rotation);

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = false;
            main.duration = Mathf.Max(0.05f, emitSeconds);
            main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime.x, lifetime.y);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
            main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(from, to);
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.gravityModifier = gravity;
            main.maxParticles = max;
            main.stopAction = ParticleSystemStopAction.Destroy;
            main.playOnAwake = false;

            var emission = ps.emission;
            emission.rateOverTime = rate;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = coneAngle;
            shape.radius = Mathf.Max(0.05f, coneRadius);
            shape.radiusThickness = 1f;

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.5f), new Keyframe(0.4f, 1f), new Keyframe(1f, 0.6f)));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = alpha ? SharedAlphaParticleMaterial() : SharedParticleMaterial();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            ps.Play();
            return ps;
        }

        private static Material SharedAlphaParticleMaterial()
        {
            if (_alphaParticleMaterial == null)
                _alphaParticleMaterial = ProceduralFx.CreateAlphaMaterial(ProceduralFx.Glow, Color.white, forParticles: true);
            return _alphaParticleMaterial;
        }
    }
}
