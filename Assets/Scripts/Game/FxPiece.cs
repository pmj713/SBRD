using UnityEngine;

namespace MRD.Game
{
    /// <summary>
    /// 스킬 이펙트 한 조각 (빛 번쩍임, 퍼지는 고리, 번개 줄기, 얼음 가시, 튀는 돌 등). 정해진 시간 동안 크기·밝기가 변하다가 스스로 사라진다.
    /// 머티리얼은 조각마다 따로 만들어 밝기를 바꾸고, 사라질 때 같이 지운다.
    /// </summary>
    public class FxPiece : MonoBehaviour
    {
        public float Duration = 0.4f;
        public float Delay;                 // 이 시간만큼 숨어 있다가 시작 (순차 연출용)
        public Vector3 StartScale = Vector3.one;
        public Vector3 EndScale = Vector3.one;
        [Tooltip("전체 시간 중 크기가 EndScale까지 자라는 구간 비율 (1이면 끝까지 천천히 자란다)")]
        public float ScaleTime = 1f;
        public Color Color = Color.white;
        [Tooltip("전체 시간 중 밝아지는 구간 비율")]
        public float FadeIn = 0.12f;
        [Tooltip("이 비율까지는 최대 밝기로 버틴다 (그 뒤로 서서히 사라진다). FadeIn보다 작으면 버티지 않는다.")]
        public float HoldUntil;
        [Tooltip("반투명(알파 블렌드) 머티리얼이면 켠다: 밝기 대신 투명도로 사라진다 (얼음, 땅 갈라짐처럼 빛나지 않는 것).")]
        public bool AlphaFade;
        public Vector3 Velocity;            // 초당 이동 (월드)
        public Vector3 Acceleration;        // 초당 속도 변화 (튀는 돌의 중력 등)
        public Vector3 AngularVelocity;     // 초당 회전 (도, 월드 축) - 바닥/카메라 정렬 조각이 아닐 때만
        public bool OnGround;               // 바닥에 눕힌 평면이면 true (Y축으로 돌린다)
        public bool RandomYaw = true;       // 바닥 평면의 시작 방향을 무작위로 (false면 Yaw 사용)
        public float Yaw;
        public bool Billboard;              // 카메라를 바라보는 평면이면 true (돌리기는 화면 기준)
        public float SpinDegreesPerSecond;
        public Material Material;
        public LineRenderer Line;           // 번개 줄기면 일정 간격으로 꺾임을 새로 뽑아 지직거리게 한다
        public Vector3 LineFrom, LineTo;
        public float LineJitter;

        private float _time;
        private float _spinBase = -1f;
        private float _nextJitter;
        private Renderer _renderer;
        private bool _counted;

        /// <summary>지금 화면에 살아 있는 조각 수 (너무 많이 쌓이면 SkillEffects가 새 이펙트를 줄인다).</summary>
        public static int ActiveCount { get; private set; }

        private void Awake()
        {
            ActiveCount++;
            _counted = true;
        }

        private void OnDestroy()
        {
            if (_counted) ActiveCount--;
            if (Material == null) return;
            if (Application.isPlaying) Destroy(Material);
            else DestroyImmediate(Material);
        }

        private void Start() => Apply(); // 첫 프레임부터 올바른 크기/밝기로 그린다

        // 카메라 이동(Update) 뒤에 방향을 맞추도록 LateUpdate에서 돌린다.
        private void LateUpdate() => Tick(Time.deltaTime);

        /// <summary>시간을 흘린다. 끝나면 스스로 지운다. (에디터 테스트에서는 직접 호출)</summary>
        public void Tick(float deltaTime)
        {
            _time += deltaTime;
            if (_time - Delay >= Duration)
            {
                if (Application.isPlaying) Destroy(gameObject);
                else DestroyImmediate(gameObject);
                return;
            }
            if (_time >= Delay)
            {
                Velocity += Acceleration * deltaTime;
                transform.position += Velocity * deltaTime;
                if (!OnGround && !Billboard && AngularVelocity != Vector3.zero)
                    transform.rotation = Quaternion.Euler(AngularVelocity * deltaTime) * transform.rotation;
            }
            Apply();
        }

        private void Apply()
        {
            if (_renderer == null) _renderer = GetComponent<Renderer>();
            if (_spinBase < 0f) _spinBase = RandomYaw ? Random.Range(0f, 360f) : Yaw;

            float local = _time - Delay;
            if (_renderer != null) _renderer.enabled = local >= 0f;
            if (local < 0f) return;

            float p = Mathf.Clamp01(local / Mathf.Max(0.0001f, Duration));
            float sp = Mathf.Clamp01(p / Mathf.Clamp(ScaleTime, 0.01f, 1f));
            float eased = 1f - (1f - sp) * (1f - sp); // 처음에 빠르게 퍼지고 끝에서 느려진다
            transform.localScale = Vector3.LerpUnclamped(StartScale, EndScale, eased);

            float fadeIn = Mathf.Clamp(FadeIn, 0.001f, 0.99f);
            float fadeStart = Mathf.Clamp(Mathf.Max(fadeIn, HoldUntil), fadeIn, 0.999f);
            float alpha = p < fadeIn ? p / fadeIn : p < fadeStart ? 1f : 1f - (p - fadeStart) / (1f - fadeStart);
            alpha = Mathf.Clamp01(alpha);
            float smooth = alpha * alpha * (3f - 2f * alpha); // 부드러운 감쇠
            if (AlphaFade) ProceduralFx.SetTintAlpha(Material, Color, smooth);
            else ProceduralFx.SetTint(Material, Color * smooth);

            if (OnGround)
                transform.rotation = Quaternion.Euler(90f, _spinBase + SpinDegreesPerSecond * local, 0f);
            else if (Billboard)
            {
                var cam = Camera.main;
                var facing = cam != null ? cam.transform.rotation : transform.rotation;
                transform.rotation = facing * Quaternion.Euler(0f, 0f, _spinBase + SpinDegreesPerSecond * local);
            }

            if (Line != null && local >= _nextJitter)
            {
                _nextJitter = local + 0.045f;
                SkillEffects.FillBoltPoints(Line, LineFrom, LineTo, LineJitter);
            }
        }
    }
}
