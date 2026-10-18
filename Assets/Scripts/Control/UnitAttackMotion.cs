using System.Collections.Generic;
using UnityEngine;
using MRD.Data;

namespace MRD.Control
{
    /// <summary>
    /// 평타 동작. 공격이 실제로 들어갈 때(CombatManager.OnAttackPerformed) 대상 쪽으로 몸을 돌리고,
    /// 몸을 젖혀 힘을 모았다가(준비) 앞으로 덮치고(타격) 원래 자세로 돌아온다(회복).
    /// 모델마다 리그가 달라서 애니메이션 클립 대신 코드로 만든다: 걷기/대기 애니메이션과 다른 연출(오오라 숨쉬기,
    /// 날갯짓, 뱀 몸통)이 이번 프레임 자세를 다 쓴 뒤(늦은 실행 순서)에 몸통·뼈를 world 축 기준으로 조금 더 돌린다.
    /// 덧입힌 값은 다음 프레임 Update에서 먼저 걷어낸다: 그래야 Animator가 쓰지 않는 뼈를 다른 덧입히기 연출
    /// (CreatureIdleMotion 등)이 "새 기준 자세"로 착각해 공격 자세가 쌓이거나, 중간에 끊겼을 때 이상한 자세로 굳지 않는다.
    /// 공격 판정(피해)과는 무관한 연출이다.
    /// </summary>
    [DefaultExecutionOrder(200)]
    public class UnitAttackMotion : MonoBehaviour
    {
        private const float TurnDegreesPerSecond = 900f;
        private const float MinDuration = 0.28f;
        private const float MaxDuration = 0.55f;
        private const int SerpentChainLength = 12;
        /// <summary>동작 중 "타격" 순간 (진행도). 이때 OnStrike가 한 번 나간다.</summary>
        public const float StrikePoint = 0.36f;
        /// <summary>액티브 스킬 시전 동작 길이 (초). 평타보다 길고 크다.</summary>
        public const float SkillDuration = 0.9f;

        private class BoneState
        {
            public Transform bone;
            public Quaternion baseLocal;
            public Quaternion lastWritten;
            public bool hasWritten;
        }

        // 한 프레임 자세: 각도는 도, 거리는 몸길이 배율.
        private struct Pose
        {
            public float bodyPitch;   // + 고개 숙임(앞으로 덮침), - 몸을 젖힘/일어섬
            public float forward;
            public float up;
            public float head;        // + 숙임
            public float neck;
            public float legLeft;     // 앞다리(팔)를 앞으로 드는 각도
            public float legRight;
            public float kneeLeft;    // 든 앞발을 아래로 말아쥐는 각도
            public float kneeRight;
            public float wings;       // + 치켜듦
            public float rise;        // 뱀: 머리 치켜듦
            public float lunge;       // 뱀: 머리 앞으로 덮침
        }

        private UnitMover _mover;
        private Transform _visual;
        private AttackStyle _style;
        private SkillMotion _skillMotion = SkillMotion.None;
        private bool _isSkill;
        private float _length = 1f;
        private float _height = 1f;

        private BoneState _neck, _head, _legL, _legR, _kneeL, _kneeR, _wingL, _wingR;
        private Transform[] _serpentChain;
        private Vector3[] _serpentBase;
        private Vector3[] _serpentLastWritten;
        private bool _serpentWritten;
        private int[] _serpentWriteOrder;

        private Vector3 _visualBasePos, _visualLastPos;
        private Quaternion _visualBaseRot, _visualLastRot;
        private bool _visualWritten;

        private bool _playing;
        private float _time;
        private float _duration = 0.4f;
        private bool _leftSide;
        private Quaternion? _faceRotation;
        private bool _struck;

        /// <summary>타격 순간마다 한 번 (주작 날갯짓 파동처럼 동작에 맞춘 연출용).</summary>
        public event System.Action<UnitAttackMotion> OnStrike;

        public AttackStyle Style => _style;
        public SkillMotion SkillMotion => _skillMotion;
        /// <summary>지금 액티브 스킬 시전 동작 중인지.</summary>
        public bool IsCastingSkill => _playing && _isSkill;
        /// <summary>스킬 시전을 시작해서 내려치는 순간까지 걸리는 시간 (스킬 이펙트를 이 순간에 맞춰 터뜨린다). 시전 동작이 없으면 0.</summary>
        public float SkillStrikeDelay => _skillMotion == SkillMotion.None || _visual == null ? 0f : SkillDuration * StrikePoint;
        public bool IsPlaying => _playing;
        /// <summary>테스트용: 이번 공격 진행도 (0~1).</summary>
        public float Progress => _playing ? Mathf.Clamp01(_time / _duration) : 0f;

