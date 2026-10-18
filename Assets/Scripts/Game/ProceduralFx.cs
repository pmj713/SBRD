using UnityEngine;

namespace MRD.Game
{
    /// <summary>
    /// 오오라·스킬 이펙트가 같이 쓰는 코드 생성 텍스처와 가산(빛나는) 머티리얼. 외부 아트 파일은 쓰지 않는다.
    /// </summary>
    public static class ProceduralFx
    {
        private static Texture2D _ring, _glow, _rune, _spark, _star, _beam, _shard, _frost, _crack;
        private static UnityEngine.Mesh _spike;
        private static float[] _crackAngles;

        public static Texture2D Ring => _ring != null ? _ring : (_ring = BuildRadialTexture(RingAlpha));
        public static Texture2D Glow => _glow != null ? _glow : (_glow = BuildRadialTexture(GlowAlpha));
        public static Texture2D Rune => _rune != null ? _rune : (_rune = BuildRadialTexture(RuneAlpha));
        public static Texture2D Spark => _spark != null ? _spark : (_spark = BuildRadialTexture(SparkAlpha, 64));
        /// <summary>다섯 갈래 별 (기절 표시).</summary>
        public static Texture2D Star => _star != null ? _star : (_star = BuildRadialTexture(StarAlpha, 128));
        /// <summary>날카로운 파편 조각 모양 고리 (방어력 감소 표시).</summary>
        public static Texture2D Shard => _shard != null ? _shard : (_shard = BuildRadialTexture(ShardAlpha));
        /// <summary>가운데가 밝고 양옆으로 사라지는 띠 (번개 줄기용, LineRenderer 폭 방향).</summary>
        public static Texture2D Beam => _beam != null ? _beam : (_beam = BuildBeamTexture());
        /// <summary>얼음판: 가장자리가 부드럽게 사라지는 원판 위에 가운데에서 뻗는 결정 줄무늬와 서리 얼룩.</summary>
        public static Texture2D Frost => _frost != null ? _frost : (_frost = BuildRadialTexture(FrostAlpha, 512));
        /// <summary>땅 갈라짐: 가운데에서 바깥으로 뻗으며 가지를 치는 금 (흰색 + 알파). CrackAngles가 굵은 금의 방향이다.</summary>
        public static Texture2D Crack { get { if (_crack == null) BuildCrackTexture(); return _crack; } }
        /// <summary>Crack 텍스처의 굵은 금 방향 (텍스처 u,v 평면의 라디안, u축 기준 반시계).</summary>
        public static float[] CrackAngles { get { if (_crack == null) BuildCrackTexture(); return _crackAngles; } }
        /// <summary>바닥에서 위(+Y)로 뾰족하게 솟은 육각 얼음 가시 (밑면 반지름 0.5, 높이 1, 피벗은 밑면 가운데).</summary>
        public static UnityEngine.Mesh Spike => _spike != null ? _spike : (_spike = BuildSpikeMesh());

        // URP 언릿 셰이더를 가산(Additive) 블렌드로 설정해서, 겹칠수록 밝게 빛나 보이게 한다.
        // 파티클·LineRenderer는 정점 색을 곱하는 파티클 셰이더를, 일반 메시(정점 색 없음)는 일반 언릿을 쓴다.
        public static Material CreateAdditiveMaterial(Texture2D texture, Color tint, bool forParticles = false)
        {
            var shader = Shader.Find(forParticles ? "Universal Render Pipeline/Particles/Unlit" : "Universal Render Pipeline/Unlit")
                         ?? Shader.Find("Sprites/Default");
            var material = new Material(shader) { mainTexture = texture };
            material.SetFloat("_Surface", 1f);   // Transparent
            material.SetFloat("_Blend", 2f);     // Additive
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.One);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", 0f);      // 양면
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            SetTint(material, tint);
            return material;
        }

        /// <summary>반투명(알파) 블렌드 머티리얼: 빛나지 않고 색 그대로 덮인다 (얼음판, 땅의 금, 돌 조각처럼 어둡거나 불투명한 것).</summary>
        /// <param name="lit">켜면 빛을 받아 면마다 명암이 생기는 Lit 셰이더 (얼음 가시, 돌 조각처럼 입체인 것).</param>
        public static Material CreateAlphaMaterial(Texture2D texture, Color color, bool forParticles = false, bool lit = false)
        {
            var shaderName = forParticles ? "Universal Render Pipeline/Particles/Unlit"
                : lit ? "Universal Render Pipeline/Lit" : "Universal Render Pipeline/Unlit";
            var shader = Shader.Find(shaderName) ?? Shader.Find("Sprites/Default");
            var material = new Material(shader);
            if (texture != null) material.mainTexture = texture;
            material.SetFloat("_Surface", 1f);   // Transparent
            material.SetFloat("_Blend", 0f);     // Alpha
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            SetTintAlpha(material, color, 1f);
            return material;
        }

