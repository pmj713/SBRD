using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using MRD.Data;

namespace MRD.EditorTools
{
    /// <summary>
    /// 지상 유닛의 걷기 애니메이션과 실제 이동 속도를 맞추는 도구 (발 미끄러짐 제거).
    /// 1) 걷기 클립에서 땅을 디딘 발이 뒤로 밀리는 속도(보폭 속도)를 잰다.
    /// 2) 그대로 맞추면 다리가 너무 빨리 움직이는 유닛은, 다리 스윙 폭을 키운 클립(*_Stride.anim)을 새로 만든다.
    /// 3) 잰 보폭 속도를 CharacterData.walkGroundSpeed에 넣는다 -> 실행 중 UnitAnimatorSync가 재생 속도를 이동 속도에 맞춘다.
    /// Walk 상태의 재생 방향(역재생 -1 등)은 그대로 두고 그 방향 기준으로 잰다.
    /// </summary>
    public static class WalkSyncTool
    {
        // 이 이상 빠르게 발을 놀려야 하면 스윙 폭을 키운다 (초당 걸음 주기).
        private const float MaxComfortableCyclesPerSecond = 3.2f;
        // 스윙 폭은 최대 이만큼만 키운다 (그 이상은 다리가 꺾여 보인다).
        private const float MaxAmplify = 1.8f;
        // 위 다리 뼈의 앞뒤 회전 폭(전체 각도)이 이걸 넘지 않게 한다.
        private const float MaxUpperSwingDegrees = 65f;
        // 아래 다리(무릎) 굽힘 폭 상한. 원본 템플릿 클립은 왼쪽 앞다리만 무릎을 두 배 넘게 굽혀서, 그대로 키우면 앞발이 꺾여 보였다.
        private const float MaxLowerSwingDegrees = 18f;

        private const float MoveSpeed = 5f;          // GameBootstrap.unitMoveSpeed 기본값
        private const float NormalVisualSize = MRD.Game.GameBootstrap.DefaultUnitVisualSize;
        private const float HiddenVisualSize = MRD.Game.GameBootstrap.DefaultHiddenUnitVisualSize;

        // 이보다 빠르게 발을 놀리면 다리가 떨리듯 보여서, 그 이상은 발이 조금 미끄러지는 쪽을 택한다 (초당 걸음).
        private const float MaxStepsPerSecond = 8f;

        // 사람형 이름의 사족 보행 리그(구미호)는 앞다리가 팔 뼈(LeftArm/LeftForeArm/LeftHand)다.
        // 주작처럼 팔이 날개인 새는 SyncAllReport에서 비행 유닛으로 걸러진다.
        private static readonly Regex FootBone = new Regex("(_Lower|^Shin[LR]|^LeftFoot|^RightFoot|^LeftHand|^RightHand)$");
        private static readonly Regex UpperLegBone = new Regex("(_Upper|^Thigh[LR]|^LeftUpLeg|^RightUpLeg|^LeftArm|^RightArm)$");
        private static readonly Regex TorsoBone = new Regex("^(Hips|Spine|Spine1|Spine2)$");
        // 사람 걷기 동작을 사족 동물(사람형 뼈대)에 입히면 허리가 사람처럼 크게 비틀린다. 이 배율로 줄인다.
        private const float QuadrupedHumanoidTorsoFactor = 0.3f;
        private static readonly Regex LowerLegBone =new Regex("(_Lower|^Shin[LR]|^LeftLeg|^RightLeg|^LeftForeArm|^RightForeArm)$");

        public class Measure
        {
            public float groundSpeed;   // 1배속일 때 디딘 발이 뒤로 밀리는 속도 (모델 원본 단위/초, 재생 방향 반영)
            public float stride;        // 한 주기 동안 발이 앞뒤로 움직이는 거리
            public float stepsPerLoop;  // 클립 한 바퀴 안에 들어 있는 걸음 수 (발이 앞뒤로 오가는 횟수)
            public float upperSwing;    // 위 다리 뼈 회전 폭 (도)
            public int feet;
        }

        [MenuItem("MRD/Sync Walk Animations To Move Speed")]
        public static void SyncAll() => Debug.Log(SyncAllReport(false));

