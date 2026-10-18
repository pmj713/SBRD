using UnityEngine;
using MRD.Data;

namespace MRD.Game
{
    /// <summary>
    /// 전설/히든 유닛 발밑에 깔리는 오오라. 텍스처와 머티리얼은 전부 코드로 만든다 (외부 아트 없음).
    /// - 전설: 은은하게 숨쉬듯 밝아졌다 어두워지며 천천히 도는 금빛 고리 하나.
    /// - 히든: 빛나는 바닥 원 + 서로 반대로 도는 이중 룬 고리 + 위로 솟는 불티 + 유닛 주위를 도는 빛 구슬.
    /// 색은 CharacterData.auraColor (비어 있으면 등급 기본색).
    /// </summary>
    public class UnitAura : MonoBehaviour
    {
        private const float GroundOffset = 0.03f; // 바닥과 겹쳐 깜빡이지 않도록 살짝 띄운다
        private const float GlowSize = 1.8f;

        private static readonly Color LegendDefault = new Color(1f, 0.78f, 0.3f);
        private static readonly Color HiddenDefault = new Color(0.75f, 0.4f, 1f);

        private Transform _ring;
        private Transform _innerRune;
        private Transform _outerRune;
        private Transform _glow;
        private Transform _orbitRoot;
        private Material _ringMaterial;
        private Material _glowMaterial;
        private Color _color;
        private bool _isHidden;
        private float _time;

        /// <summary>전설/히든 유닛이면 오오라를 붙인다. 그 외 등급은 아무것도 하지 않는다.</summary>
        public static UnitAura AttachIfNeeded(Transform unit, CharacterData data)
        {
            if (data == null || (data.rarity != Rarity.Legend && data.rarity != Rarity.Hidden)) return null;

            var go = new GameObject("Aura");
            go.transform.SetParent(unit, false);
            var aura = go.AddComponent<UnitAura>();
            var color = data.auraColor.a > 0f ? data.auraColor : (data.rarity == Rarity.Hidden ? HiddenDefault : LegendDefault);
            aura.Build(data.rarity == Rarity.Hidden, color);
            return aura;
        }

        private void Build(bool isHidden, Color color)
        {
            _isHidden = isHidden;
            _color = color;

            // 유닛끼리 1.2 간격으로 붙어 서므로, 오오라가 옆 유닛까지 덮지 않도록 지름 2 안쪽으로 맞춘다.
            if (!isHidden)
            {
                _ringMaterial = CreateAdditiveMaterial(RingTexture, color * 0.9f);
                _ring = CreateGroundQuad("LegendRing", 1.4f, _ringMaterial, 0f);
                return;
            }

            _glowMaterial = CreateAdditiveMaterial(GlowTexture, color * 0.3f);
            _glow = CreateGroundQuad("HiddenGlow", GlowSize, _glowMaterial, 0f);
            _ringMaterial = CreateAdditiveMaterial(RingTexture, color);
            _ring = CreateGroundQuad("HiddenRing", 1.55f, _ringMaterial, 0.002f);
            var runeMaterial = CreateAdditiveMaterial(RuneTexture, Color.Lerp(color, Color.white, 0.35f) * 0.8f);
            _outerRune = CreateGroundQuad("HiddenRuneOuter", 2.0f, runeMaterial, 0.004f);
            _innerRune = CreateGroundQuad("HiddenRuneInner", 1.1f, runeMaterial, 0.006f);

            CreateRisingSparks(color);
            CreateOrbitingMotes(color);
        }

        private void Update()
        {
            _time += Time.deltaTime;

            if (!_isHidden)
            {
                // 전설: 2.5초 주기로 숨쉬듯 밝기가 변하고 천천히 돈다.
                float breathe = 0.65f + 0.35f * Mathf.Sin(_time * Mathf.PI * 2f / 2.5f);
                SetTint(_ringMaterial, _color * (0.9f * breathe));
                _ring.localRotation = Quaternion.Euler(90f, _time * 20f, 0f);
                return;
            }

            float pulse = 0.75f + 0.25f * Mathf.Sin(_time * Mathf.PI * 2f / 1.6f);
            SetTint(_ringMaterial, _color * pulse);
            SetTint(_glowMaterial, _color * (0.22f + 0.12f * pulse));
            _glow.localScale = Vector3.one * (GlowSize * (0.95f + 0.08f * pulse));
            _outerRune.localRotation = Quaternion.Euler(90f, _time * 35f, 0f);
            _innerRune.localRotation = Quaternion.Euler(90f, -_time * 60f, 0f);
            _ring.localRotation = Quaternion.Euler(90f, _time * 12f, 0f);
            if (_orbitRoot != null) _orbitRoot.localRotation = Quaternion.Euler(0f, _time * 90f, 0f);
        }

