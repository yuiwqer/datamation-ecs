using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Game.Client.Service
{
    /// <summary>世界存档（数据模型，由 <see cref="WorldSaveService"/> 维护与持久化）。</summary>
    [Serializable]
    public sealed class WorldSave
    {
        /// <summary>存档唯一 id（GUID，不含连字符）。</summary>
        public string Id;

        /// <summary>存档名（显示在 start_menu 左下角按钮上）。</summary>
        public string Name;

        /// <summary>创建时间（本地时间 Ticks）。</summary>
        public long CreatedAtTicks;

        /// <summary>最近一次被选中的时间（本地时间 Ticks），从未选过为 0。</summary>
        public long LastPlayedTicks;

        /// <summary>
        /// 世界状态快照文本（<see cref="Game.Server.Core.WorldSnapshot.ToText"/> 的序列化，整个世界的数据化拷贝）；
        /// 空字符串表示还没存过 ECS 状态（进入时按全新战场开始）。
        /// 由 <see cref="Game.Client.Common.WorldSaveBridge"/> 写入，本服务只负责存在持久化存储里。
        /// </summary>
        public string StateData;
    }

    /// <summary>
    /// 世界存档服务：架构上取代原来的 WorldSaveStore，存档的增（Create）删（Delete）改（Rename）查（Search）、
    /// 「当前选中存档」状态、状态文本写入（SetStateData）与持久化都直接在本服务里。
    /// 挂在 [Game Bootstrap] 的子节点 WorldSaveService 上（由 ClientService 创建 / 复用，跨场景保留）。
    /// 每次变更后立即持久化并触发 <see cref="Changed"/>；界面通过 UIService.WorldSaves 使用，
    /// WorldSaveBridge 通过它读写当前选中存档的 StateData。
    /// </summary>
    public sealed class WorldSaveService : MonoBehaviour
    {
        public static WorldSaveService Instance { get; private set; }

        /// <summary>存档名最大长度（字数）。</summary>
        public const int MaxNameLength = 12;

        /// <summary>默认持久化位置（PlayerPrefs 键）。</summary>
        public const string PlayerPrefsKey = "game.world_saves.v1";

        /// <summary>持久化接口：默认用 PlayerPrefs，测试或其它存储可自行注入。</summary>
        public interface IPersistence
        {
            string Read();
            void Write(string data);
        }

        /// <summary>默认实现：把整个存档表存成 PlayerPrefs 的一个字符串。</summary>
        private sealed class PlayerPrefsPersistence : IPersistence
        {
            private readonly string _key;

            public PlayerPrefsPersistence(string key)
            {
                _key = key;
            }

            public string Read()
            {
                return PlayerPrefs.GetString(_key, string.Empty);
            }

            public void Write(string data)
            {
                PlayerPrefs.SetString(_key, data);
                PlayerPrefs.Save();
            }
        }

        // ---------------- 持久化（文本行格式，便于调试） ----------------
        // v1
        // selected=<存档 id>
        // save=<id>|<名字的 Base64(UTF8)>|<创建时间 Ticks>|<最近游玩 Ticks>|<世界状态文本的 Base64(UTF8)>
        // 旧版只有前 4 段（没有世界状态），读取时按 StateData = "" 兼容。

        private const string VersionHeader = "v1";
        private const string SaveTag = "save=";
        private const string SelectedTag = "selected=";

        private IPersistence _persistence;
        private readonly List<WorldSave> _saves = new List<WorldSave>();
        private string _selectedId = string.Empty;
        private bool _initialized;

        /// <summary>存档列表或选中状态发生变化时触发（SetStateData 不触发）。</summary>
        public event Action Changed;

        /// <summary>全部世界存档（按创建顺序）。</summary>
        public IReadOnlyList<WorldSave> WorldSaves
        {
            get
            {
                EnsureInitialized();
                return _saves;
            }
        }

        /// <summary>当前选中的存档 id；未选中时为空字符串。</summary>
        public string SelectedId
        {
            get
            {
                EnsureInitialized();
                return _selectedId;
            }
        }

        /// <summary>当前选中的存档；未选中时为 null。</summary>
        public WorldSave SelectedSave
        {
            get
            {
                EnsureInitialized();
                return Find(_selectedId);
            }
        }

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        /// <summary>初始化（幂等）：使用默认 PlayerPrefs 持久化并加载已有存档。</summary>
        public void Initialize()
        {
            Initialize(new PlayerPrefsPersistence(PlayerPrefsKey));
        }

        /// <summary>初始化（幂等）：注入持久化实现并加载已有存档；重复调用不会重新加载、不会丢数据。</summary>
        public void Initialize(IPersistence persistence)
        {
            if (_initialized)
                return;

            _persistence = persistence ?? throw new ArgumentNullException(nameof(persistence));
            _initialized = true;
            Load();
        }

        /// <summary>按 id 查找存档，找不到返回 null。</summary>
        public WorldSave Find(string id)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(id))
                return null;

            for (int i = 0; i < _saves.Count; i++)
            {
                if (_saves[i].Id == id)
                    return _saves[i];
            }
            return null;
        }

        /// <summary>查：按名称关键字过滤（忽略大小写、包含匹配）；关键字为空时返回全部存档。</summary>
        public List<WorldSave> Search(string keyword)
        {
            EnsureInitialized();
            string key = keyword == null ? string.Empty : keyword.Trim();
            var result = new List<WorldSave>();
            for (int i = 0; i < _saves.Count; i++)
            {
                if (key.Length == 0 || _saves[i].Name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0)
                    result.Add(_saves[i]);
            }
            return result;
        }

        /// <summary>校验存档名是否可用；可用返回 null，否则返回可直接显示的原因。</summary>
        public string ValidateName(string rawName, string ignoreSaveId = null)
        {
            EnsureInitialized();
            string name = rawName == null ? string.Empty : rawName.Trim();
            if (name.Length == 0)
                return "存档名不能为空";
            if (name.Length > MaxNameLength)
                return $"存档名最多 {MaxNameLength} 个字";
            for (int i = 0; i < _saves.Count; i++)
            {
                WorldSave p = _saves[i];
                if (p.Id == ignoreSaveId)
                    continue;
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    return "已存在同名存档，换一个名字吧";
            }
            return null;
        }

        /// <summary>增：创建存档。成功后通过 <paramref name="created"/> 返回新存档，不改变当前选中状态。</summary>
        public bool TryCreate(string rawName, out WorldSave created, out string error)
        {
            EnsureInitialized();
            created = null;
            string name = rawName == null ? string.Empty : rawName.Trim();
            error = ValidateName(name);
            if (error != null)
                return false;

            var save = new WorldSave
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name,
                CreatedAtTicks = DateTime.Now.Ticks,
                LastPlayedTicks = 0,
                StateData = string.Empty,
            };
            _saves.Add(save);
            created = save;
            SaveAndNotify();
            return true;
        }

        /// <summary>改：重命名存档。同名（忽略自己）或空名会被拒绝。</summary>
        public bool TryRename(string id, string rawName, out string error)
        {
            EnsureInitialized();
            WorldSave save = Find(id);
            if (save == null)
            {
                error = "存档不存在";
                return false;
            }

            string name = rawName == null ? string.Empty : rawName.Trim();
            error = ValidateName(name, id);
            if (error != null)
                return false;

            if (save.Name == name)
                return true;

            save.Name = name;
            SaveAndNotify();
            return true;
        }

        /// <summary>删：删除存档；若删的是当前选中存档则同时清空选中状态。</summary>
        public bool Delete(string id)
        {
            EnsureInitialized();
            int index = -1;
            for (int i = 0; i < _saves.Count; i++)
            {
                if (_saves[i].Id == id)
                {
                    index = i;
                    break;
                }
            }
            if (index < 0)
                return false;

            _saves.RemoveAt(index);
            if (_selectedId == id)
                _selectedId = string.Empty;
            SaveAndNotify();
            return true;
        }

        /// <summary>选中存档（通常由存档列表双击触发），并记录最近游玩时间。</summary>
        public bool Select(string id)
        {
            EnsureInitialized();
            WorldSave save = Find(id);
            if (save == null)
                return false;

            _selectedId = save.Id;
            save.LastPlayedTicks = DateTime.Now.Ticks;
            SaveAndNotify();
            return true;
        }

        /// <summary>清空当前选中存档（选中存档被删除时自动调用）。</summary>
        public void ClearSelection()
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(_selectedId))
                return;
            _selectedId = string.Empty;
            SaveAndNotify();
        }

        /// <summary>
        /// 写入某存档的世界状态文本（ECS 整世界快照的序列化，见 WorldSnapshot.ToText）。
        /// 只持久化，不触发 <see cref="Changed"/>（存档列表显示不受影响）。内容没变时不写。
        /// 存档不存在返回 false。
        /// </summary>
        public bool SetStateData(string id, string stateText)
        {
            EnsureInitialized();
            WorldSave save = Find(id);
            if (save == null)
                return false;

            string text = stateText ?? string.Empty;
            if (save.StateData == text)
                return false;

            save.StateData = text;
            _persistence.Write(Serialize());
            return true;
        }

        private void EnsureInitialized()
        {
            if (!_initialized)
                Initialize();
        }

        private void SaveAndNotify()
        {
            _persistence.Write(Serialize());
            Changed?.Invoke();
        }

        private string Serialize()
        {
            var sb = new StringBuilder();
            sb.Append(VersionHeader).Append('\n');
            sb.Append(SelectedTag).Append(_selectedId).Append('\n');
            for (int i = 0; i < _saves.Count; i++)
            {
                WorldSave p = _saves[i];
                string state = string.IsNullOrEmpty(p.StateData)
                    ? string.Empty
                    : Convert.ToBase64String(Encoding.UTF8.GetBytes(p.StateData));
                sb.Append(SaveTag)
                    .Append(p.Id).Append('|')
                    .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(p.Name ?? string.Empty))).Append('|')
                    .Append(p.CreatedAtTicks).Append('|')
                    .Append(p.LastPlayedTicks).Append('|')
                    .Append(state).Append('\n');
            }
            return sb.ToString();
        }

        private void Load()
        {
            _saves.Clear();
            _selectedId = string.Empty;

            string data = _persistence.Read();
            if (string.IsNullOrEmpty(data))
                return;

            string[] lines = data.Split('\n');
            if (lines.Length == 0 || lines[0].Trim() != VersionHeader)
                return;

            string selectedId = string.Empty;
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0)
                    continue;

                if (line.StartsWith(SelectedTag, StringComparison.Ordinal))
                {
                    selectedId = line.Substring(SelectedTag.Length);
                }
                else if (line.StartsWith(SaveTag, StringComparison.Ordinal))
                {
                    WorldSave save = ParseSave(line.Substring(SaveTag.Length));
                    if (save != null)
                        _saves.Add(save);
                }
            }

            // 选中的存档 id 必须仍然存在
            _selectedId = Find(selectedId) != null ? selectedId : string.Empty;
        }

        private static WorldSave ParseSave(string payload)
        {
            string[] parts = payload.Split('|');
            if ((parts.Length != 4 && parts.Length != 5) || string.IsNullOrEmpty(parts[0]))
                return null;

            string name;
            try
            {
                name = Encoding.UTF8.GetString(Convert.FromBase64String(parts[1]));
            }
            catch (FormatException)
            {
                return null;
            }

            if (!long.TryParse(parts[2], out long created) || !long.TryParse(parts[3], out long lastPlayed))
                return null;

            string state = string.Empty;
            if (parts.Length == 5 && parts[4].Length > 0)
            {
                try
                {
                    state = Encoding.UTF8.GetString(Convert.FromBase64String(parts[4]));
                }
                catch (FormatException)
                {
                    state = string.Empty;
                }
            }

            return new WorldSave
            {
                Id = parts[0],
                Name = name,
                CreatedAtTicks = created,
                LastPlayedTicks = lastPlayed,
                StateData = state,
            };
        }
    }
}
