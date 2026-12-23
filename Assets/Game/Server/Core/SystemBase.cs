using System;

namespace Game.Server.Core
{
    /// <summary>
    /// 系统基类：承载全部运行时逻辑，由 World 按 order 升序驱动。
    /// 系统之间不直接互相引用，通过组件、<see cref="EventQueue"/> 等通信。
    /// </summary>
    public abstract class SystemBase
    {
        protected World World { get; private set; }

        public bool Enabled { get; set; } = true;

        internal bool IsBound => World != null;

        internal void Bind(World world)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            if (World != null)
                throw new InvalidOperationException($"{GetType().Name} 已绑定到 World，不能重复添加");

            World = world;
            try
            {
                OnCreate();
            }
            catch
            {
                World = null;
                throw;
            }
        }

        internal void Unbind()
        {
            if (World == null)
                return;

            try
            {
                OnDestroy();
            }
            finally
            {
                World = null;
            }
        }

        protected virtual void OnCreate()
        {
        }

        public abstract void OnUpdate(float deltaTime);

        protected virtual void OnDestroy()
        {
        }
    }
}