// ============================================================================
// EventBus.cs
// 轻量级事件总线 — 进程内发布/订阅模式
//
// 版本: v7.0
// ============================================================================

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace RhinoBOMPlugin.Infrastructure
{
    /// <summary>
    /// 轻量级事件总线 — 提供进程内发布/订阅模式。
    /// 线程安全（使用 ConcurrentDictionary）。
    /// </summary>
    public class EventBus
    {
        /// <summary>全局单例实例</summary>
        public static EventBus Instance { get; } = new EventBus();

        private readonly ConcurrentDictionary<string, List<Delegate>> _handlers
            = new ConcurrentDictionary<string, List<Delegate>>();

        /// <summary>
        /// 订阅指定事件。
        /// </summary>
        /// <typeparam name="T">事件数据类型。</typeparam>
        /// <param name="eventName">事件名称。</param>
        /// <param name="handler">事件处理回调。</param>
        public void Subscribe<T>(string eventName, Action<T> handler)
        {
            if (string.IsNullOrEmpty(eventName) || handler == null) return;

            var list = _handlers.GetOrAdd(eventName, _ => new List<Delegate>());
            lock (list)
            {
                list.Add(handler);
            }
        }

        /// <summary>
        /// 取消订阅指定事件。
        /// </summary>
        /// <typeparam name="T">事件数据类型。</typeparam>
        /// <param name="eventName">事件名称。</param>
        /// <param name="handler">事件处理回调。</param>
        public void Unsubscribe<T>(string eventName, Action<T> handler)
        {
            if (string.IsNullOrEmpty(eventName) || handler == null) return;

            if (_handlers.TryGetValue(eventName, out var list))
            {
                lock (list)
                {
                    list.Remove(handler);
                }
            }
        }

        /// <summary>
        /// 发布事件。
        /// </summary>
        /// <typeparam name="T">事件数据类型。</typeparam>
        /// <param name="eventName">事件名称。</param>
        /// <param name="data">事件数据。</param>
        public void Publish<T>(string eventName, T data)
        {
            if (string.IsNullOrEmpty(eventName)) return;

            if (_handlers.TryGetValue(eventName, out var list))
            {
                Delegate[] snapshot;
                lock (list)
                {
                    snapshot = list.ToArray();
                }

                foreach (var handler in snapshot)
                {
                    try
                    {
                        if (handler is Action<T> typedHandler)
                        {
                            typedHandler(data);
                        }
                    }
                    catch
                    {
                        // 安全降级：事件处理异常不影响发布流程
                    }
                }
            }
        }

        /// <summary>
        /// 清除所有事件订阅。
        /// </summary>
        public void Clear()
        {
            _handlers.Clear();
        }
    }
}
