using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using MRD.Control;

namespace MRD.EditorTools
{
    /// <summary>
    /// 꼬리 없는 몸통 프리팹에 따로 만든 꼬리 모델을 여러 개(구미호 = 9개) 부채꼴로 붙인다.
    /// - 꼬리 모델에서 굵은 뿌리 쪽과 끝 쪽을 찾아, 뿌리를 원점·뿌리→끝을 +Y로 맞춘 꼬리 하나를 만든다.
    /// - 엉덩이 뼈(Hips) 아래 엉덩이 뒤쪽 끝에 "TailFan"을 두고, 꼬리를 좌우로 펼치면서 가운데일수록 높이 세운다.
    /// - 꼬리마다 따로 흔들리도록 프리팹 루트에 TailFanSway를 붙인다.
    /// 다시 돌리면 기존 TailFan을 지우고 새로 만든다.
    /// </summary>
    public static class TailFanAssembler
    {
        public static string Assemble(string prefabPath, string tailModelPath, int count, float tailLengthRatio,
            float spreadDegrees, float edgeElevation, float centerElevation)
        {
            var tailModel = AssetDatabase.LoadAssetAtPath<GameObject>(tailModelPath);
            if (tailModel == null) return "꼬리 모델 없음";
            if (!AnalyzeTail(tailModel, out var tailBase, out var tailDir, out var bow, out float tailLength))
                return "꼬리 모양 분석 실패";

            var root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var smr = root.GetComponentInChildren<SkinnedMeshRenderer>();
                Transform hips = null;
                foreach (var t in root.GetComponentsInChildren<Transform>(true))
                {
                    if (t.name == "Hips" && hips == null) hips = t;
                    if (t.name == "TailFan") Object.DestroyImmediate(t.gameObject);
                }
                if (smr == null || hips == null) return "몸통 메시/엉덩이 뼈 없음";
                foreach (var old in root.GetComponents<TailFanSway>()) Object.DestroyImmediate(old);

                // 엉덩이 끝: 기본 자세에서 가장 뒤쪽(-z) 정점들 중 가운데 위쪽의 중심
                var baked = new UnityEngine.Mesh();
                smr.BakeMesh(baked, true);
                var verts = baked.vertices;
                Object.DestroyImmediate(baked);
                var pts = new Vector3[verts.Length];
                Vector3 mn = Vector3.one * float.MaxValue, mx = Vector3.one * float.MinValue;
                for (int i = 0; i < verts.Length; i++)
                {
                    pts[i] = root.transform.InverseTransformPoint(smr.transform.TransformPoint(verts[i]));
                    mn = Vector3.Min(mn, pts[i]);
                    mx = Vector3.Max(mx, pts[i]);
                }
                float bodyLength = mx.z - mn.z;
                float height = mx.y - mn.y;
                var rumpSum = Vector3.zero;
                int rumpCount = 0;
                foreach (var p in pts)
                {
                    if (p.z > mn.z + 0.08f * bodyLength) continue;
                    if (p.y < mn.y + 0.45f * height) continue; // 뒷다리 말고 엉덩이 위쪽
                    rumpSum += p;
                    rumpCount++;
                }
                if (rumpCount == 0) return "엉덩이 위치를 찾지 못함";
                var rump = rumpSum / rumpCount + new Vector3(0f, 0f, 0.03f * bodyLength); // 살짝 안쪽에 꽂아서 이음매를 가린다

                var fan = new GameObject("TailFan");
                fan.transform.SetParent(hips, false);
                fan.transform.position = root.transform.TransformPoint(rump);
                fan.transform.rotation = root.transform.rotation;

                float scale = tailLengthRatio * bodyLength / tailLength;
                // 꼬리 모델 -> 꼬리 공간(뿌리 = 원점, 뿌리→끝 = +Y, 오목한 쪽 = +Z)
                var modelToTail = Quaternion.Inverse(Quaternion.LookRotation(-bow, tailDir));

                var tails = new List<Transform>();
                for (int i = 0; i < count; i++)
                {
                    float t = count == 1 ? 0f : (float)i / (count - 1) * 2f - 1f; // -1 ~ 1
                    float yaw = t * spreadDegrees;
                    float elevation = Mathf.Lerp(centerElevation, edgeElevation, Mathf.Abs(t));
                    var dir = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(elevation, 0f, 0f) * Vector3.back;
                    // 꼬리 끝이 위로 말려 올라가게 오목한 쪽을 위(가운데 꼬리는 뒤)로 둔다
                    var curl = Vector3.ProjectOnPlane(Vector3.up, dir);
                    if (curl.sqrMagnitude < 0.01f) curl = Vector3.back;

                    var pivot = new GameObject($"Tail{i + 1}");
                    pivot.transform.SetParent(fan.transform, false);
                    pivot.transform.localPosition = new Vector3(t * 0.04f * bodyLength, 0f, 0f); // 뿌리를 살짝 좌우로 벌린다
                    pivot.transform.localRotation = Quaternion.LookRotation(curl.normalized, dir);

                    var mesh = (GameObject)PrefabUtility.InstantiatePrefab(tailModel, pivot.transform);
                    mesh.name = "TailMesh";
                    mesh.transform.localRotation = modelToTail;
                    mesh.transform.localScale = Vector3.one * scale;
                    mesh.transform.localPosition = -(modelToTail * (tailBase * scale));
                    tails.Add(pivot.transform);
                }

                var sway = root.AddComponent<TailFanSway>();
                sway.SetTails(tails);
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                return $"꼬리 {count}개 부착 (엉덩이 {rump:F3}, 꼬리 길이 {tailLength:F3} -> 배율 {scale:F2})";
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // 꼬리 모델 공간에서: 가장 먼 두 끝 중 굵은 쪽 = 뿌리. 뿌리→끝 방향, 휘어진 쪽(가운데가 직선에서 벗어난 방향), 길이.
        private static bool AnalyzeTail(GameObject model, out Vector3 tailBase, out Vector3 dir, out Vector3 bow, out float length)
        {
            tailBase = Vector3.zero; dir = Vector3.up; bow = Vector3.right; length = 1f;
            var pts = new List<Vector3>();
            var rootInverse = model.transform.worldToLocalMatrix;
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                var m = rootInverse * mf.transform.localToWorldMatrix;
                foreach (var v in mf.sharedMesh.vertices) pts.Add(m.MultiplyPoint3x4(v));
            }
            foreach (var sm in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var m = rootInverse * sm.transform.localToWorldMatrix;
                foreach (var v in sm.sharedMesh.vertices) pts.Add(m.MultiplyPoint3x4(v));
            }
            if (pts.Count < 10) return false;

            var center = Vector3.zero;
            foreach (var p in pts) center += p / pts.Count;
            Vector3 a = pts[0];
            float best = 0f;
            foreach (var p in pts) { float d = (p - center).sqrMagnitude; if (d > best) { best = d; a = p; } }
            Vector3 b = a;
            best = 0f;
            foreach (var p in pts) { float d = (p - a).sqrMagnitude; if (d > best) { best = d; b = p; } }
            float span = (b - a).magnitude;

            // 각 끝에서 길이의 20% 안쪽 정점들의 중심과 퍼짐(굵기)
            Vector3 EndCenter(Vector3 end, out float radius)
            {
                var sum = Vector3.zero; int n = 0;
                foreach (var p in pts) if ((p - end).magnitude < span * 0.2f) { sum += p; n++; }
                var c = n > 0 ? sum / n : end;
                radius = 0f;
                foreach (var p in pts) if ((p - end).magnitude < span * 0.2f) radius += (p - c).magnitude / Mathf.Max(1, n);
                return c;
            }
            var ca = EndCenter(a, out float ra);
            var cb = EndCenter(b, out float rb);
            var baseCenter = ra >= rb ? ca : cb;
            var tipPoint = ra >= rb ? b : a;
            tailBase = baseCenter;
            dir = (tipPoint - baseCenter).normalized;
            length = (tipPoint - baseCenter).magnitude;

            // 가운데 단면의 중심이 뿌리-끝 직선에서 벗어난 쪽 = 볼록한 쪽(bow)
            var mid = (baseCenter + tipPoint) * 0.5f;
            var midSum = Vector3.zero; int midCount = 0;
            foreach (var p in pts)
            {
                float s = Vector3.Dot(p - baseCenter, dir) / length;
                if (s > 0.4f && s < 0.6f) { midSum += p; midCount++; }
            }
            var offset = midCount > 0 ? Vector3.ProjectOnPlane(midSum / midCount - mid, dir) : Vector3.zero;
            bow = offset.sqrMagnitude > 1e-8f ? offset.normalized : Vector3.ProjectOnPlane(Vector3.right, dir).normalized;
            return true;
        }
    }
}