        public void Initialize(Transform visual, UnitMover mover, AttackStyle style, SkillMotion skillMotion = SkillMotion.Auto)
        {
            _visual = visual;
            _mover = mover;
            _leftSide = Random.value < 0.5f;

            var byName = new Dictionary<string, Transform>();
            if (visual != null)
                foreach (var t in visual.GetComponentsInChildren<Transform>())
                    if (!byName.ContainsKey(t.name)) byName[t.name] = t;

            _neck = Find(byName, "Neck");
            _head = Find(byName, "Head");
            _legL = Find(byName, "FrontLeft_Upper", "LeftArm", "UpperArmL");
            _legR = Find(byName, "FrontRight_Upper", "RightArm", "UpperArmR");
            _kneeL = Find(byName, "FrontLeft_Lower", "LeftForeArm", "LowerArmL");
            _kneeR = Find(byName, "FrontRight_Lower", "RightForeArm", "LowerArmR");
            _wingL = Find(byName, "WingL");
            _wingR = Find(byName, "WingR");

            if (byName.ContainsKey("Spine00"))
            {
                var chain = new List<Transform>();
                for (int i = 0; i < SerpentChainLength; i++)
                    if (byName.TryGetValue("Spine" + i.ToString("00"), out var b)) chain.Add(b);
                _serpentChain = chain.ToArray();
                _serpentBase = new Vector3[_serpentChain.Length];
                _serpentWriteOrder = new int[_serpentChain.Length];
                for (int i = 0; i < _serpentWriteOrder.Length; i++) _serpentWriteOrder[i] = i;
                var chainArray = _serpentChain;
                System.Array.Sort(_serpentWriteOrder, (a, b) => Depth(chainArray[a]).CompareTo(Depth(chainArray[b])));
                _serpentLastWritten = new Vector3[_serpentChain.Length];
            }

            _style = style != AttackStyle.Auto ? style : ResolveAuto(byName);
            // 뱀 척추가 없는 모델에 뱀 동작을 주면 아무것도 안 보이므로 물기로 대신한다.
            if ((_style == AttackStyle.Serpent || _style == AttackStyle.HeadLift) && _serpentChain == null) _style = AttackStyle.Bite;
            // 날갯짓은 날개 뼈(WingL), 없으면 팔을 날개로 쓰는 새 리그(주작: LeftArm)를 날개로 쓴다.
            // 머리 뼈가 따로 없는 뱀·용 리그는 맨 앞 척추 마디(Spine00)가 머리다.
            if (_head == null && _serpentChain != null && _serpentChain.Length > 0)
                _head = new BoneState { bone = _serpentChain[0] };
            if (_style == AttackStyle.WingBeat && _wingL == null)
            {
                _wingL = Find(byName, "LeftArm");
                _wingR = Find(byName, "RightArm");
                _legL = _legR = _kneeL = _kneeR = null;
            }

            _skillMotion = skillMotion != SkillMotion.Auto ? skillMotion : ResolveSkill(_style);

            if (visual != null)
            {
                var renderer = visual.GetComponentInChildren<Renderer>();
                if (renderer != null)
                {
                    var size = renderer.bounds.size;
                    _length = Mathf.Max(0.3f, Mathf.Max(size.x, size.z));
                    _height = Mathf.Max(0.3f, size.y);
                }
            }
        }

        private static int Depth(Transform t)
        {
            int depth = 0;
            for (var p = t.parent; p != null; p = p.parent) depth++;
            return depth;
        }

        private static SkillMotion ResolveSkill(AttackStyle style)
        {
            switch (style)
            {
                case AttackStyle.WingBeat:
                case AttackStyle.Dive: return SkillMotion.PhoenixRise;
                case AttackStyle.HeadLift:
                case AttackStyle.Serpent: return SkillMotion.DragonRoar;
                case AttackStyle.HeadThrust: return SkillMotion.ShellStomp;
                default: return SkillMotion.RoarPounce;
            }
        }

        private static AttackStyle ResolveAuto(Dictionary<string, Transform> byName)
        {
            if (byName.ContainsKey("Spine00")) return AttackStyle.Serpent;
            if (byName.ContainsKey("WingL")) return AttackStyle.Dive;
            if (byName.ContainsKey("UpperArmL")) return AttackStyle.Claw;
            return AttackStyle.Bite;
        }

