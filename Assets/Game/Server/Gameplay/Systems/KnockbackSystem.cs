using Game.Server.Core;
using UnityEngine;

namespace Game.Server.Gameplay
{
    /// <summary>
    /// 击退系统（order 250）：读取本帧的 AttackEvent，给存活且未死亡的受击目标写入击退 + 击飞速度。
    /// 水平方向 = 攻击者 → 受击者在 XZ 平面的单位向量（把目标往远处推），竖直向上。
    /// </summary>
    public sealed class KnockbackSystem : SystemBase
    {
        /// <summary>系统名（SystemRegistry 的注册 key）。</summary>
        public const string Key = "knockback";

        public const float HorizontalSpeed = 3.4f;
        public const float VerticalSpeed = 3.5f;

        public override void OnUpdate(float deltaTime)
        {
            foreach (AttackEvent attackEvent in World.Events.GetEvents<AttackEvent>())
            {
                Entity target = attackEvent.Target;
                if (!World.IsAlive(target))
                    continue;

                // 已死亡（生命 <= 0）的目标不再击退
                if (World.TryGetComponent<Health>(target, out Health health) && health.Current <= 0)
                    continue;

                if (!World.TryGetComponent<Position>(target, out Position targetPosition))
                    continue;

                if (!World.TryGetComponent<Position>(attackEvent.Attacker, out Position attackerPosition))
                    continue;

                Vector3 dir = targetPosition.Value - attackerPosition.Value;
                dir.y = 0f;
                if (dir.sqrMagnitude < 1e-6f)
                    dir = Vector3.right; // 两者同一位置时给一个默认方向
                dir.Normalize();

                Vector3 velocity = dir * HorizontalSpeed + Vector3.up * VerticalSpeed;
                World.SetComponent(target, new Velocity { Value = velocity });
            }
        }
    }
}