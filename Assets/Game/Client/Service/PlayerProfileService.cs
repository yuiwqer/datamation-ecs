using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Game.Client.Service
{
    /// <summary>玩家档案（数据模型，由 <see cref="PlayerProfileService"/> 维护与持久化）。</summary>
    [Serializable]
    public sealed class PlayerProfile
    {
        /// <summary>档案唯一 id（GUID，不含连字符）。</summary>
        public string Id;

        /// <summary>玩家名（显示在 start_menu 左下角按钮上）。</summary>
        public string Name;

        /// <summary>创建时间（本地时间 Ticks）。</summary>
        public long CreatedAtTicks;

        /// <summary>最近一次被选中的时间（本地时间 Ticks），从未选过为 0。</summary>
        public long LastPlayedTicks;
    }

    /// <summary>
    /// 玩家档案服务：架构上取代原来的 PlayerProfileStore，档案的增（Create）删（Delete）改（Rename）查（Search）、
    /// 「当前选中档案」状态与持久化都直接在本服务里。
    /// 挂在 [Game Bootstrap] 的子节点 PlayerProfileService 上（由 ClientService 创建 / 复用，跨场景保留）。
    /// 每次变更后立即持久化并触发 <see cref="Changed"/>；界面通过 UIService.Profiles 使用。
    /// </summary>
    public sealed class PlayerProfileService : MonoBehaviour
    {
        public static PlayerProfileService Instance { get; private set; }

        /// <summary>玩家名最大长度（字数）。</summary>
        public const int MaxNameLength = 12;

        /// <summary>默认持久化位置（PlayerPrefs 键）。</summary>
        public const string PlayerPrefsKey = "game.player_profiles.v1";

        /// <summary>持久化接口：默认用 PlayerPrefs，测试或其它存储可自行注入。</summary>
        public interface IPersistence
        {
            string Read();
            void Write(string data);
        }

        /// <summary>默认实现：把整个档案表存成 PlayerPrefs 的一个字符串。</summary>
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
        // selected=<档案 id>
        // profile=<id>|<名字的 Base64(UTF8)>|<创建时间 Ticks>|<最近游玩 Ticks>

        private const string VersionHeader = "v1";
        private const string ProfileTag = "profile=";
        private const string SelectedTag = "selected=";

        private IPersistence _persistence;
        private readonly List<PlayerProfile> _profiles = new List<PlayerProfile>();
        private string _selectedId = string.Empty;
        private bool _initialized;

        /// <summary>档案列表或选中状态发生变化时触发。</summary>
        public event Action Changed;

        /// <summary>全部玩家档案（按创建顺序）。</summary>
        public IReadOnlyList<PlayerProfile> Profiles
        {
            get
            {
                EnsureInitialized();
                return _profiles;
            }
        }

        /// <summary>当前选中的档案 id；未选中时为空字符串。</summary>
        public string SelectedId
        {
            get
            {
                EnsureInitialized();
                return _selectedId;
            }
        }

        /// <summary>当前选中的档案；未选中时为 null。</summary>
        public PlayerProfile SelectedProfile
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

        /// <summary>初始化（幂等）：使用默认 PlayerPrefs 持久化并加载已有档案。</summary>
        public void Initialize()
        {
            Initialize(new PlayerPrefsPersistence(PlayerPrefsKey));
        }

        /// <summary>初始化（幂等）：注入持久化实现并加载已有档案；重复调用不会重新加载、不会丢数据。</summary>
        public void Initialize(IPersistence persistence)
        {
            if (_initialized)
                return;

            _persistence = persistence ?? throw new ArgumentNullException(nameof(persistence));
            _initialized = true;
            Load();
        }

        /// <summary>按 id 查找档案，找不到返回 null。</summary>
        public PlayerProfile Find(string id)
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(id))
                return null;

            for (int i = 0; i < _profiles.Count; i++)
            {
                if (_profiles[i].Id == id)
                    return _profiles[i];
            }
            return null;
        }

        /// <summary>查：按名字关键字过滤（忽略大小写、包含匹配）；关键字为空时返回全部档案。</summary>
        public List<PlayerProfile> Search(string keyword)
        {
            EnsureInitialized();
            string key = keyword == null ? string.Empty : keyword.Trim();
            var result = new List<PlayerProfile>();
            for (int i = 0; i < _profiles.Count; i++)
            {
                if (key.Length == 0 || _profiles[i].Name.IndexOf(key, StringComparison.OrdinalIgnoreCase) >= 0)
                    result.Add(_profiles[i]);
            }
            return result;
        }

        /// <summary>校验玩家名是否可用；可用返回 null，否则返回可直接显示的原因。</summary>
        public string ValidateName(string rawName, string ignoreProfileId = null)
        {
            EnsureInitialized();
            string name = rawName == null ? string.Empty : rawName.Trim();
            if (name.Length == 0)
                return "玩家名不能为空";
            if (name.Length > MaxNameLength)
                return $"玩家名最多 {MaxNameLength} 个字";
            for (int i = 0; i < _profiles.Count; i++)
            {
                PlayerProfile p = _profiles[i];
                if (p.Id == ignoreProfileId)
                    continue;
                if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                    return "已存在同名档案，换一个名字吧";
            }
            return null;
        }

        /// <summary>增：创建档案。成功后通过 <paramref name="created"/> 返回新档案，不改变当前选中状态。</summary>
        public bool TryCreate(string rawName, out PlayerProfile created, out string error)
        {
            EnsureInitialized();
            created = null;
            string name = rawName == null ? string.Empty : rawName.Trim();
            error = ValidateName(name);
            if (error != null)
                return false;

            var profile = new PlayerProfile
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name,
                CreatedAtTicks = DateTime.Now.Ticks,
                LastPlayedTicks = 0,
            };
            _profiles.Add(profile);
            created = profile;
            SaveAndNotify();
            return true;
        }

        /// <summary>改：重命名档案。同名（忽略自己）或空名会被拒绝。</summary>
        public bool TryRename(string id, string rawName, out string error)
        {
            EnsureInitialized();
            PlayerProfile profile = Find(id);
            if (profile == null)
            {
                error = "档案不存在";
                return false;
            }

            string name = rawName == null ? string.Empty : rawName.Trim();
            error = ValidateName(name, id);
            if (error != null)
                return false;

            if (profile.Name == name)
                return true;

            profile.Name = name;
            SaveAndNotify();
            return true;
        }

        /// <summary>删：删除档案；若删的是当前选中档案则同时清空选中状态。</summary>
        public bool Delete(string id)
        {
            EnsureInitialized();
            int index = -1;
            for (int i = 0; i < _profiles.Count; i++)
            {
                if (_profiles[i].Id == id)
                {
                    index = i;
                    break;
                }
            }
            if (index < 0)
                return false;

            _profiles.RemoveAt(index);
            if (_selectedId == id)
                _selectedId = string.Empty;
            SaveAndNotify();
            return true;
        }

        /// <summary>选中档案（通常由档案列表双击触发），并记录最近游玩时间。</summary>
        public bool Select(string id)
        {
            EnsureInitialized();
            PlayerProfile profile = Find(id);
            if (profile == null)
                return false;

            _selectedId = profile.Id;
            profile.LastPlayedTicks = DateTime.Now.Ticks;
            SaveAndNotify();
            return true;
        }

        /// <summary>清空当前选中档案（选中档案被删除时自动调用）。</summary>
        public void ClearSelection()
        {
            EnsureInitialized();
            if (string.IsNullOrEmpty(_selectedId))
                return;
            _selectedId = string.Empty;
            SaveAndNotify();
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
            for (int i = 0; i < _profiles.Count; i++)
            {
                PlayerProfile p = _profiles[i];
                sb.Append(ProfileTag)
                    .Append(p.Id).Append('|')
                    .Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(p.Name ?? string.Empty))).Append('|')
                    .Append(p.CreatedAtTicks).Append('|')
                    .Append(p.LastPlayedTicks).Append('\n');
            }
            return sb.ToString();
        }

        private void Load()
        {
            _profiles.Clear();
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
                else if (line.StartsWith(ProfileTag, StringComparison.Ordinal))
                {
                    PlayerProfile profile = ParseProfile(line.Substring(ProfileTag.Length));
                    if (profile != null)
                        _profiles.Add(profile);
                }
            }

            // 选中的档案 id 必须仍然存在
            _selectedId = Find(selectedId) != null ? selectedId : string.Empty;
        }

        private static PlayerProfile ParseProfile(string payload)
        {
            string[] parts = payload.Split('|');
            if (parts.Length != 4 || string.IsNullOrEmpty(parts[0]))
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

            return new PlayerProfile
            {
                Id = parts[0],
                Name = name,
                CreatedAtTicks = created,
                LastPlayedTicks = lastPlayed,
            };
        }
    }
}