        private static BoneState Find(Dictionary<string, Transform> byName, params string[] names)
        {
            foreach (var n in names)
                if (byName.TryGetValue(n, out var t)) return new BoneState { bone = t };
            return null;
        }

        /// <summary>공격 한 번. attackInterval(초)에 맞춰 동작 길이를 줄인다 (공속이 빨라도 다음 공격 전에 끝나게).</summary>
        public void Play(Vector3 targetPosition, float attackInterval)
        {
            if (_visual == null) return;
            if (_mover != null && _mover.IsMoving) return;
            if (_playing && _isSkill) return; // 스킬 시전 중엔 평타 동작이 끼어들지 않는다
            // 아직 타격 전이면 동작을 끊지 않는다 (공속이 아주 빠를 때 준비 자세만 반복하지 않도록).
            if (_playing && _time < _duration * 0.45f) return;

            var direction = targetPosition - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.0001f) _faceRotation = Quaternion.LookRotation(direction);

            _duration = Mathf.Clamp(attackInterval * 0.8f, MinDuration, MaxDuration);
            _time = 0f;
            _playing = true;
            _isSkill = false;
            _struck = false;
            _leftSide = !_leftSide; // 앞발은 번갈아 쓴다
        }

        /// <summary>
        /// 액티브 스킬 시전 동작. 평타 동작 중이어도 끊고 바로 시작한다. 시전 동작이 없는 유닛(None)이면 아무것도 하지 않는다.
        /// targetPosition이 있으면 그쪽으로 돌아선다.
        /// </summary>
        public void PlaySkill(Vector3? targetPosition)
        {
            if (_visual == null || _skillMotion == SkillMotion.None) return;
            if (_mover != null && _mover.IsMoving) return;

            if (targetPosition.HasValue)
            {
                var direction = targetPosition.Value - transform.position;
                direction.y = 0f;
                if (direction.sqrMagnitude > 0.0001f) _faceRotation = Quaternion.LookRotation(direction);
            }

            RestoreOffsets();
            _duration = SkillDuration;
            _time = 0f;
            _playing = true;
            _isSkill = true;
            _struck = false;
        }

        // Animator·다른 연출이 이번 프레임 자세를 쓰기 전에, 지난 프레임에 덧입힌 공격 자세를 걷어낸다.
        private void Update() => RestoreOffsets();

        private void LateUpdate() => Tick(Time.deltaTime);

        private void OnDisable()
        {
            RestoreOffsets();
            _playing = false;
            _isSkill = false;
            _faceRotation = null;
        }

        /// <summary>LateUpdate와 검증 코드에서 같은 계산을 쓴다.</summary>
        public void Tick(float deltaTime)
        {
            if (!_playing || _visual == null) return;

            if (_mover != null && _mover.IsMoving)
            {
                Finish(); // 이동 명령을 받으면 바로 끊고 걷기에 맡긴다
                return;
            }

            if (_faceRotation.HasValue)
            {
                transform.rotation = Quaternion.RotateTowards(transform.rotation, _faceRotation.Value, TurnDegreesPerSecond * deltaTime);
                if (Quaternion.Angle(transform.rotation, _faceRotation.Value) < 0.5f) _faceRotation = null;
            }

            RestoreOffsets(); // 에디터 검증처럼 Update 없이 Tick만 부를 때도 누적되지 않게
            _time += deltaTime;
            if (!_struck && _time >= _duration * StrikePoint)
            {
                _struck = true;
                if (!_isSkill) OnStrike?.Invoke(this); // 스킬은 스킬 이펙트가 따로 터진다
            }
            if (_time >= _duration)
            {
                Finish();
                return;
            }

            float progress = _time / _duration;
            ApplyPose(_isSkill ? EvaluateSkill(_skillMotion, progress) : Evaluate(_style, progress, _leftSide));
        }

