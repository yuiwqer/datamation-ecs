using System;
using System.Collections.Generic;
using System.Text;

namespace Game.Server.Core
{
    /// <summary>
    /// 世界快照：某个时刻整个世界的数据化拷贝（实体 Id（GUID）→ 组件名 → JSON 字符串）。
    /// 由 <see cref="World.CaptureSnapshot"/> 生成，交给 <see cref="World.RestoreSnapshot"/> 还原；
    /// 快照里的字典都是拷贝，之后世界里的组件变化不会影响快照。
    /// </summary>
    public sealed class WorldSnapshot
    {
        /// <summary>快照文本的格式版本（<see cref="ToText"/> 首行；<see cref="Parse"/> 只认这个版本）。</summary>
        public const string FormatVersion = "v2";

        private readonly SortedDictionary<string, Dictionary<string, string>> _entities =
            new SortedDictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

        /// <summary>快照里的实体数量。</summary>
        public int Count => _entities.Count;

        /// <summary>快照里的全部实体 Id（按序数升序）。</summary>
        public IEnumerable<string> EntityIds => _entities.Keys;

        /// <summary>全部实体数据（实体 Id → 组件名 → JSON 字符串；按实体 Id 升序）。</summary>
        public IReadOnlyDictionary<string, Dictionary<string, string>> Entities => _entities;

        /// <summary>取某实体的组件字典（组件名 → JSON 字符串）。</summary>
        public bool TryGet(string entityId, out Dictionary<string, string> components)
        {
            if (string.IsNullOrEmpty(entityId))
            {
                components = null;
                return false;
            }

            return _entities.TryGetValue(entityId, out components);
        }

        /// <summary>快照里是否包含该实体（GUID）。</summary>
        public bool Contains(string entityId)
        {
            return !string.IsNullOrEmpty(entityId) && _entities.ContainsKey(entityId);
        }

        internal void Set(string entityId, Dictionary<string, string> components)
        {
            if (string.IsNullOrEmpty(entityId))
                throw new ArgumentException("实体 Id 不能为空", nameof(entityId));

            _entities[entityId] = components ?? new Dictionary<string, string>(StringComparer.Ordinal);
        }

        // ---------------------------------------------------------------- 文本序列化（存进世界存档）

        /// <summary>
        /// 序列化成文本：首行格式版本（<see cref="FormatVersion"/>），之后每行一个实体：
        /// <c>实体Id|组件名=JSON|组件名=JSON…</c>（实体按 Id 升序，组件按名字典顺序）；
        /// 值用 <see cref="Uri.EscapeDataString"/> 转义（保证不会出现 | = 换行）；没有组件的实体也会输出一行。
        /// 空快照返回空字符串。与 <see cref="Parse"/> 成对，供世界存档（WorldSave.StateData）保存 ECS 世界状态。
        /// </summary>
        public string ToText()
        {
            if (_entities.Count == 0)
                return string.Empty;

            var sb = new StringBuilder();
            sb.Append(FormatVersion);

            foreach (KeyValuePair<string, Dictionary<string, string>> entity in _entities)
            {
                sb.Append('\n').Append(entity.Key);

                Dictionary<string, string> components = entity.Value;
                if (components == null)
                    continue;

                foreach (KeyValuePair<string, string> pair in components)
                {
                    string key = pair.Key;
                    if (string.IsNullOrEmpty(key) || key.IndexOf('|') >= 0 || key.IndexOf('=') >= 0 ||
                        key.IndexOf('\n') >= 0 || key.IndexOf('\r') >= 0)
                        continue;

                    sb.Append('|').Append(key).Append('=').Append(Uri.EscapeDataString(pair.Value ?? string.Empty));
                }
            }

            return sb.ToString();
        }

        /// <summary>
        /// 解析 <see cref="ToText"/> 生成的文本；null、空串、版本不符（例如旧版 1|… 逐字段文本）返回空快照；
        /// 非法行一律跳过，不抛异常。始终返回非 null 快照。值转义失败时保留原文本。
        /// </summary>
        public static WorldSnapshot Parse(string text)
        {
            var snapshot = new WorldSnapshot();
            if (string.IsNullOrEmpty(text))
                return snapshot;

            string[] lines = text.Split('\n');
            if (lines.Length == 0 || lines[0].Trim('\r', ' ') != FormatVersion)
                return snapshot; // 版本不符：按无法解析处理

            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim('\r', ' ');
                if (line.Length == 0)
                    continue;

                string[] parts = line.Split('|');
                string entityId = parts[0];
                if (!Entity.IsValidId(entityId))
                    continue; // 不是合法实体 GUID 的行跳过

                var components = new Dictionary<string, string>(StringComparer.Ordinal);
                for (int p = 1; p < parts.Length; p++)
                {
                    int eq = parts[p].IndexOf('=');
                    if (eq <= 0)
                        continue;

                    string key = parts[p].Substring(0, eq);
                    string raw = parts[p].Substring(eq + 1);
                    if (key.IndexOf('\n') >= 0 || key.IndexOf('\r') >= 0)
                        continue;

                    string value;
                    try
                    {
                        value = Uri.UnescapeDataString(raw);
                    }
                    catch (UriFormatException)
                    {
                        value = raw;
                    }

                    components[key] = value;
                }

                snapshot.Set(entityId, components);
            }

            return snapshot;
        }
    }

    /// <summary>整世界还原（<see cref="World.RestoreSnapshot"/>）的统计结果。</summary>
    public readonly struct WorldRestoreResult
    {
        /// <summary>快照里的实体总数。</summary>
        public readonly int Total;

        /// <summary>快照里有、世界里没有 → 按原 Id 新建的实体数。</summary>
        public readonly int Created;

        /// <summary>世界里已有 → 用快照数据整体覆盖的实体数。</summary>
        public readonly int Updated;

        /// <summary>世界里存在、快照里没有 → 被销毁的实体数。</summary>
        public readonly int Removed;

        public WorldRestoreResult(int total, int created, int updated, int removed)
        {
            Total = total;
            Created = created;
            Updated = updated;
            Removed = removed;
        }

        public override string ToString()
        {
            return $"共 {Total} 个实体：新建 {Created}，更新 {Updated}，移除 {Removed}";
        }
    }
}