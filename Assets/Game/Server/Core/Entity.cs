using System;

namespace Game.Server.Core
{
    /// <summary>
    /// 实体句柄：只包含一个字符串 Id（GUID，32 位十六进制），本身不携带任何数据。
    /// Id 由 <see cref="World.CreateEntity"/> 生成，也用于存档中标识实体（同时是场景里实体对应 GameObject 的名称）。
    /// <see cref="Null"/>（以及 default）的 Id 为空字符串。
    /// </summary>
    public readonly struct Entity : IEquatable<Entity>, IComparable<Entity>
    {
        public readonly string Id;

        public static readonly Entity Null = new Entity(string.Empty);

        public Entity(string id)
        {
            Id = id;
        }

        /// <summary>生成一个新的实体 Id（GUID 的 32 位十六进制字符串）。</summary>
        public static string NewId()
        {
            return Guid.NewGuid().ToString("N");
        }

        public bool IsNull => string.IsNullOrEmpty(Id);

        /// <summary>判断字符串是否是合法的实体 Id（<see cref="NewId"/> 生成的 GUID 32 位十六进制格式）。</summary>
        public static bool IsValidId(string id)
        {
            return !string.IsNullOrEmpty(id) && Guid.TryParseExact(id, "N", out _);
        }

        // 与场景中实体对应 GameObject 的名称保持一致
        public override string ToString()
        {
            return Id ?? string.Empty;
        }

        public bool Equals(Entity other)
        {
            return string.Equals(Id ?? string.Empty, other.Id ?? string.Empty, StringComparison.Ordinal);
        }

        public override bool Equals(object obj)
        {
            return obj is Entity other && Equals(other);
        }

        public override int GetHashCode()
        {
            return StringComparer.Ordinal.GetHashCode(Id ?? string.Empty);
        }

        /// <summary>按 Id 的序数比较排序（遍历、结算顺序用，保证确定性）。</summary>
        public int CompareTo(Entity other)
        {
            return string.CompareOrdinal(Id ?? string.Empty, other.Id ?? string.Empty);
        }

        public static bool operator ==(Entity a, Entity b)
        {
            return a.Equals(b);
        }

        public static bool operator !=(Entity a, Entity b)
        {
            return !a.Equals(b);
        }
    }
}