        // 준비(wind)는 처음 28%에 걸쳐 차오르고 타격 직전에 풀린다. 타격(hit)은 28~42%에 빠르게 들어가 잠깐 버틴 뒤 서서히 돌아온다.
        private static Pose Evaluate(AttackStyle style, float t, bool leftSide)
        {
            float wind = Smooth(0f, 0.28f, t) * (1f - Smooth(0.3f, 0.45f, t));
            float hit = Smooth(0.28f, 0.42f, t) * (1f - Smooth(0.55f, 1f, t));
            var p = new Pose();
            float main, other;
            switch (style)
            {
                case AttackStyle.Claw:
                    p.bodyPitch = -14f * wind + 12f * hit;
                    p.forward = -0.05f * wind + 0.24f * hit;
                    p.head = -8f * wind + 18f * hit;
                    main = 85f * wind + 40f * hit;   // 높이 치켜들었다가 앞으로 내리친다
                    other = 10f * wind;
                    SetLegs(ref p, leftSide, main, other, 40f * wind + 25f * hit, 0f);
                    break;
                case AttackStyle.Pound:
                    p.bodyPitch = -22f * wind + 16f * hit;
                    p.up = 0.06f * wind - 0.03f * hit;
                    p.forward = -0.04f * wind + 0.14f * hit;
                    p.head = -10f * wind + 18f * hit;
                    p.legLeft = p.legRight = 100f * wind + 30f * hit; // 두 팔을 들었다가 앞쪽 땅을 내려찍는다
                    p.kneeLeft = p.kneeRight = 30f * wind + 15f * hit;
                    break;
                case AttackStyle.Rear:
                    p.bodyPitch = -24f * wind + 10f * hit;
                    p.forward = -0.08f * wind + 0.2f * hit;
                    p.head = -12f * wind + 24f * hit;
                    p.legLeft = p.legRight = 55f * wind + 15f * hit;
                    p.kneeLeft = p.kneeRight = 50f * wind + 10f * hit;
                    break;
                case AttackStyle.Dive:
                    p.bodyPitch = -14f * wind + 24f * hit;
                    p.forward = -0.08f * wind + 0.3f * hit;
                    p.up = 0.05f * wind - 0.05f * hit;
                    p.head = -20f * wind + 30f * hit;
                    p.wings = 55f * wind - 25f * hit;
                    break;
                case AttackStyle.HeadThrust:
                    p.bodyPitch = -6f * wind + 7f * hit;
                    p.forward = -0.05f * wind + 0.16f * hit;
                    p.neck = -18f * wind + 26f * hit;
                    p.head = -12f * wind + 26f * hit;
                    SetLegs(ref p, leftSide, 10f * wind, 0f, 0f, 0f);
                    break;
                case AttackStyle.Serpent:
                    p.rise = wind;
                    p.lunge = hit;
                    p.head = -25f * wind + 20f * hit;
                    break;
                case AttackStyle.Nip:
                    // 고개만 살짝 당겼다가 내밀며 문다 (몸통은 거의 그대로).
                    p.bodyPitch = 2f * hit;
                    p.forward = -0.015f * wind + 0.05f * hit;
                    p.neck = -4f * wind + 8f * hit;
                    p.head = -6f * wind + 14f * hit;
                    break;
                case AttackStyle.HeadLift:
                    // 고개를 살짝 들어 하늘을 본다 (번개를 부르는 동작). 덮치지 않는다.
                    float lift = Smooth(0f, 0.35f, t) * (1f - Smooth(0.6f, 1f, t));
                    p.rise = lift;
                    p.head = -32f * lift;
                    break;
                case AttackStyle.WingBeat:
                    // 날개를 치켜들었다가 힘차게 한 번 내려친다 (홰치기). 내려칠 때 몸이 살짝 떠오른다.
                    p.wings = 70f * wind - 45f * hit;
                    p.bodyPitch = -10f * wind + 6f * hit;
                    p.up = 0.04f * wind + 0.1f * hit;
                    p.head = -12f * wind + 10f * hit;
                    break;
                default: // Bite
                    p.bodyPitch = -10f * wind + 12f * hit;
                    p.forward = -0.06f * wind + 0.28f * hit;
                    p.neck = -8f * wind + 14f * hit;
                    p.head = -20f * wind + 34f * hit;
                    main = 15f * wind + 30f * hit;
                    SetLegs(ref p, leftSide, main, 0f, main * 0.5f, 0f);
                    break;
            }
            return p;
        }

