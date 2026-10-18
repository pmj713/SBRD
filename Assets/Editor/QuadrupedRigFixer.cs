using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using MRD.Data;

namespace MRD.EditorTools
{
    /// <summary>
    /// 자동 리깅이 모든 사족 동물에 똑같이 씌운 뼈대 템플릿(Root/Hips/Spine/Head/Tail + 다리 *_Upper/*_Lower)을
    /// 실제 메시 모양에 맞게 다시 잡는다.
    /// - 다리 뼈: 발 위치를 찾아 그 위로 옮기고, 회전축(어깨·엉덩이)을 몸통과 만나는 높이로 올린다.
    ///   (템플릿은 모든 동물의 다리가 z=±0.2, 몸 높이의 1/3 근처에 고정돼 있어서 다리 중간에서 꺾이거나 엉뚱한 곳이 휘었다.)
    /// - 가중치: 다리 기둥 안의 정점만 다리 뼈를 따르고, 머리 쪽은 머리 뼈 하나에 통째로 묶어서(입이 벌어지지 않게),
    ///   꼬리 쪽은 꼬리 뼈, 나머지 몸통은 Hips~Spine을 따르게 새로 칠한다. 템플릿에 없는 뼈(현무의 뱀 뼈 등)에 붙은 정점은 그대로 둔다.
    /// 분석과 뼈 이동은 메시의 바인드 자세(조각된 원래 모양) 기준이다. 뼈는 회전은 그대로 두고 위치만 옮기며,
    /// 그에 맞게 bindpose와 프리팹 뼈 위치를 다시 계산한다. 고친 메시는 원본 옆에 *_Rig.asset으로 저장한다.
    /// 걷기 클립의 뼈 위치 곡선은 WalkSyncTool이 새 위치 기준으로 옮겨 준다 (이 도구 다음에 꼭 돌려야 한다).
    /// </summary>
    public static class QuadrupedRigFixer
    {
        private static readonly string[] Legs = { "FrontLeft", "FrontRight", "BackLeft", "BackRight" };
        private static readonly HashSet<string> TemplateBones = new HashSet<string>
        {
            "Root", "Hips", "Body", "Spine", "Neck", "Head", "Tail",
            "FrontLeft_Upper", "FrontLeft_Lower", "FrontRight_Upper", "FrontRight_Lower",
            "BackLeft_Upper", "BackLeft_Lower", "BackRight_Upper", "BackRight_Lower",
        };

        [MenuItem("MRD/Fix Quadruped Rigs (leg pivots + weights)")]
        public static void FixAll()
        {
            Debug.Log(FixAllReport());
            Debug.Log(WalkSyncTool.SyncAllReport(false));
        }

        public static string FixAllReport()
        {
            var sb = new System.Text.StringBuilder();
            var done = new HashSet<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:CharacterData", new[] { "Assets/Data/Characters" }))
            {
                var data = AssetDatabase.LoadAssetAtPath<CharacterData>(AssetDatabase.GUIDToAssetPath(guid));
                if (data == null || data.visualPrefab == null || data.isFlying || data.proceduralBirdFlight) continue;
                string path = AssetDatabase.GetAssetPath(data.visualPrefab);
                if (!path.EndsWith(".prefab") || !done.Add(path)) continue; // 모델 원본(.glb)을 바로 쓰는 유닛(뱀 등)은 대상이 아니다
                sb.Append(data.characterName).Append(": ").Append(FixPrefab(path)).Append('\n');
            }
            AssetDatabase.SaveAssets();
            return sb.ToString();
        }

