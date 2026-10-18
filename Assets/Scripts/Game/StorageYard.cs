using System;
using System.Collections.Generic;
using UnityEngine;
using MRD.Data;
using MRD.Gacha;
using MRD.Building;

namespace MRD.Game
{
    /// <summary>
    /// 몬스터 순찰 경로 아래쪽 바닥에 노말~레어 유닛마다 하나씩 깔린 창고 칸.
    /// 보관 수가 있으면 칸 위에 그 유닛 모형과 "x수량"이 보이고, 칸을 누르면 그 유닛의 창고 정보창이 열린다.
    /// 실제 보관 수량은 GameManager.Storage가 들고 있고, 여기서는 보여주기와 클릭만 담당한다.
    /// </summary>
    public class StorageYard : MonoBehaviour
    {
        private const float CellSpacing = 2.4f;
        private const float RowSpacing = 2.6f;
        private const float PadSize = 2.0f;

        private class Cell
        {
            public CharacterData data;
            public Transform root;
            public TextMesh countLabel;
            public Transform model;
        }

        private readonly List<Cell> _cells = new List<Cell>();
        private GameManager _game;

        /// <summary>창고 칸을 누르면 발생 (그 칸의 유닛).</summary>
        public event Action<CharacterData> OnCellClicked;

        /// <param name="rowCenter">첫 줄(노말)의 가운데 위치. 매직·레어 줄은 그 아래(-Z, 화면 아래쪽)로 쌓인다.</param>
        public void Build(GameManager game, CharacterDatabase database, Vector3 rowCenter)
        {
            _game = game;
            _game.OnStorageChanged += Refresh;

            var rows = new[] { Rarity.Normal, Rarity.Magic, Rarity.Rare };
            for (int r = 0; r < rows.Length; r++)
            {
                var units = new List<CharacterData>();
                foreach (var c in database.allCharacters)
                    if (c != null && c.rarity == rows[r]) units.Add(c);
                units.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

                float startX = rowCenter.x - (units.Count - 1) * CellSpacing / 2f;
                for (int i = 0; i < units.Count; i++)
                {
                    var pos = new Vector3(startX + i * CellSpacing, 0f, rowCenter.z - r * RowSpacing);
                    _cells.Add(CreateCell(units[i], pos));
                }
            }
            Refresh();
        }

        private Cell CreateCell(CharacterData data, Vector3 position)
        {
            var root = new GameObject("Storage_" + data.name).transform;
            root.SetParent(transform, false);
            root.position = position;

            // 클릭 판정용 칸 (콜라이더 있는 납작한 큐브). 등급 색으로 칠한다.
            var pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
            pad.name = "Pad";
            pad.transform.SetParent(root, false);
            pad.transform.localScale = new Vector3(PadSize, 0.12f, PadSize);
            pad.transform.localPosition = new Vector3(0f, 0.06f, 0f);
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            pad.GetComponent<Renderer>().material = new Material(shader) { color = RarityColor(data.rarity) };
            pad.AddComponent<BuildingClickTarget>().OnClicked += () => OnCellClicked?.Invoke(data);

            CreateLabel(root, data.characterName, new Vector3(0f, 0.14f, -0.72f), 0.09f, Color.white);
            var count = CreateLabel(root, "", new Vector3(0.62f, 0.14f, 0.62f), 0.11f, new Color(1f, 0.92f, 0.4f));

            return new Cell { data = data, root = root, countLabel = count };
        }

        // 보관 수가 있는 칸에만 작은 모형과 수량을 띄운다.
        private void Refresh()
        {
            foreach (var cell in _cells)
            {
                int count = _game.Storage.GetCount(cell.data);
                cell.countLabel.text = count > 0 ? "x" + count : "";

                if (count > 0 && cell.model == null)
                {
                    var holder = new GameObject("Model").transform;
                    holder.SetParent(cell.root, false);
                    holder.localPosition = new Vector3(0f, 0.12f, 0.1f);
                    UnitVisual.AttachVisual(holder, cell.data.visualPrefab, RarityColor(cell.data.rarity), 0.75f);
                    cell.model = holder;
                }
                else if (count == 0 && cell.model != null)
                {
                    Destroy(cell.model.gameObject);
                    cell.model = null;
                }
            }
        }

        private static TextMesh CreateLabel(Transform parent, string text, Vector3 localPosition, float size, Color color)
        {
            var go = new GameObject("Label");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(60f, 0f, 0f); // 위에서 비스듬히 내려다보는 카메라 쪽으로 눕힌다
            var mesh = go.AddComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            mesh.font = font;
            mesh.GetComponent<MeshRenderer>().material = font.material;
            mesh.text = text;
            mesh.fontSize = 48;
            mesh.characterSize = size;
            mesh.anchor = TextAnchor.MiddleCenter;
            mesh.alignment = TextAlignment.Center;
            mesh.color = color;
            return mesh;
        }

        private static Color RarityColor(Rarity rarity) => rarity switch
        {
            Rarity.Magic => new Color(0.2f, 0.35f, 0.6f),
            Rarity.Rare => new Color(0.6f, 0.5f, 0.15f),
            _ => new Color(0.35f, 0.35f, 0.38f),
        };
    }
}
