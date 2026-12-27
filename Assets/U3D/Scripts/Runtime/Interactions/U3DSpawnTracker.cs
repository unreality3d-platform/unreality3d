using UnityEngine;
using U3D.Net;

namespace U3D
{
    /// <summary>
    /// Rides on every object a U3DObjectSpawner creates. Tells the spawner when the
    /// object arrives and when it goes, on every peer, so each machine keeps its own
    /// count without anything being transmitted.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NetEntity))]
    public class U3DSpawnTracker : NetComponent
    {
        private U3DObjectSpawner _spawner;
        private ushort _id;
        private bool _despawned;
        private bool _retryOrigin;

        private static bool _quitting;
        private static bool _warnedAboutLocalDestroy;

        /// <summary>The call that made this object, so a local replacement counts the same way.</summary>
        internal SharedEvent.Context SpawnedBy { get; private set; }

        protected override void OnNetSpawn()
        {
            _id = Entity.Id;
            _despawned = false;
            _retryOrigin = Entity.Origin != 0 && !TryAttachToOrigin();
        }

        /// <summary>
        /// Someone joining late can be told about this object before the one whose spawner
        /// made it, so the search runs once more after everything has arrived.
        /// </summary>
        protected override void OnNetTick()
        {
            if (!_retryOrigin) return;

            _retryOrigin = false;
            TryAttachToOrigin();
        }

        private bool TryAttachToOrigin()
        {
            if (Session == null) return false;
            if (!Session.TryGetEntity(Entity.Origin, out NetEntity origin) || origin == null) return false;

            Attach(FindSpawner(origin));
            return true;
        }

        /// <summary>
        /// Inside a spawned prefab a spawner on a child shares the prefab's own ID, so it is
        /// looked for among that object's parts. With more than one there, nothing says
        /// which of them made this object, so none is picked.
        /// </summary>
        private static U3DObjectSpawner FindSpawner(NetEntity origin)
        {
            U3DObjectSpawner found = origin.GetComponent<U3DObjectSpawner>();
            if (found != null && found.networkedSpawn) return found;

            found = null;
            for (int i = 0; i < origin.Components.Count; i++)
            {
                if (!(origin.Components[i] is U3DObjectSpawner spawner) || !spawner.networkedSpawn) continue;
                if (found != null) return null;
                found = spawner;
            }

            return found;
        }

        protected override void OnNetDespawn()
        {
            _despawned = true;
        }

        internal void Attach(U3DObjectSpawner spawner)
        {
            if (spawner == null) return;
            if (_spawner == spawner) return;

            _spawner = spawner;
            SpawnedBy = SharedEvent.Current;
            _spawner.RegisterInstance(this);
        }

        private void OnApplicationQuit()
        {
            _quitting = true;
        }

        private void OnDestroy()
        {
            if (_quitting) return;

            bool wasLocalOnly = _id != 0 && !_despawned;

            if (wasLocalOnly && !_warnedAboutLocalDestroy)
            {
                _warnedAboutLocalDestroy = true;
                Debug.LogWarning($"'{name}' was destroyed with Destroy(), so it disappeared on this screen only and will not be replaced. Add a U3D Destroyable component and call Request Destroy on it instead to remove it for everyone.");
            }

            if (_spawner != null)
                _spawner.OnInstanceDestroyed(this, wasLocalOnly);
        }
    }
}