        // 스킬: 평타보다 오래 힘을 모으고(0~30%) 크게 내려친 뒤(30~42%) 잠깐 버텼다가 돌아온다.
        private static Pose EvaluateSkill(SkillMotion motion, float t)
        {
            float charge = Smooth(0f, 0.3f, t) * (1f - Smooth(0.32f, 0.45f, t));
            float slam = Smooth(0.3f, 0.42f, t) * (1f - Smooth(0.62f, 1f, t));
            var p = new Pose();
            switch (motion)
            {
                case SkillMotion.PhoenixRise:
                    // 높이 떠올라 날개를 하늘로 활짝 펼쳤다가, 힘차게 내려치며 불꽃을 터뜨린다.
                    p.up = 0.25f * charge + 0.12f * slam;
                    p.wings = 80f * charge - 50f * slam;
                    p.bodyPitch = -18f * charge + 8f * slam;
                    p.head = -22f * charge + 12f * slam;
                    break;
                case SkillMotion.DragonRoar:
                    // 고개를 하늘 높이 치켜들고 포효한다 (번개가 떨어지는 동안 버틴다).
                    p.rise = 1.3f * charge + 1.1f * slam;
                    p.head = -40f * charge - 30f * slam;
                    break;
                case SkillMotion.ShellStomp:
                    // 몸을 들어 올렸다가 땅을 쿵 구르고, 고개를 쭉 내민다.
                    p.up = 0.1f * charge - 0.03f * slam;
                    p.bodyPitch = -10f * charge + 6f * slam;
                    p.legLeft = p.legRight = 35f * charge;
                    p.neck = -20f * charge + 25f * slam;
                    p.head = -10f * charge + 22f * slam;
                    break;
                default: // RoarPounce
                    // 앞발을 들고 일어서 포효했다가, 앞으로 내려찍는다.
                    p.bodyPitch = -22f * charge + 10f * slam;
                    p.forward = -0.06f * charge + 0.18f * slam;
                    p.up = 0.03f * charge;
                    p.legLeft = p.legRight = 60f * charge + 10f * slam;
                    p.kneeLeft = p.kneeRight = 40f * charge;
                    p.neck = -10f * charge + 10f * slam;
                    p.head = -25f * charge + 18f * slam;
                    break;
            }
            return p;
        }

        private static void SetLegs(ref Pose p, bool leftSide, float main, float other, float mainKnee, float otherKnee)
        {
            p.legLeft = leftSide ? main : other;
            p.legRight = leftSide ? other : main;
            p.kneeLeft = leftSide ? mainKnee : otherKnee;
            p.kneeRight = leftSide ? otherKnee : mainKnee;
        }

        private static float Smooth(float from, float to, float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(from, to, x));

        private void ApplyPose(Pose p)
        {
            // 몸통 전체: 앞으로 숙일 땐 앞발 쪽을, 젖힐 땐 뒷발 쪽을 축으로 돌린다 (날아다니는 동작은 몸 가운데).
            // 지난 프레임 덧입힌 값은 이미 걷어냈으므로 지금 값이 곧 이번 프레임 기준 자세다.
            _visualBasePos = _visual.localPosition;
            _visualBaseRot = _visual.localRotation;
            float half = _length * 0.5f;
            bool centerPivot = _isSkill
                ? _skillMotion == SkillMotion.PhoenixRise
                : _style == AttackStyle.Dive || _style == AttackStyle.WingBeat;
            var pivot = centerPivot
                ? new Vector3(0f, _visualBasePos.y + half * 0.3f, 0f)
                : new Vector3(0f, 0f, p.bodyPitch >= 0f ? half : -half);
            var pitch = Quaternion.AngleAxis(p.bodyPitch, Vector3.right);
            var moved = _visualBasePos + new Vector3(0f, p.up * _length, p.forward * _length);
            _visual.localPosition = pivot + pitch * (moved - pivot);
            _visual.localRotation = pitch * _visualBaseRot;
            _visualLastPos = _visual.localPosition;
            _visualLastRot = _visual.localRotation;
            _visualWritten = true;

            var right = transform.right;
            var forward = transform.forward;
            Apply(_neck, Quaternion.AngleAxis(p.neck, right));
            Apply(_head, Quaternion.AngleAxis(p.head, right));
            // 앞다리: 아래를 향한 다리를 앞으로 드는 방향이 오른쪽 축 기준 -각도, 발끝을 말아 내리는 방향이 +각도.
            Apply(_legL, Quaternion.AngleAxis(-p.legLeft, right));
            Apply(_legR, Quaternion.AngleAxis(-p.legRight, right));
            Apply(_kneeL, Quaternion.AngleAxis(p.kneeLeft, right));
            Apply(_kneeR, Quaternion.AngleAxis(p.kneeRight, right));
            // 날개: 왼쪽은 앞뒤 축 기준 -각도가 치켜듦, 오른쪽은 반대 (BirdFlightMotion과 같은 규칙).
            Apply(_wingL, Quaternion.AngleAxis(-p.wings, forward));
            Apply(_wingR, Quaternion.AngleAxis(p.wings, forward));

            if (_serpentChain != null && (p.rise > 0f || p.lunge > 0f))
            {
                // 청룡: 머리를 위로 들면서 살짝 뒤로 젖힌다.
                if (_isSkill ? _skillMotion == SkillMotion.DragonRoar : _style == AttackStyle.HeadLift)
                {
                    // 몸이 납작한 용은 높이보다 몸길이 기준으로 들어야 눈에 띈다.
                    float lift = Mathf.Max(_height * 0.6f, _length * 0.18f);
                    ApplySerpentOffset(Vector3.up * (p.rise * lift) - transform.forward * (p.rise * _length * 0.05f));
                }
                else ApplySerpent(p);
            }
        }

