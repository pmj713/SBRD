using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MRD.EditorTools
{
    /// <summary>
    /// 몸이 일직선으로 길게 뻗은 정적(뼈 없는) 모델에 척추 뼈(Spine00~)를 심어서, SnakeLocomotion으로
    /// 뱀/용처럼 몸이 머리가 지나간 길을 따라가게 만들 수 있는 프리팹을 만든다.
    /// 결과 구조는 기존 뱀 모델(BabySnakeSlither 등)과 같다: 루트 = 머리 위치, 몸은 -Z 방향으로 뻗고,
    /// Spine00(머리) ~ SpineNN(꼬리 끝) 뼈가 루트 바로 밑에 나란히 붙는다.
    /// </summary>
    public static class SerpentRigBuilder
    {
        /// <param name="source">정적 메시 모델(GLB 등). 가장 긴 수평 축을 몸통 축으로 쓴다.</param>
        /// <param name="headAtPositiveEnd">null이면 단면이 더 굵은 쪽(머리/갈기)을 머리로 자동 판단한다.</param>
        /// <param name="targetLength">0보다 크면 몸 길이(머리~꼬리)가 이 값이 되도록 모델 전체를 균일하게 키우거나 줄인다.</param>
        public static GameObject Build(GameObject source, string meshAssetPath, string prefabPath, int boneCount = 24,
            bool? headAtPositiveEnd = null, float targetLength = 0f)
        {
            // 1) 모델 안의 모든 메시를 모델 루트 기준 좌표로 합친다.
            var instance = Object.Instantiate(source);
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            instance.transform.localScale = Vector3.one;

            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var triangles = new List<List<int>>();
            var materials = new List<Material>();
            foreach (var filter in instance.GetComponentsInChildren<MeshFilter>())
            {
                var mesh = filter.sharedMesh;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (mesh == null || renderer == null) continue;
                AppendMesh(mesh, filter.transform.localToWorldMatrix, renderer.sharedMaterials, vertices, normals, uvs, triangles, materials);
            }
            foreach (var skinned in instance.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                var baked = new UnityEngine.Mesh();
                skinned.BakeMesh(baked, true);
                var matrix = Matrix4x4.TRS(skinned.transform.position, skinned.transform.rotation, Vector3.one);
                AppendMesh(baked, matrix, skinned.sharedMaterials, vertices, normals, uvs, triangles, materials);
                Object.DestroyImmediate(baked);
            }
            Object.DestroyImmediate(instance);
            if (vertices.Count == 0) throw new System.InvalidOperationException("SerpentRigBuilder: 메시가 없는 모델입니다.");

            // 2) 몸통 축(가장 긴 수평 축)과 머리 쪽 끝을 정한다.
            var bounds = new Bounds(vertices[0], Vector3.zero);
            foreach (var v in vertices) bounds.Encapsulate(v);
            bool alongX = bounds.size.x >= bounds.size.z;
            Vector3 axis = alongX ? Vector3.right : Vector3.forward;
            float minS = alongX ? bounds.min.x : bounds.min.z;
            float maxS = alongX ? bounds.max.x : bounds.max.z;
            float length = maxS - minS;

            bool headPositive = headAtPositiveEnd ?? ThickerEndIsPositive(vertices, axis, minS, length);
            Vector3 headward = headPositive ? axis : -axis;
            float headS = headPositive ? maxS : minS;

            // 머리 끝이 원점, 몸이 -Z로 뻗고, 바닥(최저점)이 y=0이 되도록 옮기고 돌린다.
            // 수평(Y축) 회전만 쓴다 (FromToRotation은 정반대 방향일 때 모델을 뒤집을 수 있다).
            var rotation = Quaternion.Euler(0f, Vector3.SignedAngle(headward, Vector3.forward, Vector3.up), 0f);
            var headPoint = Vector3.Scale(axis, Vector3.one * headS) + new Vector3(alongX ? 0f : bounds.center.x, bounds.min.y, alongX ? bounds.center.z : 0f);
            float scale = targetLength > 0f ? targetLength / length : 1f;
            for (int i = 0; i < vertices.Count; i++)
            {
                vertices[i] = rotation * (vertices[i] - headPoint) * scale;
                normals[i] = rotation * normals[i];
            }
            length *= scale;

            // 3) 뼈를 몸 축을 따라 고르게 놓는다. 높이는 그 구간 단면의 중심 높이.
            var root = new GameObject(System.IO.Path.GetFileNameWithoutExtension(prefabPath));
            var bones = new Transform[boneCount];
            var sectionY = SectionCenterHeights(vertices, length, boneCount);
            for (int i = 0; i < boneCount; i++)
            {
                var bone = new GameObject($"Spine{i:00}").transform;
                bone.SetParent(root.transform, false);
                bone.localPosition = new Vector3(0f, sectionY[i], -length * i / (boneCount - 1));
                bones[i] = bone;
            }

            // 4) 각 꼭짓점을 몸 축 위치에 따라 이웃한 두 뼈에 선형으로 나눠 붙인다.
            var weights = new BoneWeight[vertices.Count];
            for (int i = 0; i < vertices.Count; i++)
            {
                float t = Mathf.Clamp01(-vertices[i].z / length) * (boneCount - 1);
                int b0 = Mathf.Min(Mathf.FloorToInt(t), boneCount - 1);
                int b1 = Mathf.Min(b0 + 1, boneCount - 1);
                float w1 = t - b0;
                weights[i] = new BoneWeight { boneIndex0 = b0, weight0 = 1f - w1, boneIndex1 = b1, weight1 = w1 };
            }

            var skinnedMesh = new UnityEngine.Mesh { name = root.name + "_Skinned" };
            skinnedMesh.indexFormat = vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            skinnedMesh.SetVertices(vertices);
            skinnedMesh.SetNormals(normals);
            skinnedMesh.SetUVs(0, uvs);
            skinnedMesh.subMeshCount = triangles.Count;
            for (int s = 0; s < triangles.Count; s++) skinnedMesh.SetTriangles(triangles[s], s);
            skinnedMesh.boneWeights = weights;
            var bindposes = new Matrix4x4[boneCount];
            for (int i = 0; i < boneCount; i++) bindposes[i] = bones[i].worldToLocalMatrix * root.transform.localToWorldMatrix;
            skinnedMesh.bindposes = bindposes;
            skinnedMesh.RecalculateBounds();
            skinnedMesh.RecalculateTangents();
            AssetDatabase.CreateAsset(skinnedMesh, meshAssetPath);

            var body = new GameObject("Body");
            body.transform.SetParent(root.transform, false);
            var smr = body.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh = AssetDatabase.LoadAssetAtPath<UnityEngine.Mesh>(meshAssetPath);
            smr.bones = bones;
            smr.rootBone = bones[0];
            smr.sharedMaterials = materials.ToArray();
            smr.updateWhenOffscreen = true;

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static void AppendMesh(UnityEngine.Mesh mesh, Matrix4x4 matrix, Material[] meshMaterials, List<Vector3> vertices,
            List<Vector3> normals, List<Vector2> uvs, List<List<int>> triangles, List<Material> materials)
        {
            int offset = vertices.Count;
            var v = mesh.vertices;
            var n = mesh.normals;
            var uv = mesh.uv;
            for (int i = 0; i < v.Length; i++)
            {
                vertices.Add(matrix.MultiplyPoint3x4(v[i]));
                normals.Add(n.Length == v.Length ? matrix.MultiplyVector(n[i]).normalized : Vector3.up);
                uvs.Add(uv.Length == v.Length ? uv[i] : Vector2.zero);
            }
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                var tris = mesh.GetTriangles(s);
                var list = new List<int>(tris.Length);
                foreach (var index in tris) list.Add(index + offset);
                triangles.Add(list);
                materials.Add(s < meshMaterials.Length ? meshMaterials[s] : (meshMaterials.Length > 0 ? meshMaterials[0] : null));
            }
        }

        // 양 끝 15% 구간의 단면 넓이(높이 x 폭)를 비교해서, 더 굵은 쪽(머리·갈기)이 +축 쪽인지 판단한다.
        private static bool ThickerEndIsPositive(List<Vector3> vertices, Vector3 axis, float minS, float length)
        {
            float SectionArea(bool positiveEnd)
            {
                float lo = positiveEnd ? minS + length * 0.85f : minS;
                float hi = positiveEnd ? minS + length : minS + length * 0.15f;
                float minY = float.MaxValue, maxY = float.MinValue, minW = float.MaxValue, maxW = float.MinValue;
                foreach (var v in vertices)
                {
                    float s = Vector3.Dot(v, axis);
                    if (s < lo || s > hi) continue;
                    float w = axis == Vector3.right ? v.z : v.x;
                    minY = Mathf.Min(minY, v.y); maxY = Mathf.Max(maxY, v.y);
                    minW = Mathf.Min(minW, w); maxW = Mathf.Max(maxW, w);
                }
                return maxY > minY ? (maxY - minY) * (maxW - minW) : 0f;
            }
            return SectionArea(true) >= SectionArea(false);
        }

        private static float[] SectionCenterHeights(List<Vector3> vertices, float length, int boneCount)
        {
            var sum = new float[boneCount];
            var count = new int[boneCount];
            foreach (var v in vertices)
            {
                int i = Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(-v.z / length) * (boneCount - 1)), 0, boneCount - 1);
                sum[i] += v.y;
                count[i]++;
            }
            var result = new float[boneCount];
            float last = 0f;
            for (int i = 0; i < boneCount; i++)
            {
                result[i] = count[i] > 0 ? sum[i] / count[i] : last;
                last = result[i];
            }
            return result;
        }
    }
}
