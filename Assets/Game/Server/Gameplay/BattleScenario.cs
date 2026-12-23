using System.Collections.Generic;
using Game.Server.Core;
using UnityEngine;

namespace Game.Server.Gameplay
{
    /// <summary>
    /// 战斗场景配置入口：系统注册顺序、初始实体数值、起始位置与外观 PrefabId 的唯一配置处。
    /// 场景启动（BattleSceneTest）与离线测试都复用它，调整数值只改这里。
    /// </summary>
    public static class BattleScenario
    {
        // ---------------------------------------------------------------- 系统顺序

        public const int OrderHealthPotion = 100;
        public const int OrderPlayerCommand = 150;
        public const int OrderAttack = 200;
        public const int OrderKnockback = 250;
        public const int OrderMovement = 260;
        public const int OrderDeath = 300;

        // ---------------------------------------------------------------- 勇者

        public const int HeroMaxHealth = 100;
        public const int HeroAttack = 12;
        public const int HeroStartPotions = 2;
        public const float HeroAttackInterval = 1f;
        public static readonly Vector3 HeroStartPosition = new Vector3(-3f, 0f, 0f);
        public const string HeroPrefabId = "hero";

        // ---------------------------------------------------------------- 哥布林

        public const int GoblinMaxHealth = 50;
        public const int GoblinAttack = 13;
        public const int GoblinDefense = 2;
        public const float GoblinAttackInterval = 1f;
        public static readonly Vector3 GoblinStartPosition = new Vector3(3f, 0f, 0f);
        public const string GoblinPrefabId = "goblin";

        /// <summary>
        /// 默认战斗系统管线（系统名列表，按此顺序挂载；order 由 GameplaySystems 注册时登记：
        /// 喝药 100 → 攻击 200 → 击退 250 → 移动 260 → 死亡 300）。
        /// 想让某个世界挂不同系统，给 <see cref="AddSystems(World, IEnumerable{string})"/> 传别的名字列表即可。
        /// </summary>
        public static readonly string[] SystemNames =
        {
            HealthPotionSystem.Key,
            AttackSystem.Key,
            KnockbackSystem.Key,
            MovementSystem.Key,
            DeathSystem.Key,
        };

        /// <summary>
        /// 联机（玩家主控）世界系统管线：比默认管线多一个 <see cref="PlayerCommandSystem"/>（order 150，玩家指令结算）。
        /// 玩家主控实体（带 PlayerControl）会被 HealthPotionSystem / AttackSystem 跳过自动行为，只认玩家指令。
        /// </summary>
        public static readonly string[] PlayerSystemNames =
        {
            HealthPotionSystem.Key,
            PlayerCommandSystem.Key,
            AttackSystem.Key,
            KnockbackSystem.Key,
            MovementSystem.Key,
            DeathSystem.Key,
        };

        /// <summary>
        /// 注册玩法组件（组件名 ↔ 组件值类型 ↔ JSON codec）与玩法系统（系统名 ↔ 工厂 + order），
        /// 再按系统名列表挂到这个世界（默认 <see cref="SystemNames"/>）。
        /// 存档 / 读档不再是系统：直接对整个 World 调 CaptureSnapshot() / RestoreSnapshot(snapshot)。
        /// </summary>
        public static void AddSystems(World world, IEnumerable<string> systemNames = null)
        {
            GameplayComponents.Register(world.Registry);
            GameplaySystems.Register(world.SystemRegistry);

            world.AddSystems(systemNames ?? SystemNames);
        }

        /// <summary>创建初始勇者（新 GUID）：100 血、攻击 12、攻击间隔 1s、血药 x2、勇者阵营、位于 (-3, 0, 0)。</summary>
        public static Entity CreateHero(World world)
        {
            return CreateHeroCore(world, HeroStartPosition);
        }

        /// <summary>玩家槽位（联机）的出生位置：1 号在左 (-3,0,0)、2 号在右 (3,0,0)，之后按奇偶交替。</summary>
        public static Vector3 PlayerStartPosition(int playerId)
        {
            bool left = ((playerId - 1) & 1) == 0;
            return new Vector3(left ? -3f : 3f, 0f, 0f);
        }

        /// <summary>
        /// 创建联机玩家主控的勇者（新 GUID）：数值与 <see cref="CreateHero"/> 相同（100 血 / 攻击 12 / 攻击间隔 1s / 血药 x2 / 勇者阵营），
        /// 位置取 <see cref="PlayerStartPosition"/>，并写入 <see cref="PlayerControl"/>（PlayerId，从 1 开始）表示由玩家指令驱动。
        /// </summary>
        public static Entity CreatePlayerHero(World world, int playerId)
        {
            Entity entity = CreateHeroCore(world, PlayerStartPosition(playerId));
            world.SetComponent(entity, new PlayerControl { PlayerId = playerId });
            return entity;
        }

        private static Entity CreateHeroCore(World world, Vector3 position)
        {
            GameplayComponents.Register(world.Registry);
            Entity entity = world.CreateEntity(new ViewData { PrefabId = HeroPrefabId });
            world.SetComponent(entity, new Health { Current = HeroMaxHealth, Max = HeroMaxHealth });
            world.SetComponent(entity, new AttackPower { Value = HeroAttack });
            world.SetComponent(entity, new AttackCooldown { Interval = HeroAttackInterval, Remaining = HeroAttackInterval });
            world.SetComponent(entity, new PotionBag { Count = HeroStartPotions });
            world.SetComponent(entity, new Faction { Type = FactionType.Hero });
            world.SetComponent(entity, new Position { Value = position });
            world.SetComponent(entity, new Velocity { Value = Vector3.zero });
            return entity;
        }

        /// <summary>创建初始哥布林（新 GUID）：50 血、攻击 13、防御 2、攻击间隔 1s、怪物阵营、位于 (3, 0, 0)。</summary>
        public static Entity CreateGoblin(World world)
        {
            GameplayComponents.Register(world.Registry);
            Entity entity = world.CreateEntity(new ViewData { PrefabId = GoblinPrefabId });
            world.SetComponent(entity, new Health { Current = GoblinMaxHealth, Max = GoblinMaxHealth });
            world.SetComponent(entity, new AttackPower { Value = GoblinAttack });
            world.SetComponent(entity, new Defense { Value = GoblinDefense });
            world.SetComponent(entity, new AttackCooldown { Interval = GoblinAttackInterval, Remaining = GoblinAttackInterval });
            world.SetComponent(entity, new Faction { Type = FactionType.Monster });
            world.SetComponent(entity, new Position { Value = GoblinStartPosition });
            world.SetComponent(entity, new Velocity { Value = Vector3.zero });
            return entity;
        }
    }
}