        /// <summary>알파 블렌드 머티리얼의 색과 투명도 (color.a × alpha).</summary>
        public static void SetTintAlpha(Material material, Color color, float alpha)
        {
            if (material == null) return;
            color.a *= alpha;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
            material.color = color;
        }

        /// <summary>가산 블렌드라 색의 밝기가 곧 투명도다 (tint를 어둡게 하면 흐려진다).</summary>
        public static void SetTint(Material material, Color tint)
        {
            if (material == null) return;
            tint.a = 1f;
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", tint);
            material.color = tint;
        }

        // r: 중심 0 ~ 가장자리 1, angle: 라디안
        private static float RingAlpha(float r, float angle)
        {
            float core = Mathf.Exp(-Mathf.Pow((r - 0.82f) / 0.05f, 2f));        // 선명한 고리
            float halo = 0.45f * Mathf.Exp(-Mathf.Pow((r - 0.8f) / 0.16f, 2f)); // 고리 주변 번짐
            return Mathf.Clamp01(core + halo);
        }

        private static float GlowAlpha(float r, float angle) => Mathf.Clamp01(Mathf.Pow(1f - Mathf.Clamp01(r), 2.2f));

        // 얇은 이중 원 사이에 끊어진 룬 마디가 촘촘히 박힌 고리.
        private static float RuneAlpha(float r, float angle)
        {
            float outerLine = Mathf.Exp(-Mathf.Pow((r - 0.93f) / 0.018f, 2f));
            float innerLine = Mathf.Exp(-Mathf.Pow((r - 0.72f) / 0.018f, 2f));
            float band = Mathf.Exp(-Mathf.Pow((r - 0.825f) / 0.055f, 2f));
            float segments = Mathf.Repeat(angle / (Mathf.PI * 2f) * 24f, 1f);
            float notch = segments < 0.62f ? 1f : 0f;
            float tick = Mathf.Repeat(angle / (Mathf.PI * 2f) * 72f, 1f) < 0.3f ? 0.5f : 0f;
            return Mathf.Clamp01(outerLine + innerLine + band * notch * 0.55f + band * tick * 0.3f);
        }

        private static float SparkAlpha(float r, float angle) => Mathf.Clamp01(Mathf.Pow(1f - Mathf.Clamp01(r), 3f));

        // 다섯 갈래 별: 각도에 따라 반지름 경계가 출렁인다.
        private static float StarAlpha(float r, float angle)
        {
            float spikes = Mathf.Pow(Mathf.Abs(Mathf.Cos(angle * 2.5f)), 3f);
            float edge = 0.38f + 0.55f * spikes;
            float body = Mathf.Clamp01((edge - r) / 0.06f);
            float glow = 0.35f * Mathf.Clamp01(1f - r);
            return Mathf.Clamp01(body + glow * glow);
        }

        // 고리 둘레에 바깥으로 뾰족한 파편이 박힌 모양 (깨진 갑옷 느낌).
        private static float ShardAlpha(float r, float angle)
        {
            float seg = Mathf.Repeat(angle / (Mathf.PI * 2f) * 10f, 1f);
            float tooth = 1f - Mathf.Abs(seg - 0.5f) * 2f;            // 0..1 삼각형
            float outer = 0.72f + 0.24f * tooth;
            float inner = 0.62f;
            float band = r > inner && r < outer ? 1f : 0f;
            float soft = Mathf.Exp(-Mathf.Pow((r - inner) / 0.03f, 2f));
            return Mathf.Clamp01(band * 0.85f + soft * 0.6f);
        }

        // 얼음판: 안쪽은 반투명하게 차 있고 가장자리로 갈수록 옅어진다. 가운데서 뻗는 결정 줄무늬와 얼룩이 겹친다.
        private static float FrostAlpha(float r, float angle)
        {
            float fill = 0.55f * (1f - Mathf.SmoothStep(0.78f, 1f, r));
            float rim = 0.35f * Mathf.Exp(-Mathf.Pow((r - 0.86f) / 0.06f, 2f));
            float spokes = Mathf.Pow(Mathf.Abs(Mathf.Sin(angle * 9f + Mathf.Sin(angle * 23f) * 0.6f)), 18f) * 0.45f * Mathf.SmoothStep(0.05f, 0.4f, r);
            float speckle = Hash(Mathf.Floor(r * 40f), Mathf.Floor(angle * 30f)) > 0.82f ? 0.25f : 0f;
            return Mathf.Clamp01(fill + rim + (spokes + speckle) * (1f - Mathf.SmoothStep(0.85f, 1f, r)));
        }

        private static float Hash(float a, float b)
        {
            float h = Mathf.Sin(a * 127.1f + b * 311.7f) * 43758.5453f;
            return h - Mathf.Floor(h);
        }