        // ---- 구성 요소 ----

        private Transform CreateGroundQuad(string name, float size, Material material, float extraHeight)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            var collider = quad.GetComponent<Collider>();
            if (collider != null) DestroyComponent(collider); // 선택 판정은 화면 좌표 기반이라 콜라이더가 필요 없다

            quad.transform.SetParent(transform, false);
            quad.transform.localPosition = new Vector3(0f, GroundOffset + extraHeight, 0f);
            quad.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // 바닥에 눕힌다
            quad.transform.localScale = Vector3.one * size;

            var renderer = quad.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return quad.transform;
        }

        // 발밑 원 둘레에서 불티가 피어올라 위로 흩어진다.
        private void CreateRisingSparks(Color color)
        {
            var go = new GameObject("HiddenSparks");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); // 방출 방향을 위로

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.duration = 2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.22f);
            main.startColor = new ParticleSystem.MinMaxGradient(color, Color.Lerp(color, Color.white, 0.6f));
            main.simulationSpace = ParticleSystemSimulationSpace.World; // 유닛이 움직이면 불티가 뒤에 남는다
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;      // 몸집이 큰 유닛은 오오라와 함께 불티 범위도 커진다
            main.maxParticles = 120;
            main.gravityModifier = -0.05f;

            var emission = ps.emission;
            emission.rateOverTime = 36f;

            // 원뿔(각도 거의 0)의 바닥 테두리에서 나와 축 방향(위)으로 곧게 올라간다.
            // (Circle 모양은 원의 평면 바깥쪽으로 퍼져서 불티가 옆으로 흩어진다)
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 6f;
            shape.radius = 0.7f;
            shape.radiusThickness = 0.3f;

            var colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = new ParticleSystem.MinMaxGradient(gradient);

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.2f));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = CreateAdditiveMaterial(SparkTexture, Color.white, forParticles: true);
            renderer.renderMode = ParticleSystemRenderMode.Billboard;

            ps.Play();
        }

        // 유닛 허리 높이에서 빛 구슬 세 개가 원을 그리며 돈다.
        private void CreateOrbitingMotes(Color color)
        {
            _orbitRoot = new GameObject("HiddenOrbit").transform;
            _orbitRoot.SetParent(transform, false);
            var moteMaterial = CreateAdditiveMaterial(SparkTexture, Color.Lerp(color, Color.white, 0.5f));
            for (int i = 0; i < 3; i++)
            {
                float angle = i * Mathf.PI * 2f / 3f;
                var mote = GameObject.CreatePrimitive(PrimitiveType.Quad);
                mote.name = "Mote" + i;
                var collider = mote.GetComponent<Collider>();
                if (collider != null) DestroyComponent(collider);
                mote.transform.SetParent(_orbitRoot, false);
                mote.transform.localPosition = new Vector3(Mathf.Cos(angle) * 0.75f, 0.55f + 0.15f * i, Mathf.Sin(angle) * 0.75f);
                mote.transform.localScale = Vector3.one * 0.4f;
                mote.AddComponent<FaceCamera>();
                var renderer = mote.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = moteMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        private static void DestroyComponent(Object obj)
        {
            if (Application.isPlaying) Destroy(obj);
            else DestroyImmediate(obj);
        }

        // ---- 머티리얼 / 텍스처 (코드 생성, 스킬 이펙트와 공용: ProceduralFx) ----

        private static Material CreateAdditiveMaterial(Texture2D texture, Color tint, bool forParticles = false) =>
            ProceduralFx.CreateAdditiveMaterial(texture, tint, forParticles);

        private static void SetTint(Material material, Color tint) => ProceduralFx.SetTint(material, tint);

        private static Texture2D RingTexture => ProceduralFx.Ring;
        private static Texture2D GlowTexture => ProceduralFx.Glow;
        private static Texture2D RuneTexture => ProceduralFx.Rune;
        private static Texture2D SparkTexture => ProceduralFx.Spark;
    }
}
