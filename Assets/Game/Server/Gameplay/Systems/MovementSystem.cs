using Game.Server.Core;
using UnityEngine;

namespace Game.Server.Gameplay
{
    /// <summary>
    /// 移动系统（order 260）：重力 + 水平阻尼积分。
    /// 每帧：竖直速度 -= 重力 * dt；水平速度 *= exp(-阻尼 * dt)；位置 += 速度 * dt；
    /// 落回地面（y = 0）时贴地并清除向下速度；速度足够小时清零。
    /// </summary>
    public sealed class MovementSystem : SystemBase
    {
        /// <summary>系统名（SystemRegistry 的注册 key）。</summary>
        public const string Key = "movement";

        public const float Gravity = 18f;
        public const float HorizontalDrag = 6f;
        public const float GroundY = 0f;
        private const float StopVelocitySqr = 1e-6f;

        public override void OnUpdate(float deltaTime)
        {
            foreach (var (entity, position, velocity) in World.Query<Position, Velocity>())
            {
                Vector3 pos = position.Value;
                Vector3 vel = velocity.Value;

                vel.y -= Gravity * deltaTime;

                float drag = Mathf.Exp(-HorizontalDrag * deltaTime);
                vel.x *= drag;
                vel.z *= drag;

                pos += vel * deltaTime;

                if (pos.y <= GroundY)
                {
                    pos.y = GroundY;
                    if (vel.y < 0f)
                        vel.y = 0f;
                }

                if (vel.sqrMagnitude < StopVelocitySqr)
                    vel = Vector3.zero;

                World.SetComponent(entity, new Position { Value = pos });
                World.SetComponent(entity, new Velocity { Value = vel });
            }
        }
    }
}