        /// <summary>모든 지상 유닛을 맞춘다. measureOnly면 측정 결과만 돌려준다.</summary>
        public static string SyncAllReport(bool measureOnly)
        {
            var sb = new System.Text.StringBuilder();
            foreach (var guid in AssetDatabase.FindAssets("t:CharacterData", new[] { "Assets/Data/Characters" }))
            {
                var data = AssetDatabase.LoadAssetAtPath<CharacterData>(AssetDatabase.GUIDToAssetPath(guid));
                if (data == null || data.visualPrefab == null || data.isFlying || data.proceduralBirdFlight) continue;
                var animator = data.visualPrefab.GetComponentInChildren<Animator>(true);
                var controller = animator != null ? animator.runtimeAnimatorController as AnimatorController : null;
                if (controller == null) continue;
                var walk = FindState(controller, "Walk");
                if (walk == null || !(walk.motion is AnimationClip)) continue;

                sb.Append(SyncOne(data, controller, walk, measureOnly)).Append('\n');
            }
            if (!measureOnly) AssetDatabase.SaveAssets();
            return sb.ToString();
        }

        // 허리 흔들림을 줄였더니 발이 땅을 미는 거리까지 줄어 이 비율 아래로만 맞게 되면, 덜 줄여서 다시 만든다.
        private const float MinMatchAfterTorsoDamping = 0.7f;
        private const float MildTorsoFactor = 0.6f;

        private static string SyncOne(CharacterData data, AnimatorController controller, AnimatorState walk, bool measureOnly)
        {
            if (!IsQuadrupedOnHumanoidRig(data.visualPrefab)) return SyncOne(data, controller, walk, measureOnly, 1f, out _);
            string report = SyncOne(data, controller, walk, measureOnly, QuadrupedHumanoidTorsoFactor, out float match);
            if (measureOnly || match >= MinMatchAfterTorsoDamping) return report;
            return SyncOne(data, controller, walk, false, MildTorsoFactor, out _) + $" (허리 흔들림 {MildTorsoFactor * 100f:0}%로 완화)";
        }