        /// <summary>사족 템플릿 리그면 고치고 결과를 돌려준다. 템플릿이 아니면 건너뛴다.</summary>
        public static string FixPrefab(string prefabPath)
        {
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var smr = root.GetComponentInChildren<SkinnedMeshRenderer>();
                if (smr == null) return "메시 없음";
                var bones = smr.bones;
                var byName = new Dictionary<string, int>();
                for (int i = 0; i < bones.Length; i++) if (bones[i] != null && !byName.ContainsKey(bones[i].name)) byName[bones[i].name] = i;
                foreach (var leg in Legs)
                    if (!byName.ContainsKey(leg + "_Upper") || !byName.ContainsKey(leg + "_Lower")) return "사족 템플릿 리그가 아니라 건너뜀";

                var sourceMesh = smr.sharedMesh;
                string sourcePath = AssetDatabase.GetAssetPath(sourceMesh);
                // 이미 고친 프리팹이면 원본 메시에서부터 다시 계산한다 (뼈 위치도 원본 bindpose에서 다시 정하므로 몇 번 돌려도 같다).
                if (sourcePath.EndsWith("_Rig.asset"))
                {
                    sourceMesh = FindOriginalMesh(sourcePath, sourceMesh.vertexCount);
                    if (sourceMesh == null) return "원본 메시를 찾지 못해 건너뜀";
                    sourcePath = AssetDatabase.GetAssetPath(sourceMesh);
                }

                // ── 바인드 자세 정점 (프리팹 공간: 앞 = +z) ──
                // 메시가 실제로 그려지는 위치는 SMR 노드가 아니라 "뼈 x bindpose"로 정해진다 (glb에 따라 SMR 노드와
                // 뼈대 루트가 따로 180° 돌아가 있다). 애니메이션되지 않는 Root 뼈로 메시 공간 -> 월드 변환을 구한다.
                int idxRoot = byName.ContainsKey("Root") ? byName["Root"] : -1;
                var meshToWorld = idxRoot >= 0
                    ? bones[idxRoot].localToWorldMatrix * sourceMesh.bindposes[idxRoot]
                    : smr.transform.localToWorldMatrix;
                var meshToPrefab = root.transform.worldToLocalMatrix * meshToWorld;
                var prefabToMesh = meshToPrefab.inverse;
                var vertices = sourceMesh.vertices;
                int n = vertices.Length;
                var P = new Vector3[n];
                for (int i = 0; i < n; i++) P[i] = meshToPrefab.MultiplyPoint3x4(vertices[i]);

                var boundsMin = Vector3.one * float.MaxValue;
                var boundsMax = Vector3.one * float.MinValue;
                foreach (var p in P) { boundsMin = Vector3.Min(boundsMin, p); boundsMax = Vector3.Max(boundsMax, p); }
                float height = boundsMax.y - boundsMin.y;
                float width = boundsMax.x - boundsMin.x;
                float bodyLength = boundsMax.z - boundsMin.z;
                float ground = boundsMin.y;
                float centerX = (boundsMin.x + boundsMax.x) * 0.5f;
                float centerZ = (boundsMin.z + boundsMax.z) * 0.5f;

                // ── 발: 앞뒤·좌우 네 구역에서 가장 낮은 부분 (조각된 자세가 걷는 중이라 발 하나가 들려 있어도 찾는다) ──
                var feet = new Vector3[4];
                var footRadius = new float[4];
                for (int l = 0; l < 4; l++)
                {
                    bool front = l < 2, left = l % 2 == 0;
                    float minY = float.MaxValue;
                    foreach (var p in P)
                        if (InQuadrant(p, front, left, centerX, centerZ, width)) minY = Mathf.Min(minY, p.y);
                    if (minY == float.MaxValue) return "발 네 개를 찾지 못해 건너뜀";
                    var sum = Vector2.zero;
                    var points = new List<Vector2>();
                    foreach (var p in P)
                        if (InQuadrant(p, front, left, centerX, centerZ, width) && p.y < minY + 0.05f * height)
                            points.Add(new Vector2(p.x, p.z));
                    foreach (var q in points) sum += q;
                    var c = sum / points.Count;
                    var ds = new List<float>();
                    foreach (var q in points) ds.Add((q - c).magnitude);
                    ds.Sort();
                    feet[l] = new Vector3(c.x, minY, c.y);
                    footRadius[l] = ds[(int)(ds.Count * 0.9f)];
                }

                float frontZ = (feet[0].z + feet[1].z) * 0.5f;
                float backZ = (feet[2].z + feet[3].z) * 0.5f;
                if (frontZ <= backZ) return "앞발/뒷발 구분 실패로 건너뜀";
                // 앞발과 뒷발이 몸 가운데에 모여 있으면(웅크리거나 뒷발로 일어선 조각) 네 발을 제대로 찾을 수 없다.
                if (frontZ - backZ < 0.3f * bodyLength)
                    return RestoreOriginal(smr, sourceMesh, sourcePath, root, prefabPath, $"앞뒤 발 간격이 몸길이의 {(frontZ - backZ) / bodyLength * 100f:0}%뿐인 자세(웅크림/일어섬)라 원래 리그로 되돌림");
                // 앞발(또는 뒷발) 둘 다 땅에서 크게 떠 있으면 서 있거나 뒷발로 일어선 조각이라 네발 걷기 리그를 씌울 수 없다.
                float liftThreshold = ground + 0.15f * height;
                if ((feet[0].y > liftThreshold && feet[1].y > liftThreshold) || (feet[2].y > liftThreshold && feet[3].y > liftThreshold))
                    return RestoreOriginal(smr, sourceMesh, sourcePath, root, prefabPath, "발 두 개가 땅에서 떠 있는 자세(뒷발로 일어선 조각)라 원래 리그로 되돌림");
                float lateral = Mathf.Min(Mathf.Abs(feet[0].x - feet[1].x), Mathf.Abs(feet[2].x - feet[3].x));
                float frontBack = frontZ - backZ;

                // ── 다리 회전축 높이: 그 다리 위치의 배 밑면과 등 높이 사이 30% 지점 ──
                var pivotY = new float[4];
                var kneeY = new float[4];
                var radius = new float[4];
                for (int l = 0; l < 4; l++)
                {
                    var f = feet[l];
                    float sliceHalf = Mathf.Max(0.06f * bodyLength, footRadius[l]);
                    var ys = new List<float>();
                    var bellyYs = new List<float>();
                    float halfGap = Mathf.Abs(f.x - centerX) * 0.5f;
                    foreach (var p in P)
                    {
                        if (Mathf.Abs(p.z - f.z) > sliceHalf) continue;
                        ys.Add(p.y);
                        if (Mathf.Abs(p.x - centerX) < halfGap) bellyYs.Add(p.y);
                    }
                    ys.Sort();
                    bellyYs.Sort();
                    float top = ys.Count > 0 ? ys[(int)(ys.Count * 0.95f)] : boundsMax.y;
                    float belly = bellyYs.Count > 10 ? bellyYs[(int)(bellyYs.Count * 0.1f)] : ground + (top - ground) * 0.45f;
                    float pivot = belly + (top - belly) * 0.3f;
                    pivot = Mathf.Clamp(pivot, ground + (top - ground) * 0.3f, ground + (top - ground) * 0.75f);
                    pivotY[l] = pivot;
                    kneeY[l] = f.y + (pivot - f.y) * 0.5f;
                    radius[l] = Mathf.Clamp(footRadius[l] * 1.4f, 0.05f * bodyLength, 0.45f * Mathf.Min(lateral, frontBack));
                }

                // 조각된 자세에서 다리는 비스듬히 뻗어 있으므로, 발에서 회전축 높이까지 단면 중심을 따라 올라가며 다리 축을 잡는다.
                var axes = new LegAxis[4];
                for (int l = 0; l < 4; l++) axes[l] = TrackLeg(P, feet[l], pivotY[l], radius[l], centerX, l % 2 == 0, width);

                float frontPivot = (pivotY[0] + pivotY[1]) * 0.5f;
                float backPivot = (pivotY[2] + pivotY[3]) * 0.5f;
                float headStart = frontZ + 0.15f * (boundsMax.z - frontZ);
                float headFull = frontZ + 0.45f * (boundsMax.z - frontZ);
                float tailStart = backZ - 0.15f * (backZ - boundsMin.z);
                float tailFull = backZ - 0.45f * (backZ - boundsMin.z);

                // ── 새 가중치 ──
                int idxHips = byName.ContainsKey("Hips") ? byName["Hips"] : byName.ContainsKey("Body") ? byName["Body"] : -1;
                if (idxHips < 0) return "몸통 뼈(Hips/Body)가 없어 건너뜀";
                int idxSpine = byName.ContainsKey("Spine") ? byName["Spine"] : idxHips;
                int idxHead = byName.ContainsKey("Head") ? byName["Head"] : idxSpine;
                int idxTail = byName.ContainsKey("Tail") ? byName["Tail"] : idxHips;

                var oldWeights = sourceMesh.boneWeights;
                var newWeights = new BoneWeight[n];
                int kept = 0;
                for (int i = 0; i < n; i++)
                {
                    if (UsesNonTemplateBone(oldWeights[i], bones)) { newWeights[i] = oldWeights[i]; kept++; continue; }
                    var p = P[i];
                    var w = new Dictionary<int, float>();

                    float head = Smooth(headStart, headFull, p.z);
                    float tail = Smooth(tailStart, tailFull, p.z);

                    // 그 높이에서 다리 축까지의 거리(허벅지는 발보다 굵어서 위로 갈수록 반지름을 키운다)가 가장 가까운 다리
                    int leg = 0;
                    float best = float.MaxValue;
                    for (int l = 0; l < 4; l++)
                    {
                        float grow = 1f + 0.8f * Mathf.Clamp01((p.y - feet[l].y) / Mathf.Max(0.001f, pivotY[l] - feet[l].y));
                        float d = (new Vector2(p.x, p.z) - axes[l].At(p.y)).magnitude / (radius[l] * grow);
                        if (d < best) { best = d; leg = l; }
                    }
                    float pivot = pivotY[leg];
                    float footY = feet[leg].y;
                    float inColumn = Smooth(1.3f, 1f, best);
                    float band = 0.15f * (pivot - footY);
                    float belowPivot = Smooth(pivot + band, pivot - band, p.y);
                    float legRaw = inColumn * belowPivot;
                    // 다리 기둥 안에서 어깨(엉덩이)보다 낮은 부분은 다리가 우선이다 (앞으로 뻗은 손·발이 머리/꼬리 뼈를 따라가지 않게).
                    // 턱처럼 어깨 높이 근처 이상은 머리가 우선이라, 다리를 저어도 입이 움직이지 않는다.
                    float headGate = Smooth(frontPivot - 0.15f * height, frontPivot - 0.05f * height, p.y);
                    float tailGate = Smooth(backPivot - 0.15f * height, backPivot - 0.05f * height, p.y);
                    head *= Mathf.Max(1f - legRaw, headGate);
                    tail *= Mathf.Max(1f - legRaw, tailGate);
                    float legWeight = legRaw * (1f - head) * (1f - tail);

                    if (legWeight > 0.001f)
                    {
                        float kneeBand = 0.2f * (pivot - footY);
                        float lower = Smooth(kneeY[leg] + kneeBand, kneeY[leg] - kneeBand, p.y);
                        Add(w, byName[Legs[leg] + "_Upper"], legWeight * (1f - lower));
                        Add(w, byName[Legs[leg] + "_Lower"], legWeight * lower);
                    }

                    float body = 1f - legWeight;
                    if (body > 0.001f)
                    {
                        float mid = 1f - Mathf.Max(head, tail);
                        float spine = Smooth(backZ, frontZ, p.z);
                        Add(w, idxHead, body * head);
                        Add(w, idxTail, body * tail);
                        Add(w, idxSpine, body * mid * spine);
                        Add(w, idxHips, body * mid * (1f - spine));
                    }
                    newWeights[i] = ToBoneWeight(w);
                }

                // ── 뼈의 새 바인드 위치 (프리팹 공간) ──
                float midZ = (frontZ + backZ) * 0.5f;
                float bodyPivot = (frontPivot + backPivot) * 0.5f;
                var target = new Dictionary<int, Vector3>();
                target[idxHips] = new Vector3(centerX, bodyPivot, midZ);
                if (idxSpine != idxHips) target[idxSpine] = new Vector3(centerX, bodyPivot, midZ);
                var headPivot = new Vector3(centerX, SliceCenterY(P, headStart, bodyLength), headStart);
                if (byName.TryGetValue("Neck", out int idxNeck)) target[idxNeck] = headPivot;
                if (idxHead != idxSpine) target[idxHead] = headPivot;
                if (idxTail != idxHips) target[idxTail] = new Vector3(centerX, SliceCenterY(P, tailStart, bodyLength), tailStart);
                for (int l = 0; l < 4; l++)
                {
                    var hip = axes[l].At(pivotY[l]);
                    var knee = axes[l].At(kneeY[l]);
                    target[byName[Legs[l] + "_Upper"]] = new Vector3(hip.x, pivotY[l], hip.y);
                    target[byName[Legs[l] + "_Lower"]] = new Vector3(knee.x, kneeY[l], knee.y);
                }

                // 바인드 행렬(뼈 -> 메시 공간)의 위치만 바꾼다. 나머지 뼈(Root, 뱀 뼈 등)는 원래 바인드 위치 그대로.
                var oldBindposes = sourceMesh.bindposes;
                var bind = new Matrix4x4[bones.Length];
                for (int i = 0; i < bones.Length; i++)
                {
                    bind[i] = oldBindposes[i].inverse;
                    if (target.TryGetValue(i, out var prefabPos))
                    {
                        var m = prefabToMesh.MultiplyPoint3x4(prefabPos);
                        bind[i].SetColumn(3, new Vector4(m.x, m.y, m.z, 1f));
                    }
                }

                // 프리팹 뼈의 로컬 위치 = 부모 바인드 기준 새 위치 (회전은 건드리지 않는다).
                int moved = 0;
                for (int i = 0; i < bones.Length; i++)
                {
                    int parent = System.Array.IndexOf(bones, bones[i].parent);
                    if (parent < 0) continue;
                    var localPos = (Vector3)(bind[parent].inverse * bind[i]).GetColumn(3);
                    if ((localPos - bones[i].localPosition).sqrMagnitude > 1e-12f) { bones[i].localPosition = localPos; moved++; }
                }

                var mesh = Object.Instantiate(sourceMesh);
                mesh.name = System.IO.Path.GetFileNameWithoutExtension(sourcePath) + "_Rig";
                mesh.boneWeights = newWeights;
                var bindposes = new Matrix4x4[bones.Length];
                for (int i = 0; i < bones.Length; i++) bindposes[i] = bind[i].inverse;
                mesh.bindposes = bindposes;

                string dir = System.IO.Path.GetDirectoryName(sourcePath).Replace('\\', '/');
                string outPath = dir + "/" + mesh.name + ".asset";
                var existing = AssetDatabase.LoadAssetAtPath<UnityEngine.Mesh>(outPath);
                if (existing != null)
                {
                    string keepName = mesh.name;
                    EditorUtility.CopySerialized(mesh, existing);
                    existing.name = keepName;
                    Object.DestroyImmediate(mesh);
                    mesh = existing;
                }
                else
                {
                    AssetDatabase.CreateAsset(mesh, outPath);
                }
                smr.sharedMesh = mesh;

                // 검증: 뼈를 바인드 회전으로 돌려놓고 구우면 원래 메시 정점과 같아야 한다.
                float maxError = VerifyBindPose(smr, bones, bind, vertices, meshToWorld);

                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return $"다리 회전축 높이 앞 {frontPivot - ground:F2} / 뒤 {backPivot - ground:F2} (몸 높이 {height:F2}), " +
                       $"발 앞 z {frontZ:F2} / 뒤 z {backZ:F2}, 옮긴 뼈 {moved}, 바인드 오차 {maxError:F5}" + (kept > 0 ? $", 그대로 둔 정점 {kept}" : "");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // 원본 메시와 원본 뼈 위치(원본 bindpose 기준)로 되돌린다 (예전에 고쳤던 프리팹도 원래대로).
        private static string RestoreOriginal(SkinnedMeshRenderer smr, UnityEngine.Mesh original, string originalPath, GameObject root, string prefabPath, string reason)
        {
            var bones = smr.bones;
            var bp = original.bindposes;
            for (int i = 0; i < bones.Length; i++)
            {
                int parent = System.Array.IndexOf(bones, bones[i].parent);
                if (parent < 0) continue;
                bones[i].localPosition = (Vector3)(bp[parent] * bp[i].inverse).GetColumn(3);
            }
            smr.sharedMesh = original;
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            return reason;
        }

        // "X_Rig.asset"의 원본: 같은 폴더의 X.asset 또는 X.glb 안의 같은 정점 수 메시.
        private static UnityEngine.Mesh FindOriginalMesh(string rigPath, int vertexCount)
        {
            string dir = System.IO.Path.GetDirectoryName(rigPath).Replace('\\', '/');
            string name = System.IO.Path.GetFileNameWithoutExtension(rigPath);
            name = name.Substring(0, name.Length - "_Rig".Length);
            var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Mesh>(dir + "/" + name + ".asset");
            if (asset != null) return asset;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(dir + "/" + name + ".glb"))
                if (o is UnityEngine.Mesh m && m.vertexCount == vertexCount) return m;
            return null;
        }

