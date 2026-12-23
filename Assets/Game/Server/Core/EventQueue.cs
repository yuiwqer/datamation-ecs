using System;
using System.Collections.Generic;

namespace Game.Server.Core
{
    /// <summary>
    /// 帧内游戏事件缓冲，按事件类型分桶存放；供系统、UI 与其他系统读取。
    /// World.Update 开始时清空上一帧事件。
    /// </summary>
    public sealed class EventQueue
    {
        private abstract class EventBucket
        {
            public abstract void Clear();
        }

        private sealed class EventBucket<T> : EventBucket
        {
            public readonly List<T> Events = new List<T>();

            public override void Clear()
            {
                Events.Clear();
            }
        }

        private readonly Dictionary<Type, EventBucket> _buckets = new Dictionary<Type, EventBucket>();

        public void Enqueue<T>(T evt)
        {
            Type type = typeof(T);
            if (!_buckets.TryGetValue(type, out var bucket))
            {
                bucket = new EventBucket<T>();
                _buckets.Add(type, bucket);
            }

            ((EventBucket<T>)bucket).Events.Add(evt);
        }

        public IReadOnlyList<T> GetEvents<T>()
        {
            if (_buckets.TryGetValue(typeof(T), out var bucket))
                return ((EventBucket<T>)bucket).Events;

            return Array.Empty<T>();
        }

        /// <summary>清空所有类型的事件（由 World.Update 在帧首调用）。</summary>
        public void ClearFrame()
        {
            foreach (var bucket in _buckets.Values)
                bucket.Clear();
        }
    }
}