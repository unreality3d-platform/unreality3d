using System;
using U3D.Net;
using UnityEngine.Events;

namespace U3D
{
    /// <summary>
    /// Runs an event that fires on every player's machine, so anything it calls can tell
    /// that the other machines are making the same call and only one of them sends.
    /// </summary>
    internal static class SharedEvent
    {
        /// <summary>
        /// Whether a call is happening on every machine, and which one speaks for the room.
        /// An event that finishes later keeps a copy, because the call that started it has
        /// returned by then.
        /// </summary>
        public readonly struct Context
        {
            public readonly bool IsShared;

            /// <summary>The peer that sends. None means the reporter.</summary>
            public readonly PeerId Sender;

            /// <summary>The player whose action set this off, or None if nobody's did.</summary>
            public readonly PeerId Cause;

            public Context(PeerId sender, PeerId cause)
            {
                IsShared = true;
                Sender = sender;
                Cause = cause;
            }
        }

        public static Context Current { get; private set; }

        public static bool IsRunning => Current.IsShared;

        /// <summary>
        /// True when this machine sends for the call being made. Always true outside a
        /// shared event, where the call was made on this machine alone.
        /// </summary>
        public static bool ShouldSend => !Current.IsShared || IsLocal(Current.Sender);

        /// <summary>
        /// The same question for something that acts as a player, such as a trigger set off
        /// by another trigger. The player who caused it answers if they are still here.
        /// </summary>
        public static bool ShouldSendAsCause =>
            !Current.IsShared || IsLocal(IsPresent(Current.Cause) ? Current.Cause : Current.Sender);

        public static void Invoke(UnityEvent sharedEvent, PeerId sender = default, PeerId cause = default)
            => Invoke(sharedEvent, new Context(sender, cause));

        public static void Invoke<T>(UnityEvent<T> sharedEvent, T argument, PeerId sender = default, PeerId cause = default)
        {
            if (sharedEvent == null) return;

            Context previous = Current;
            Current = new Context(sender, cause);
            try
            {
                sharedEvent.Invoke(argument);
            }
            finally
            {
                Current = previous;
            }
        }

        public static void Invoke(UnityEvent unityEvent, Context context)
        {
            if (unityEvent == null) return;

            Context previous = Current;
            Current = context;
            try
            {
                unityEvent.Invoke();
            }
            finally
            {
                Current = previous;
            }
        }

        /// <summary>
        /// Raises an event that fires on this machine alone, even if a shared event led to it.
        /// </summary>
        public static void InvokeLocal(UnityEvent localEvent) => Invoke(localEvent, default(Context));

        public static void InvokeLocal<T>(UnityEvent<T> localEvent, T argument)
        {
            if (localEvent == null) return;

            Context previous = Current;
            Current = default;
            try
            {
                localEvent.Invoke(argument);
            }
            finally
            {
                Current = previous;
            }
        }

        public static void Run(Action action) => Run(action, new Context(PeerId.None, PeerId.None));

        public static void Run(Action action, Context context)
        {
            Context previous = Current;
            Current = context;
            try
            {
                action();
            }
            finally
            {
                Current = previous;
            }
        }

        private static bool IsLocal(PeerId sender)
        {
            INetSession session = Net.Net.Session;
            if (session == null) return true;

            return (IsPresent(sender) ? sender : session.Reporter) == session.LocalPeer;
        }

        public static bool IsPresent(PeerId peer)
        {
            INetSession session = Net.Net.Session;
            if (session == null || !peer.IsValid) return false;

            for (int i = 0; i < session.Peers.Count; i++)
            {
                if (session.Peers[i] == peer) return true;
            }
            return false;
        }
    }
}