        // 가운데에서 바깥으로 뻗는 굵은 금 7개와, 거기서 갈라지는 잔금을 원을 찍어 그린다.
        private static void BuildCrackTexture()
        {
            const int size = 512;
            var alpha = new float[size * size];
            var rng = new System.Random(7);

            void Stamp(float u, float v, float radius)
            {
                int cx = Mathf.RoundToInt(u * (size - 1)), cy = Mathf.RoundToInt(v * (size - 1));
                int rad = Mathf.CeilToInt(radius * size) + 1;
                for (int y = cy - rad; y <= cy + rad; y++)
                {
                    if (y < 0 || y >= size) continue;
                    for (int x = cx - rad; x <= cx + rad; x++)
                    {
                        if (x < 0 || x >= size) continue;
                        float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) / size;
                        float a = Mathf.Clamp01(1.5f * (1f - d / Mathf.Max(0.0005f, radius)));
                        int i = y * size + x;
                        if (a > alpha[i]) alpha[i] = a;
                    }
                }
            }

            void Walk(float u, float v, float angle, float length, float width, int depth)
            {
                const float step = 0.005f;
                int steps = Mathf.CeilToInt(length / step);
                float heading = angle;
                for (int k = 0; k < steps; k++)
                {
                    float t = k / (float)steps;
                    // 큰 방향은 유지하면서 지그재그로 꺾인다.
                    heading = angle + ((float)rng.NextDouble() - 0.5f) * 0.9f;
                    u += Mathf.Cos(heading) * step;
                    v += Mathf.Sin(heading) * step;
                    float du = u - 0.5f, dv = v - 0.5f;
                    if (du * du + dv * dv > 0.47f * 0.47f) break; // 원 밖으로는 안 나간다
                    Stamp(u, v, width * (1f - 0.75f * t));
                    if (depth < 2 && rng.NextDouble() < 0.03)
                    {
                        float turn = (rng.NextDouble() < 0.5 ? -1f : 1f) * (0.45f + (float)rng.NextDouble() * 0.6f);
                        Walk(u, v, angle + turn, length * (0.2f + (float)rng.NextDouble() * 0.25f), width * 0.55f, depth + 1);
                    }
                }
            }

            const int mainCracks = 7;
            _crackAngles = new float[mainCracks];
            for (int c = 0; c < mainCracks; c++)
            {
                float a = c * Mathf.PI * 2f / mainCracks + ((float)rng.NextDouble() - 0.5f) * 0.5f;
                _crackAngles[c] = a;
                Walk(0.5f, 0.5f, a, 0.46f, 0.013f, 0);
            }
            Stamp(0.5f, 0.5f, 0.03f); // 가운데 움푹 꺼진 곳

            var pixels = new Color32[size * size];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color(1f, 1f, 1f, alpha[i]);
            _crack = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "FxCrack",
            };
            _crack.SetPixels32(pixels);
            _crack.Apply(true, true);
        }

        private static UnityEngine.Mesh BuildSpikeMesh()
        {
            const int sides = 6;
            var vertices = new System.Collections.Generic.List<Vector3>();
            var triangles = new System.Collections.Generic.List<int>();
            var tip = new Vector3(0f, 1f, 0f);
            for (int i = 0; i < sides; i++)
            {
                float a0 = i * Mathf.PI * 2f / sides, a1 = (i + 1) * Mathf.PI * 2f / sides;
                var p0 = new Vector3(Mathf.Cos(a0) * 0.5f, 0f, Mathf.Sin(a0) * 0.5f);
                var p1 = new Vector3(Mathf.Cos(a1) * 0.5f, 0f, Mathf.Sin(a1) * 0.5f);
                int b = vertices.Count;
                // 면마다 꼭짓점을 따로 둬서 각진 결정처럼 보이게 한다.
                vertices.Add(p0);
                vertices.Add(tip);
                vertices.Add(p1);
                triangles.Add(b);
                triangles.Add(b + 1);
                triangles.Add(b + 2);
            }
            var mesh = new UnityEngine.Mesh { name = "FxSpike" };
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        public static Texture2D BuildRadialTexture(System.Func<float, float, float> alphaAt, int size = 256)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "FxGenerated",
            };
            var pixels = new Color32[size * size];
            float half = (size - 1) / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = r > 1f ? 0f : alphaAt(r, Mathf.Atan2(dy, dx) + Mathf.PI);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, a);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private static Texture2D BuildBeamTexture()
        {
            const int w = 8, h = 64;
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                name = "FxBeam",
            };
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                float v = Mathf.Abs(y / (h - 1f) * 2f - 1f);            // 가운데 0 ~ 가장자리 1
                float a = Mathf.Clamp01(Mathf.Exp(-v * v * 6f) + (v < 0.18f ? 0.6f : 0f));
                for (int x = 0; x < w; x++) pixels[y * w + x] = new Color(1f, 1f, 1f, a);
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }
    }
}
