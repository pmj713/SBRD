using System.Collections.Generic;
using System.Runtime.CompilerServices;
using MRD.Data;

namespace MRD.Game
{
    /// <summary>
    /// 필드에서 빼서 창고에 넣어 둔 유닛 수량 (노말~레어만 보관 가능).
    /// 보관 중인 유닛도 여전히 보유(PlayerInventory) 중이라 조합 재료로 쓸 수 있고, 꺼내면 다시 필드에 선다.
    /// </summary>
    public class UnitStorage
    {
        private sealed class ReferenceComparer : IEqualityComparer<CharacterData>
        {
            public bool Equals(CharacterData a, CharacterData b) => ReferenceEquals(a, b);
            public int GetHashCode(CharacterData obj) => RuntimeHelpers.GetHashCode(obj);
        }

        private readonly Dictionary<CharacterData, int> _counts = new Dictionary<CharacterData, int>(new ReferenceComparer());

        /// <summary>창고에 넣을 수 있는 등급인지 (노말·매직·레어).</summary>
        public static bool CanStore(CharacterData data) => data != null && data.rarity <= Rarity.Rare;

        public int GetCount(CharacterData data) => data != null && _counts.TryGetValue(data, out var count) ? count : 0;

        public void Add(CharacterData data, int amount)
        {
            if (data == null || amount <= 0) return;
            _counts[data] = GetCount(data) + amount;
        }

        /// <summary>최대 amount마리를 꺼낸다. 실제로 꺼낸 수를 돌려준다.</summary>
        public int Remove(CharacterData data, int amount)
        {
            int removed = System.Math.Min(GetCount(data), System.Math.Max(0, amount));
            if (removed > 0) _counts[data] -= removed;
            return removed;
        }
    }
}
