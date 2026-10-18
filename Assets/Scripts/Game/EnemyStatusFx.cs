using UnityEngine;
using MRD.Wave;

namespace MRD.Game
{
    /// <summary>
    /// 적에게 걸린 디버프를 지속되는 동안 계속 보여준다 (EnemyUnit 상태를 매 프레임 읽기만 한다).
    /// - 기절: 머리 위에서 노란 별 세 개가 빙글빙글 돈다.
    /// - 방어력 감소: 발밑에 보라색 파편 고리가 깜빡이며 돈다 (감소율이 클수록 진하다).
    /// - 둔화: 발밑에 청록색 냉기 룬 고리가 천천히 돈다.
    /// </summary>
    public class EnemyStatusFx : MonoBehaviour
    {
        private EnemyUnit _enemy;
        private Transform _stunRoot;
        private Transform[] _stars;
        private Transform _shred;
        private Transform _slow;
        private Material _starMaterial, _shredMaterial, _slowMaterial;
        private float _height = 1f, _width = 1f;
        private bool _built;
        private float _time;

        public bool StunVisible => _stunRoot != null && _stunRoot.gameObject.activeSelf;
        public bool ShredVisible => _shred != null && _shred.gameObject.activeSelf;
        public bool SlowVisible => _slow != null && _slow.gameObject.activeSelf;

        private void LateUpdate() => Tick(Time.deltaTime);

        /// <summary>상태에 맞춰 표식을 켜고 끄고 움직인다. (에디터 테스트에서는 직접 호출)</summary>
        public void Tick(float deltaTime)
        {
            if (_enemy == null) _enemy = GetComponent<EnemyUnit>();
            if (_enemy == null) return;
            if (!_built) Build();
            _time += deltaTime;

            bool alive = !_enemy.IsDead;
            bool stunned = alive && _enemy.IsStunned;
            float shred = alive ? _enemy.ArmorShredPercent : 0f;
            bool slowed = alive && _enemy.SpeedMultiplier < 0.999f;

            SetActive(_stunRoot, stunned);
            SetActive(_shred, shred > 0f);
            SetActive(_slow, slowed);

            var cam = Camera.main;
            var facing = cam != null ? cam.transform.rotation : Quaternion.identity;

            if (stunned)
            {
                _stunRoot.localPosition = new Vector3(0f, _height + 0.35f + 0.06f * Mathf.Sin(_time * 6f), 0f);
                float radius = _width * 0.55f;
                for (int i = 0; i < _stars.Length; i++)
                {
                    float a = _time * 4.5f + i * Mathf.PI * 2f / _stars.Length;
                    _stars[i].localPosition = new Vector3(Mathf.Cos(a) * radius, 0.08f * Mathf.Sin(a * 2f), Mathf.Sin(a) * radius);
                    _stars[i].rotation = facing * Quaternion.Euler(0f, 0f, _time * 220f + i * 40f);
                }
                ProceduralFx.SetTint(_starMaterial, SkillEffects.StunColor * (0.85f + 0.15f * Mathf.Sin(_time * 10f)));
            }

            if (shred > 0f)
            {
                float strength = Mathf.Lerp(0.45f, 1f, Mathf.Clamp01(shred / 60f));
                float pulse = 0.75f + 0.25f * Mathf.Sin(_time * 7f);
                ProceduralFx.SetTint(_shredMaterial, SkillEffects.ArmorShredColor * (strength * pulse));
                _shred.localRotation = Quaternion.Euler(90f, _time * 70f, 0f);
            }

            if (slowed)
            {
                float strength = Mathf.Lerp(0.5f, 1f, Mathf.Clamp01((1f - _enemy.SpeedMultiplier) / 0.5f));
                ProceduralFx.SetTint(_slowMaterial, SkillEffects.SlowColor * (strength * (0.8f + 0.2f * Mathf.Sin(_time * 3f))));
                _slow.localRotation = Quaternion.Euler(90f, -_time * 30f, 0f);
            }
        }

        private void Build()
        {
            _built = true;
            // 몬스터 큐브(또는 모델) 크기에 맞춰 표식 크기를 정한다. 부모 배율을 나눠서 로컬 크기로 쓴다.
            var renderer = GetComponentInChildren<Renderer>();
            float scale = Mathf.Max(0.01f, transform.lossyScale.y);
            if (renderer != null)
            {
                var b = renderer.bounds;
                _height = (b.max.y - transform.position.y) / scale;
                _width = Mathf.Max(b.size.x, b.size.z) / scale;
            }

            _starMaterial = ProceduralFx.CreateAdditiveMaterial(ProceduralFx.Star, SkillEffects.StunColor);
            _shredMaterial = ProceduralFx.CreateAdditiveMaterial(ProceduralFx.Shard, SkillEffects.ArmorShredColor);
            _slowMaterial = ProceduralFx.CreateAdditiveMaterial(ProceduralFx.Rune, SkillEffects.SlowColor);

            _stunRoot = new GameObject("StunStars").transform;
            _stunRoot.SetParent(transform, false);
            _stars = new Transform[3];
            for (int i = 0; i < _stars.Length; i++)
                _stars[i] = CreateQuad("Star" + i, _stunRoot, _starMaterial, Mathf.Max(0.5f, _width * 0.65f));

            // 몸통 바깥으로 살짝 삐져나오게 (몬스터에 가려도 테두리가 보이도록).
            _shred = CreateQuad("ArmorShredMark", transform, _shredMaterial, _width * 2.1f);
            _shred.localPosition = new Vector3(0f, 0.05f, 0f);
            _slow = CreateQuad("SlowMark", transform, _slowMaterial, _width * 2f);
            _slow.localPosition = new Vector3(0f, 0.07f, 0f);

            SetActive(_stunRoot, false);
            SetActive(_shred, false);
            SetActive(_slow, false);
        }

        private static Transform CreateQuad(string name, Transform parent, Material material, float size)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            var collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                if (Application.isPlaying) Destroy(collider);
                else DestroyImmediate(collider);
            }
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * size;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }

        private static void SetActive(Transform t, bool active)
        {
            if (t != null && t.gameObject.activeSelf != active) t.gameObject.SetActive(active);
        }

        private void OnDestroy()
        {
            DestroyMaterial(_starMaterial);
            DestroyMaterial(_shredMaterial);
            DestroyMaterial(_slowMaterial);
        }

        private static void DestroyMaterial(Material m)
        {
            if (m == null) return;
            if (Application.isPlaying) Destroy(m);
            else DestroyImmediate(m);
        }
    }
}
