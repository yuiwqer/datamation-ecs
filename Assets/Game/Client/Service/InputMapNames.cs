namespace Game.Client.Service
{
    /// <summary>InputActionAsset 里的 Map 名称（与 Basic Input Action.inputactions 保持一致）。</summary>
    public static class InputMapNames
    {
        /// <summary>无页面打开时（进入游戏后）使用的 Map。</summary>
        public const string Gameplay = "gameplay";

        /// <summary>主菜单页面；玩家档案列表作为主菜单的子页面也共用这个 Map。</summary>
        public const string StartMenu = "start_menu";

        /// <summary>设置页面。</summary>
        public const string SettingsMenu = "settings_menu";

        /// <summary>退出确认页面。</summary>
        public const string ExitMenu = "exit_menu";

        /// <summary>暂停菜单（游戏进行中按 Esc 弹出）。</summary>
        public const string PauseMenu = "pause_menu";
    }

    /// <summary>各 Map 内 Action 的名称（与 Basic Input Action.inputactions 保持一致）。</summary>
    public static class InputActionNames
    {
        // 通用
        public const string Navigate = "navigate";
        public const string Submit = "submit";
        public const string Cancel = "cancel";

        // start_menu
        public const string OpenProfile = "open_profile";

        // exit_menu
        public const string Confirm = "confirm";

        // gameplay
        public const string Move = "move";
        public const string Attack = "attack";
        public const string Potion = "potion";
    }
}