        private static string SyncOne(CharacterData data, AnimatorController controller, AnimatorState walk, bool measureOnly,
            float torso, out float match)
        {
            match = 1f;
            float size = data.rarity == Rarity.Hidden ? HiddenVisualSize : NormalVisualSize;
            var original = GetOriginalClip(walk.motion as AnimationClip);
            float direction = walk.speed < 0f ? -1f : 1f;

            // 원본 클립은 뼈 위치를 리깅 템플릿 값으로 박아 두므로, 다시 리깅한 프리팹(QuadrupedRigFixer)에 그대로 틀면
            // 뼈가 옛 자리로 돌아간다. 위치 곡선을 새 기본 자세 기준으로 옮긴 클립(*_Stride.anim)을 항상 만들어 쓴다.
            var restOffsets = ComputeRestOffsets(data.visualPrefab);
            string clipPath = System.IO.Path.ChangeExtension(AssetDatabase.GetAssetPath(original), null) + "_Stride.anim";
            var clip = CreateAmplifiedClip(original, 1f, 1f, clipPath, restOffsets, torso);

            var m = MeasureClip(data.visualPrefab, clip, direction);
            if (m.feet == 0 || m.groundSpeed <= 0.0001f) return $"{data.characterName}: 발을 찾지 못해 건너뜀";
            // 재생 방향(Walk 상태 speed의 부호)은 손대지 않는다: 자동 생성 클립은 발 궤적이 깔끔한 타원이 아니라
            // 발 들림만으로는 앞/뒤 걷기를 확실히 구분할 수 없다 (백호처럼 눈으로 확인한 경우만 수동으로 -1).

            // 초당 걸음 = 재생 배속 x (클립 한 바퀴의 걸음 수 / 클립 길이)
            float cycles = MoveSpeed / (m.groundSpeed * size) * m.stepsPerLoop / original.length;
            float amplify = 1f;
            if (cycles > MaxComfortableCyclesPerSecond)
            {
                amplify = Mathf.Min(MaxAmplify, cycles / MaxComfortableCyclesPerSecond);
                if (m.upperSwing > 0f) amplify = Mathf.Min(amplify, Mathf.Max(1f, MaxUpperSwingDegrees / m.upperSwing));
            }

            string report = $"{data.characterName}({data.rarity}): 보폭속도 {m.groundSpeed:F3}, 스윙 {m.upperSwing:F0}°, 그대로면 {cycles:F1}걸음/초";
            if (measureOnly) return report + $" -> 스윙 x{amplify:F2}";

            if (amplify > 1.01f)
            {
                var baseMeasure = m;
                clip = CreateAmplifiedClip(original, amplify, 1f, clipPath, restOffsets, torso); // 보폭은 위 다리로만 키우고 무릎은 키우지 않는다
                m = MeasureClip(data.visualPrefab, clip, direction);
                // 사람형 뼈대에 입힌 걷기는 팔·다리 회전이 섞여 있어서, 키우면 발이 한 박자에 두 번 흔들리기도 한다
                // (걸음 수가 늘어 오히려 더 종종걸음이 된다). 그러면 키우지 않은 클립을 쓴다.
                if (m.stepsPerLoop > baseMeasure.stepsPerLoop)
                {
                    amplify = 1f;
                    clip = CreateAmplifiedClip(original, 1f, 1f, clipPath, restOffsets, torso);
                    m = baseMeasure;
                }
            }

            walk.motion = clip;
            EditorUtility.SetDirty(walk);
            // 대기 상태도 같은 클립(0배속 = 첫 프레임 자세)을 써야 뼈가 옛 템플릿 위치로 튀지 않는다.
            var idle = FindState(controller, "Idle");
            if (idle != null && idle.motion is AnimationClip idleClip && GetOriginalClip(idleClip) == original)
            {
                idle.motion = clip;
                EditorUtility.SetDirty(idle);
            }
            EditorUtility.SetDirty(controller);

            // 그래도 너무 빨라야 하면(보폭이 아주 작은 클립) 초당 MaxStepsPerSecond 걸음에서 멈춘다.
            // walkGroundSpeed를 실제보다 크게 넣어 재생 속도를 낮추는 것이라, 이 유닛은 발이 약간 미끄러진다.
            float groundSpeed = m.groundSpeed;
            float steps = MoveSpeed / (groundSpeed * size) * m.stepsPerLoop / clip.length;
            bool capped = steps > MaxStepsPerSecond;
            if (capped)
            {
                groundSpeed *= steps / MaxStepsPerSecond;
                steps = MaxStepsPerSecond;
            }
            match = m.groundSpeed / groundSpeed;

            Undo.RecordObject(data, "walk sync");
            data.walkGroundSpeed = groundSpeed;
            EditorUtility.SetDirty(data);

            return report + $" -> 스윙 x{amplify:F2}, 클립당 {m.stepsPerLoop:0}걸음, 재생 {MoveSpeed / (groundSpeed * size):F2}배속 ({steps:F1}걸음/초)"
                   + (capped ? $" [상한: 보폭이 {m.groundSpeed / groundSpeed * 100f:0}%만 맞음]" : "");
        }

        private static AnimatorState FindState(AnimatorController controller, string name)
        {
            foreach (var s in controller.layers[0].stateMachine.states)
                if (s.state.name == name) return s.state;
            return null;
        }

        // 네발 동물인데 VARCO가 사람형 뼈대(LeftUpLeg + LeftArm = 앞다리)로 리깅한 모델 (구미호·망아지·다람쥐·자라).
        // 두 발로 걷는 웨어울프는 다른 이름(ThighL)이라 해당하지 않는다.
        private static bool IsQuadrupedOnHumanoidRig(GameObject prefab)
        {
            bool upLeg = false, arm = false;
            foreach (var t in prefab.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "LeftUpLeg") upLeg = true;
                if (t.name == "LeftArm") arm = true;
            }
            return upLeg && arm;
        }

        // 클립 경로(Animator 기준) -> (프리팹의 지금 기본 위치 - 원본 모델의 기본 위치). 다시 리깅해서 옮긴 뼈만 0이 아니다.
        private static Dictionary<string, Vector3> ComputeRestOffsets(GameObject prefab)
        {
            var offsets = new Dictionary<string, Vector3>();
            var animator = prefab.GetComponentInChildren<Animator>(true);
            if (animator == null) return offsets;
            var source = PrefabUtility.GetCorrespondingObjectFromSource(animator.gameObject);
            if (source == null) return offsets;
            foreach (var t in animator.GetComponentsInChildren<Transform>(true))
            {
                string path = AnimationUtility.CalculateTransformPath(t, animator.transform);
                var original = source.transform.Find(path);
                if (original == null || path.Length == 0) continue;
                var delta = t.localPosition - original.localPosition;
                if (delta.sqrMagnitude > 1e-10f) offsets[path] = delta;
            }
            return offsets;
        }

