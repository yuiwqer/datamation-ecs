namespace Game.Server.Net
{
    /// <summary>
    /// 联机模式标记：当前进程是否作为联机客户端进入世界场景（basic_world）。
    /// 由客户端联机服务在「收到 Welcome、即将进入世界」时置 true，离开联机（Leave）时清回 false。
    /// 世界场景入口 <c>BattleSceneTest</c> 据此切到「只读表现」：不挂本地系统、不建初始实体，
    /// 实体只由服务器快照还原产生（不读写世界存档）。
    /// </summary>
    public static class NetPlay
    {
        public static bool IsNetworkClient { get; set; }
    }
}