        // 높이별 다리 단면 중심 (x, z). 발 아래는 발 중심, 회전축 위는 회전축 중심.
        private class LegAxis
        {
            public float[] heights;
            public Vector2[] centers;

            public Vector2 At(float y)
            {
                if (y <= heights[0]) return centers[0];
                for (int i = 1; i < heights.Length; i++)
                    if (y <= heights[i])
                        return Vector2.Lerp(centers[i - 1], centers[i], Mathf.InverseLerp(heights[i - 1], heights[i], y));
                return centers[centers.Length - 1];
            }
        }

        private static LegAxis TrackLeg(Vector3[] P, Vector3 foot, float pivotY, float radius, float centerX, bool left, float width)
        {
            const int steps = 10;
            var axis = new LegAxis { heights = new float[steps + 1], centers = new Vector2[steps + 1] };
            var current = new Vector2(foot.x, foot.z);
            float dy = (pivotY - foot.y) / steps;
            for (int k = 0; k <= steps; k++)
            {
                float y = foot.y + dy * k;
                float r = radius * (1f + 0.8f * k / steps);
                var sum = Vector2.zero;
                int count = 0;
                foreach (var p in P)
                {
                    if (Mathf.Abs(p.y - y) > dy * 0.75f) continue;
                    if ((p.x < centerX) != left || Mathf.Abs(p.x - centerX) < 0.04f * width) continue; // 반대쪽 다리·몸 가운데는 빼고
                    var q = new Vector2(p.x, p.z);
                    if ((q - current).magnitude > r) continue;
                    sum += q;
                    count++;
                }
                // 한 칸에 너무 많이 움직이지 않게 (몸통으로 빨려 들어가지 않게) 조금씩 따라간다.
                if (count > 3) current = Vector2.Lerp(current, sum / count, 0.6f);
                axis.heights[k] = y;
                axis.centers[k] = current;
            }
            return axis;
        }

