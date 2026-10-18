using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MRD.EditorTools
{
    /// <summary>
    /// 사람형 뼈대(LeftArm/LeftForeArm/LeftHand, LeftUpLeg/LeftLeg/LeftFoot/LeftToeBase)를 쓰는 모델의 팔다리를 굵게 만든다.
    /// 바인드 자세에서 각 정점을 가장 가까운 팔다리 뼈 마디의 축으로부터 바깥쪽(축에 수직인 방향)으로만 밀어내므로
    /// 길이는 그대로고 두께만 factor배가 된다. 몸통과 만나는 어깨/엉덩이 쪽은 서서히 원래 두께로 이어지게 한다.
    /// 결과 메시는 원본 옆에 *_Thick.asset으로 저장하고 프리팹이 그걸 쓰게 바꾼다 (원본 glb는 그대로).
    /// </summary>
    public static class LimbThickener
    {
        private static readonly string[][] Chains =
        {
            new[] { "LeftArm", "LeftForeArm", "LeftHand" },
            new[] { "RightArm", "RightForeArm", "RightHand" },
            new[] { "LeftUpLeg", "LeftLeg", "LeftFoot", "LeftToeBase" },
            new[] { "RightUpLeg", "RightLeg", "RightFoot", "RightToeBase" },
        };

        public static string Thicken(string prefabPath, float factor)
        {
            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                var smr = root.GetComponentInChildren<SkinnedMeshRenderer>();
                if (smr == null) return "메시 없음";
                var bones = smr.bones;
                var index = new Dictionary<string, int>();
                for (int i = 0; i < bones.Length; i++) if (bones[i] != null) index[bones[i].name] = i;

                var source = smr.sharedMesh;
                string sourcePath = AssetDatabase.GetAssetPath(source);
                // 이미 굵게 만든 메시면 원본에서 다시 만든다 (두 번 돌려도 계속 굵어지지 않게).
                if (sourcePath.EndsWith("_Thick.asset"))
                {
                    source = FindOriginal(sourcePath, source.vertexCount);
                    if (source == null) return "원본 메시를 찾지 못함";
                    sourcePath = AssetDatabase.GetAssetPath(source);
                }

                var bindposes = source.bindposes;
                Vector3 BindPos(int bone) => bindposes[bone].inverse.GetColumn(3);

                // 마디: (뼈 index, 시작점, 끝점, 뿌리 마디인지)
                var segments = new List<(int bone, Vector3 a, Vector3 b, bool rootSegment)>();
                var limbBones = new HashSet<int>();
                foreach (var chain in Chains)
                {
                    var ids = new List<int>();
                    foreach (var name in chain) if (index.TryGetValue(name, out int id)) ids.Add(id);
                    if (ids.Count < 2) continue;
                    for (int k = 0; k < ids.Count; k++)
                    {
                        limbBones.Add(ids[k]);
                        Vector3 a = BindPos(ids[k]);
                        Vector3 b = k + 1 < ids.Count
                            ? BindPos(ids[k + 1])
                            : a + (a - BindPos(ids[k - 1])) * 0.6f; // 끝 마디(손/발끝)는 앞 마디 방향으로 조금 늘려서 쓴다
                        segments.Add((ids[k], a, b, k == 0));
                    }
                }
                if (segments.Count == 0) return "사람형 팔다리 뼈가 없어 건너뜀";

                var vertices = source.vertices;
                var weights = source.boneWeights;
                var result = new Vector3[vertices.Length];
                int moved = 0;
                for (int i = 0; i < vertices.Length; i++)
                {
                    var v = vertices[i];
                    var w = weights[i];
                    float limbWeight = LimbWeight(w, limbBones);
                    result[i] = v;
                    if (limbWeight < 0.05f) continue;

                    // 가장 가까운 팔다리 마디 (이 정점이 붙은 뼈의 마디 중에서 고른다)
                    float best = float.MaxValue;
                    Vector3 axisPoint = v;
                    float rootRamp = 1f;
                    foreach (var s in segments)
                    {
                        if (!Uses(w, s.bone)) continue;
                        var ab = s.b - s.a;
                        float t = Mathf.Clamp01(Vector3.Dot(v - s.a, ab) / Mathf.Max(1e-8f, ab.sqrMagnitude));
                        var p = s.a + ab * t;
                        float d = (v - p).sqrMagnitude;
                        if (d < best)
                        {
                            best = d;
                            axisPoint = p;
                            // 어깨/엉덩이 바로 아래(뿌리 마디의 앞 30%)는 몸통과 이어지도록 원래 두께에서 서서히 굵어진다
                            rootRamp = s.rootSegment ? Mathf.SmoothStep(0f, 1f, t / 0.3f) : 1f;
                        }
                    }
                    if (best == float.MaxValue) continue;

                    float scale = 1f + (factor - 1f) * limbWeight * rootRamp;
                    result[i] = axisPoint + (v - axisPoint) * scale;
                    moved++;
                }

                var mesh = Object.Instantiate(source);
                mesh.name = System.IO.Path.GetFileNameWithoutExtension(sourcePath) + "_Thick";
                mesh.vertices = result;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                string outPath = System.IO.Path.GetDirectoryName(sourcePath).Replace('\\', '/') + "/" + mesh.name + ".asset";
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
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                AssetDatabase.SaveAssets();
                return $"팔다리 정점 {moved}개를 {factor:0.##}배 굵게 -> {outPath}";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static UnityEngine.Mesh FindOriginal(string thickPath, int vertexCount)
        {
            string dir = System.IO.Path.GetDirectoryName(thickPath).Replace('\\', '/');
            string name = System.IO.Path.GetFileNameWithoutExtension(thickPath);
            name = name.Substring(0, name.Length - "_Thick".Length);
            var asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Mesh>(dir + "/" + name + ".asset");
            if (asset != null) return asset;
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(dir + "/" + name + ".glb"))
                if (o is UnityEngine.Mesh m && m.vertexCount == vertexCount) return m;
            return null;
        }

        private static float LimbWeight(BoneWeight w, HashSet<int> limb)
        {
            float sum = 0f;
            if (limb.Contains(w.boneIndex0)) sum += w.weight0;
            if (limb.Contains(w.boneIndex1)) sum += w.weight1;
            if (limb.Contains(w.boneIndex2)) sum += w.weight2;
            if (limb.Contains(w.boneIndex3)) sum += w.weight3;
            return sum;
        }

        private static bool Uses(BoneWeight w, int bone) =>
            (w.boneIndex0 == bone && w.weight0 > 0f) || (w.boneIndex1 == bone && w.weight1 > 0f) ||
            (w.boneIndex2 == bone && w.weight2 > 0f) || (w.boneIndex3 == bone && w.weight3 > 0f);
    }
}
