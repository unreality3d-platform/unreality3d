using UnityEngine.Events;

namespace U3D
{
    /// <summary>
    /// Runs an event that fires on every player's machine, so anything it calls can tell
    /// that the other machines are making the same call.
    /// </summary>
    internal static class SharedEvent
    {
        private static int _depth;

        public static bool IsRunning => _depth > 0;

        public static void Invoke(UnityEvent sharedEvent)
        {
            if (sharedEvent == null) return;

            _depth++;
            try
            {
                sharedEvent.Invoke();
            }
            finally
            {
                _depth--;
            }
        }
    }
}