        // 이미 만든 *_Stride.anim이 연결돼 있으면, 원본(glb 안의 클립)에서 다시 만든다 (두 번 돌려도 스윙이 계속 커지지 않게).
        private static AnimationClip GetOriginalClip(AnimationClip clip)
        {
            string path = AssetDatabase.GetAssetPath(clip);
            if (!path.EndsWith("_Stride.anim")) return clip;
            string dir = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            string baseName = System.IO.Path.GetFileNameWithoutExtension(path);
            baseName = baseName.Substring(0, baseName.Length - "_Stride".Length);
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(dir + "/" + baseName + ".glb"))
                if (asset is AnimationClip c && !c.name.StartsWith("__preview")) return c;
            return clip;
        }

        /// <summary>prefab에 clip을 틀어서 발 끝 궤적으로 보폭 속도를 잰다 (direction=-1이면 역재생 기준).</summary>
        public static Measure MeasureClip(GameObject prefab, AnimationClip clip, float direction)
        {
            var m = new Measure();
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var animator = go.GetComponentInChildren<Animator>();
                var smr = go.GetComponentInChildren<SkinnedMeshRenderer>();
                if (animator == null || smr == null) return m;
                var root = animator.gameObject;
                float scale = Mathf.Max(0.0001f, animator.transform.lossyScale.x);

                clip.SampleAnimation(root, 0f);
                var baked = new UnityEngine.Mesh();
                smr.BakeMesh(baked, true);
                var verts = baked.vertices;
                var weights = smr.sharedMesh.boneWeights;
                var bones = smr.bones;
                Object.DestroyImmediate(baked);

                const int samples = 60;
                float speedSum = 0f, strideSum = 0f;
                for (int bi = 0; bi < bones.Length; bi++)
                {
                    if (bones[bi] == null || !FootBone.IsMatch(bones[bi].name)) continue;
                    if (!TryFindSole(smr, verts, weights, bi, out var sole)) continue;
                    var bone = bones[bi];
                    var local = bone.InverseTransformPoint(sole);

                    var points = new Vector3[samples];
                    for (int k = 0; k < samples; k++)
                    {
                        float t = clip.length * k / samples;
                        clip.SampleAnimation(root, direction < 0f ? clip.length - t : t);
                        points[k] = go.transform.InverseTransformPoint(bone.TransformPoint(local));
                    }

                    // 발이 뒤로 밀리는 구간(땅을 디딘 구간)의 평균 속도 = 몸이 앞으로 나아가야 하는 속도.
                    float back = 0f, backTime = 0f;
                    float dt = clip.length / samples;
                    for (int k = 0; k < samples; k++)
                    {
                        float dz = points[(k + 1) % samples].z - points[k].z;
                        if (dz < 0f) { back -= dz; backTime += dt; }
                    }
                    if (backTime <= 0f) continue;

                    m.stepsPerLoop += CountSteps(points);
                    speedSum += back / backTime / scale;
                    strideSum += back / scale;
                    m.feet++;
                }
                if (m.feet > 0)
                {
                    m.groundSpeed = speedSum / m.feet;
                    m.stride = strideSum / m.feet;
                    m.stepsPerLoop = Mathf.Round(m.stepsPerLoop / m.feet);
                }

                // 위 다리 뼈 회전 폭
                foreach (var t in go.GetComponentsInChildren<Transform>())
                {
                    if (!UpperLegBone.IsMatch(t.name)) continue;
                    var rotations = new List<Quaternion>();
                    for (int k = 0; k < 20; k++)
                    {
                        clip.SampleAnimation(root, clip.length * k / 20f);
                        rotations.Add(t.localRotation);
                    }
                    for (int i = 0; i < rotations.Count; i++)
                        for (int j = i + 1; j < rotations.Count; j++)
                            m.upperSwing = Mathf.Max(m.upperSwing, Quaternion.Angle(rotations[i], rotations[j]));
                }
            }
            finally
            {
                Object.DestroyImmediate(go);
            }
            return m;
        }

        // 발이 앞뒤로 오간 횟수 (= 클립 한 바퀴의 걸음 수). 디딘 채 살짝 흔들리는 잡음은 세지 않도록,
        // 마지막 끝점에서 앞뒤 폭의 15% 이상 되돌아갔을 때만 방향이 바뀐 것으로 본다.
        private static float CountSteps(Vector3[] points)
        {
            float min = float.MaxValue, max = float.MinValue;
            foreach (var p in points) { min = Mathf.Min(min, p.z); max = Mathf.Max(max, p.z); }
            float threshold = (max - min) * 0.15f;
            if (threshold <= 0f) return 1f;

            int turns = 0, dir = 0;
            float extreme = points[0].z;
            for (int k = 0; k < points.Length * 2; k++) // 두 바퀴 돌고 두 번째 바퀴만 센다 (시작 위치에 따른 오차 제거)
            {
                float z = points[k % points.Length].z;
                bool counting = k >= points.Length;
                if (dir >= 0)
                {
                    if (z > extreme) extreme = z;
                    else if (extreme - z > threshold) { if (dir > 0 && counting) turns++; dir = -1; extreme = z; }
                }
                if (dir <= 0)
                {
                    if (z < extreme) extreme = z;
                    else if (z - extreme > threshold) { if (dir < 0 && counting) turns++; dir = 1; extreme = z; }
                }
            }
            return Mathf.Max(1f, turns * 0.5f);
        }

        // 그 뼈에 주로 붙은 정점 중 가장 낮은 점 = 발바닥.
        private static bool TryFindSole(SkinnedMeshRenderer smr, Vector3[] verts, BoneWeight[] weights, int boneIndex, out Vector3 sole)
        {
            sole = Vector3.zero;
            foreach (float threshold in new[] { 0.5f, 0.25f })
            {
                float minY = float.MaxValue;
                bool found = false;
                for (int i = 0; i < verts.Length; i++)
                {
                    var w = weights[i];
                    float weight = (w.boneIndex0 == boneIndex ? w.weight0 : 0f) + (w.boneIndex1 == boneIndex ? w.weight1 : 0f)
                                 + (w.boneIndex2 == boneIndex ? w.weight2 : 0f) + (w.boneIndex3 == boneIndex ? w.weight3 : 0f);
                    if (weight < threshold) continue;
                    var p = smr.transform.TransformPoint(verts[i]);
                    if (p.y < minY) { minY = p.y; sole = p; found = true; }
                }
                if (found) return true;
            }
            return false;
        }

        /// <summary>다리 뼈 회전을 평균 자세 기준으로 키운 걷기 클립을 만든다 (나머지 곡선은 그대로 복사).</summary>
        /// <param name="restOffsets">뼈 경로 -> 위치 곡선에 더할 값 (다시 리깅해서 옮긴 뼈의 기본 위치 차이).</param>
        /// <param name="torsoFactor">허리(Hips/Spine*)의 흔들림(회전·위아래 출렁임)을 평균 자세 기준 이 배율로 줄인다 (1 = 그대로).</param>
        public static AnimationClip CreateAmplifiedClip(AnimationClip source, float upperAmp, float lowerAmp, string outPath,
            Dictionary<string, Vector3> restOffsets = null, float torsoFactor = 1f)
        {
            var clip = new AnimationClip { frameRate = source.frameRate };
            var amplified = new Dictionary<string, float>();
            foreach (var binding in AnimationUtility.GetCurveBindings(source))
            {
                string boneName = binding.path.Substring(binding.path.LastIndexOf('/') + 1);
                bool torso = torsoFactor != 1f && TorsoBone.IsMatch(boneName);
                if (torso && binding.propertyName.StartsWith("m_LocalRotation")) { amplified[binding.path] = torsoFactor; continue; }
                if (binding.propertyName.StartsWith("m_LocalRotation"))
                {
                    string bone = boneName;
                    bool lowerLeg = LowerLegBone.IsMatch(bone);
                    float amp = UpperLegBone.IsMatch(bone) ? upperAmp : lowerLeg ? lowerAmp : 1f;
                    // 사족 템플릿의 아래 다리(*_Lower)는 무릎 굽힘 폭을 MaxLowerSwingDegrees로 제한해야 해서 1배여도 다시 계산한다
                    // (음수로 표시). 사람형 뼈대의 무릎은 원래 크게 굽혀 걷는 게 정상이라 제한하지 않는다.
                    bool clampKnee = bone.EndsWith("_Lower");
                    if (amp != 1f || clampKnee) { amplified[binding.path] = clampKnee ? -amp : amp; continue; }
                }
                var curve = AnimationUtility.GetEditorCurve(source, binding);
                if (restOffsets != null && binding.propertyName.StartsWith("m_LocalPosition.") && restOffsets.TryGetValue(binding.path, out var offset))
                {
                    char axis = binding.propertyName[binding.propertyName.Length - 1];
                    float add = axis == 'x' ? offset.x : axis == 'y' ? offset.y : offset.z;
                    var keys = curve.keys;
                    for (int k = 0; k < keys.Length; k++) keys[k].value += add;
                    curve.keys = keys;
                }
                if (torso && binding.propertyName.StartsWith("m_LocalPosition.") && curve.length > 1)
                {
                    // 허리의 위아래·좌우 출렁임도 평균 위치 기준으로 줄인다.
                    var keys = curve.keys;
                    float mean = 0f;
                    foreach (var k in keys) mean += k.value / keys.Length;
                    for (int k = 0; k < keys.Length; k++)
                    {
                        keys[k].value = mean + (keys[k].value - mean) * torsoFactor;
                        keys[k].inTangent *= torsoFactor;
                        keys[k].outTangent *= torsoFactor;
                    }
                    curve.keys = keys;
                }
                AnimationUtility.SetEditorCurve(clip, binding, curve);
            }

            const int samples = 60;
            float length = source.length;
            string[] components = { "x", "y", "z", "w" };
            foreach (var pair in amplified)
            {
                var curves = new AnimationCurve[4];
                for (int c = 0; c < 4; c++)
                    curves[c] = AnimationUtility.GetEditorCurve(source,
                        EditorCurveBinding.FloatCurve(pair.Key, typeof(Transform), "m_LocalRotation." + components[c]));
                if (curves[0] == null) continue;

                var q = new Quaternion[samples + 1];
                var sum = Vector4.zero;
                for (int i = 0; i <= samples; i++)
                {
                    float t = length * i / samples;
                    var r = Quaternion.Normalize(new Quaternion(curves[0].Evaluate(t), curves[1].Evaluate(t), curves[2].Evaluate(t), curves[3].Evaluate(t)));
                    if (i > 0 && Quaternion.Dot(r, q[0]) < 0f) r = new Quaternion(-r.x, -r.y, -r.z, -r.w);
                    q[i] = r;
                    if (i < samples) sum += new Vector4(r.x, r.y, r.z, r.w);
                }
                sum.Normalize();
                var mean = new Quaternion(sum.x, sum.y, sum.z, sum.w);
                float factor = Mathf.Abs(pair.Value);
                if (pair.Value < 0f) // 아래 다리: 키운 뒤 무릎 굽힘 폭(평균 자세에서 가장 먼 각도의 2배)이 상한을 넘지 않게 줄인다
                {
                    float maxFromMean = 0f;
                    for (int i = 0; i < samples; i++) maxFromMean = Mathf.Max(maxFromMean, Quaternion.Angle(mean, q[i]));
                    if (maxFromMean * 2f * factor > MaxLowerSwingDegrees)
                        factor = MaxLowerSwingDegrees / Mathf.Max(0.001f, maxFromMean * 2f);
                }
                for (int i = 0; i <= samples; i++)
                    q[i] = Quaternion.Normalize(mean * Quaternion.SlerpUnclamped(Quaternion.identity, Quaternion.Inverse(mean) * q[i], factor));

                float dt = length / samples;
                for (int c = 0; c < 4; c++)
                {
                    var keys = new Keyframe[samples + 1];
                    for (int i = 0; i <= samples; i++)
                    {
                        float prev = q[(i - 1 + samples) % samples][c];
                        float next = q[i == samples ? 1 : i + 1][c];
                        float slope = (next - prev) / (2f * dt);
                        keys[i] = new Keyframe(length * i / samples, q[i][c], slope, slope);
                    }
                    AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve(pair.Key, typeof(Transform), "m_LocalRotation." + components[c]),
                        new AnimationCurve(keys));
                }
            }
            clip.EnsureQuaternionContinuity();
            var settings = AnimationUtility.GetAnimationClipSettings(source);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(outPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(clip, existing);
                existing.name = System.IO.Path.GetFileNameWithoutExtension(outPath); // CopySerialized가 이름까지 덮어써서 되돌린다
                Object.DestroyImmediate(clip);
                EditorUtility.SetDirty(existing);
                return existing;
            }
            AssetDatabase.CreateAsset(clip, outPath);
            return clip;
        }
    }
}