        private static bool InQuadrant(Vector3 p, bool front, bool left, float centerX, float centerZ, float width)
        {
            if (front != (p.z >= centerZ)) return false;
            if (left != (p.x < centerX)) return false;
            return Mathf.Abs(p.x - centerX) > 0.08f * width; // 가운데(배·턱·꼬리)는 발이 아니다
        }

        // 뼈를 바인드 회전으로 돌려놓고 구운 정점이 원래 메시 정점(을 실제 그려지는 위치로 옮긴 것)과 같은지 본다.
        private static float VerifyBindPose(SkinnedMeshRenderer smr, Transform[] bones, Matrix4x4[] bind, Vector3[] vertices, Matrix4x4 meshToWorld)
        {
            var saved = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; i++) saved[i] = bones[i].localRotation;
            // 부모부터 차례로 바인드 행렬의 회전을 재현한다.
            var order = new List<int>();
            for (int i = 0; i < bones.Length; i++) order.Add(i);
            int Depth(Transform t) { int d = 0; while (t.parent != null) { t = t.parent; d++; } return d; }
            order.Sort((a, b) => Depth(bones[a]).CompareTo(Depth(bones[b])));
            foreach (int i in order) bones[i].rotation = (meshToWorld * bind[i]).rotation;

            // BakeMesh 결과는 SMR 노드 기준 좌표라 월드로 옮겨서 비교한다.
            var check = new UnityEngine.Mesh();
            smr.BakeMesh(check, false);
            var after = check.vertices;
            Object.DestroyImmediate(check);
            var smrToWorld = smr.transform.localToWorldMatrix;
            float maxError = 0f;
            for (int i = 0; i < vertices.Length; i++)
                maxError = Mathf.Max(maxError, (smrToWorld.MultiplyPoint3x4(after[i]) - meshToWorld.MultiplyPoint3x4(vertices[i])).magnitude);

