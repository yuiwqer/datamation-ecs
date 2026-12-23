using Game.Client.Common;
using Game.Client.Service;
using Game.Server.Core;
using Game.Server.Gameplay;
using TMPro;
using UnityEngine;

namespace Game.Client.View
{
    /// <summary>
    /// 联机世界的 HUD（Panel/Panel 预制体 GamePanel 的 View 脚本）：联机客户端进入 basic_world 后由 ClientService 打开。
    /// 显示自己的状态（生命 / 血药 / 攻击冷却），以及对手（另一名玩家）的状态；
    /// gameplay Map 下：左键（attack）→ 发攻击指令，右键（potion）→ 发喝药指令，Esc → ClientService 打开暂停菜单。
    /// 界面数据来自本地世界（服务器快照还原后的只读副本），输入只发指令、不在本地结算。
    /// </summary>
    public sealed class GameView : UIPanelView
    {
        public const string PanelKey = "Panel/GamePanel";

        [Header("HUD 文本（由 UIPanelPrefabBuilder 绑定）")]
        public TextMeshProUGUI TitleLabel;
        public TextMeshProUGUI OwnLabel;
        public TextMeshProUGUI EnemyLabel;

        private bool _ownSeen;
        private bool _enemySeen;

        public override string PageId => "game";

        public override string InputMap => InputMapNames.Gameplay;

        protected override void OnOpen()
        {
            _ownSeen = false;
            _enemySeen = false;
            Refresh();
        }

        protected override void OnUpdate(float deltaTime)
        {
            NetService net = CurrentNet;
            if (net == null)
                return;

            InputService input = UI.Input;
            if (input != null)
            {
                // 左键攻击 / 右键喝药：只把指令发给服务器，结果等服务器的快照回来
                if (input.WasPressedThisFrame(InputActionNames.Attack))
                    net.SendAttack();
                if (input.WasPressedThisFrame(InputActionNames.Potion))
                    net.SendPotion();
            }

            Refresh();
        }

        private static NetService CurrentNet
        {
            get { return ClientService.Instance != null ? ClientService.Instance.Net : null; }
        }

        private void Refresh()
        {
            NetService net = CurrentNet;
            if (net == null || TitleLabel == null)
                return;

            TitleLabel.text = net.IsHost
                ? $"联机对战 · 你是玩家 {net.PlayerId}（主机）"
                : $"联机对战 · 你是玩家 {net.PlayerId}";

            World world = net.ClientWorld;
            Entity own = net.OwnHeroEntity;

            // ---------------- 我的状态
            if (world == null || world.IsDisposed || !net.IsInWorld)
            {
                SetLabel(OwnLabel, "我的状态：正在等待服务器快照…");
            }
            else if (world.TryGetComponent<Health>(own, out Health ownHealth))
            {
                _ownSeen = true;
                SetLabel(OwnLabel, FormatState("我的状态", ownHealth, world, own));
            }
            else
            {
                // 已经见过自己的勇者、现在快照里没了 → 已被击败（死亡系统会销毁实体）
                SetLabel(OwnLabel, _ownSeen
                    ? "我的状态：你已被击败（Esc 打开暂停菜单可退出回主菜单）"
                    : "我的状态：正在等待服务器快照…");
            }

            // ---------------- 对手的状态（另一名玩家）
            if (world != null && !world.IsDisposed && net.IsInWorld)
            {
                if (TryFindOpponent(world, own, out Entity opponent, out int opponentPlayerId, out Health opponentHealth))
                {
                    _enemySeen = true;
                    SetLabel(EnemyLabel, FormatState("对手 玩家 " + opponentPlayerId, opponentHealth, world, opponent));
                }
                else
                {
                    SetLabel(EnemyLabel, _enemySeen ? "对手：已被击败" : "对手：等待另一名玩家加入");
                }
            }
            else
            {
                SetLabel(EnemyLabel, "对手：—");
            }
        }

        private static string FormatState(string prefix, Health health, World world, Entity entity)
        {
            int potions = world.TryGetComponent<PotionBag>(entity, out PotionBag bag) ? bag.Count : 0;

            string cooldown = "—";
            if (world.TryGetComponent<AttackCooldown>(entity, out AttackCooldown attackCooldown))
                cooldown = attackCooldown.Remaining <= 0.05f ? "就绪" : attackCooldown.Remaining.ToString("0.0") + "s";

            return $"{prefix}    生命 {health.Current}/{health.Max}    血药 ×{potions}    攻击冷却 {cooldown}";
        }

        private static bool TryFindOpponent(World world, Entity own, out Entity opponent, out int opponentPlayerId, out Health opponentHealth)
        {
            opponent = Entity.Null;
            opponentPlayerId = 0;
            opponentHealth = default;

            foreach (var (entity, control) in world.Query<PlayerControl>())
            {
                if (entity == own)
                    continue;
                if (!world.TryGetComponent<Health>(entity, out Health health) || health.Current <= 0)
                    continue;
                if (!opponent.IsNull && entity.CompareTo(opponent) > 0)
                    continue;

                opponent = entity;
                opponentPlayerId = control.PlayerId;
                opponentHealth = health;
            }

            return !opponent.IsNull;
        }

        private static void SetLabel(TextMeshProUGUI label, string text)
        {
            if (label != null)
                label.text = text;
        }
    }
}