        // 뱀: 머리 쪽 마디일수록 크게 움직인다. 치켜들 땐 위·뒤로 움츠리고, 덮칠 땐 앞으로 쭉 뻗는다.
        private void ApplySerpent(Pose p)
        {
            var forward = transform.forward;
            float reach = _length * 0.22f;
            ApplySerpentOffset(forward * (p.lunge * reach - p.rise * reach * 0.3f) + Vector3.up * (p.rise * reach * 0.6f + p.lunge * reach * 0.1f));
        }

        private void ApplySerpentOffset(Vector3 offset)
        {
            // 마디가 부모-자식으로 이어져 있으면 부모를 옮길 때 자식도 따라 움직이므로,
            // 먼저 모든 기준 자리를 읽은 뒤 부모(얕은 마디)부터 차례로 쓴다.
            for (int i = 0; i < _serpentChain.Length; i++)
                if (_serpentChain[i] != null) _serpentBase[i] = _serpentChain[i].position;
            foreach (int i in _serpentWriteOrder)
            {
                if (_serpentChain[i] == null) continue;
                float w = Mathf.Pow(1f - i / (float)_serpentChain.Length, 1.5f);
                _serpentChain[i].position = _serpentBase[i] + offset * w;
            }
            for (int i = 0; i < _serpentChain.Length; i++)
                if (_serpentChain[i] != null) _serpentLastWritten[i] = _serpentChain[i].position;
            _serpentWritten = true;
        }

        private static void Apply(BoneState state, Quaternion worldOffset)
        {
            if (state == null || state.bone == null) return;
            var bone = state.bone;
            state.baseLocal = bone.localRotation; // 지난 프레임 덧입힌 값은 이미 걷어냈다
            var parentRotation = bone.parent != null ? bone.parent.rotation : Quaternion.identity;
            bone.localRotation = Quaternion.Inverse(parentRotation) * worldOffset * parentRotation * state.baseLocal;
            state.lastWritten = bone.localRotation;
            state.hasWritten = true;
        }

        private void Finish()
        {
            _playing = false;
            _isSkill = false;
            _faceRotation = null;
            RestoreOffsets();
        }

        // 지난번에 덧입힌 값을 걷어낸다. 그 사이 다른 코드(Animator 등)가 새로 쓴 값은 건드리지 않는다.
        private void RestoreOffsets()
        {
            if (_visualWritten && _visual != null && _visual.localPosition == _visualLastPos && _visual.localRotation == _visualLastRot)
            {
                _visual.localPosition = _visualBasePos;
                _visual.localRotation = _visualBaseRot;
            }
            _visualWritten = false;
            Restore(_neck);
            Restore(_head);
            Restore(_legL);
            Restore(_legR);
            Restore(_kneeL);
            Restore(_kneeR);
            Restore(_wingL);
            Restore(_wingR);
            if (_serpentChain != null && _serpentWritten)
            {
                var untouched = new bool[_serpentChain.Length];
                for (int i = 0; i < _serpentChain.Length; i++)
                    untouched[i] = _serpentChain[i] != null && (_serpentChain[i].position - _serpentLastWritten[i]).sqrMagnitude < 1e-8f;
                foreach (int i in _serpentWriteOrder)
                    if (untouched[i]) _serpentChain[i].position = _serpentBase[i];
                _serpentWritten = false;
            }
        }

        private static void Restore(BoneState state)
        {
            if (state == null || state.bone == null || !state.hasWritten) return;
            if (Quaternion.Angle(state.bone.localRotation, state.lastWritten) <= 0.01f) state.bone.localRotation = state.baseLocal;
            state.hasWritten = false;
        }
    }
}