            for (int i = 0; i < bones.Length; i++) bones[i].localRotation = saved[i];
            return maxError;
        }

        private static float SliceCenterY(Vector3[] points, float z, float bodyLength)
        {
            float sum = 0f;
            int count = 0;
            foreach (var p in points)
                if (Mathf.Abs(p.z - z) < 0.04f * bodyLength) { sum += p.y; count++; }
            return count > 0 ? sum / count : 0f;
        }

        private static bool UsesNonTemplateBone(BoneWeight w, Transform[] bones)
        {
            bool Check(int index, float weight) => weight > 0.01f && bones[index] != null && !TemplateBones.Contains(bones[index].name);
            return Check(w.boneIndex0, w.weight0) || Check(w.boneIndex1, w.weight1) || Check(w.boneIndex2, w.weight2) || Check(w.boneIndex3, w.weight3);
        }

        private static void Add(Dictionary<int, float> w, int index, float value)
        {
            if (index < 0 || value <= 0f) return;
            w[index] = (w.TryGetValue(index, out var v) ? v : 0f) + value;
        }

        // 가장 큰 4개만 남기고 합이 1이 되게 한다.
        private static BoneWeight ToBoneWeight(Dictionary<int, float> w)
        {
            var list = new List<KeyValuePair<int, float>>(w);
            list.Sort((a, b) => b.Value.CompareTo(a.Value));
            float total = 0f;
            for (int i = 0; i < Mathf.Min(4, list.Count); i++) total += list[i].Value;
            var result = new BoneWeight();
            if (total <= 0f) return result;
            for (int i = 0; i < Mathf.Min(4, list.Count); i++)
            {
                float v = list[i].Value / total;
                switch (i)
                {
                    case 0: result.boneIndex0 = list[i].Key; result.weight0 = v; break;
                    case 1: result.boneIndex1 = list[i].Key; result.weight1 = v; break;
                    case 2: result.boneIndex2 = list[i].Key; result.weight2 = v; break;
                    case 3: result.boneIndex3 = list[i].Key; result.weight3 = v; break;
                }
            }
            return result;
        }

        // GLSL smoothstep: edge0 -> 0, edge1 -> 1 (edge0 > edge1이면 반대 방향).
        private static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }
    }
}
