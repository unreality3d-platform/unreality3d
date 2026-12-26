using U3D.Net;
using UnityEngine;
using UnityEngine.Events;
using System.Collections.Generic;

namespace U3D
{
    /// <summary>
    /// Fires one event on every player's machine when this volume goes from empty to
    /// occupied and another when it goes back to empty. Occupancy covers everyone in the
    /// room, so the events fire on the first thing in and the last thing out.
    ///
    /// Each machine announces only whether its own player, or an object that player owns,
    /// is inside. Every machine keeps the set of players who have announced and counts
    /// unowned objects from its own copies. The zone is occupied while either holds
    /// anything, and each machine fires its own events from that.
    ///
    /// Cleared waits briefly after the zone empties, because an object changing owner
    /// inside the zone is counted by nobody for a moment.
    ///
    /// Multiple instances on one entity are expected — the same stacking pattern as
    /// U3DEnterTrigger. Each instance computes its own index in OnNetSpawn and packs it
    /// into the low byte of the payload alongside the event type in the high byte.
    ///
    /// Trigger Once covers the shared zone: the pair fires for the first time the zone
    /// fills and empties, whoever is inside, and then stops.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    [RequireComponent(typeof(NetEntity))]
    public class U3DTriggerZone : NetComponent
    {
        [Header("Zone Configuration")]
        [Tooltip("Only respond to objects with a specific tag")]
        [SerializeField] private bool requireTag = false;

        [Tooltip("Tag required to count as an occupant")]
        [SerializeField] private string requiredTag = "Player";

        [Tooltip("Fire the pair once, then stop. The zone fires Occupied on the first thing in and Cleared when it empties, and after that stays quiet no matter who enters. Call ResetZone() to re-arm it. Leave this off for a zone that should keep working every time, like a door that stays open while anyone is standing in it.")]
        [SerializeField] private bool triggerOnce = false;

        [Header("Events")]
        [Tooltip("Fired on every player's machine when the zone goes from empty to occupied")]
        public UnityEvent OnZoneOccupied;

        [Tooltip("Fired on every player's machine when the zone goes from occupied to empty")]
        public UnityEvent OnZoneCleared;

        private sealed class Occupant
        {
            public Collider Collider;
            public NetEntity Entity;
            public Vector3 BoundsOffset;
            public Vector3 BoundsSize;
        }

        private const int EventOccupied = 0;
        private const int EventCleared = 1;

        private const float ClearDelay = 0.3f;
        private const float BoundsMargin = 0.25f;

        private bool hasTriggered = false;

        private readonly List<Occupant> _occupants = new List<Occupant>();
        private readonly HashSet<PeerId> _playersInside = new HashSet<PeerId>();
        private Collider[] _zoneColliders;

        private bool _announced = false;
        private bool _wasOccupied = false;
        private bool _clearPending = false;
        private float _emptySince = 0f;

        private NetMessage _message;
        private int _instanceIndex;

        private void Awake()
        {
            GetComponent<Collider>().isTrigger = true;
            _zoneColliders = GetComponentsInChildren<Collider>(true);
        }

        protected override void OnNetSpawn()
        {
            _instanceIndex = 0;
            var siblings = Entity.Components;
            for (int i = 0; i < siblings.Count; i++)
            {
                if (siblings[i] == this) break;
                if (siblings[i] is U3DTriggerZone) _instanceIndex++;
            }

            _message = RegisterMessage(NetKeys.ZoneTransition, OnZoneReceived);

            if (Session != null)
            {
                Session.PeerLeft += HandlePeerLeft;
                Session.PeerReachable += HandlePeerReachable;
            }
        }

        protected override void OnNetDespawn()
        {
            Unsubscribe();
            _playersInside.Clear();
            _announced = false;
        }

        private void OnDestroy()
        {
            Unsubscribe();
        }

        private void Unsubscribe()
        {
            if (Session == null) return;
            Session.PeerLeft -= HandlePeerLeft;
            Session.PeerReachable -= HandlePeerReachable;
        }

        private void Update()
        {
            if (_occupants.Count == 0 && _playersInside.Count == 0 && !_announced && !_wasOccupied) return;
            RefreshOccupancy();
        }

        private void OnTriggerEnter(Collider other)
        {
            if (requireTag && !other.CompareTag(requiredTag)) return;

            if (IndexOfOccupant(other) < 0)
            {
                _occupants.Add(new Occupant
                {
                    Collider = other,
                    Entity = other.GetComponentInParent<NetEntity>(),
                    BoundsOffset = other.bounds.center - other.transform.position,
                    BoundsSize = other.bounds.size
                });
            }

            if (isActiveAndEnabled) RefreshOccupancy();
        }

        private void OnTriggerExit(Collider other)
        {
            int index = IndexOfOccupant(other);
            if (index < 0) return;

            _occupants.RemoveAt(index);
            if (isActiveAndEnabled) RefreshOccupancy();
        }

        private int IndexOfOccupant(Collider other)
        {
            for (int i = 0; i < _occupants.Count; i++)
                if (_occupants[i].Collider == other) return i;
            return -1;
        }

        /// <summary>
        /// Single place occupancy changes are turned into announcements and events. Entry,
        /// exit, arriving messages and the per-frame check all route through here. The
        /// per-frame check is what notices an object changing owner while it is inside.
        /// </summary>
        private void RefreshOccupancy()
        {
            RemoveDepartedOccupants();

            bool isNetworked = IsLive && _message != null;
            CountOccupants(isNetworked, out bool mine, out bool unowned);

            if (isNetworked && mine != _announced)
            {
                _announced = mine;
                _message.SendToAll(Pack(mine ? EventOccupied : EventCleared));
            }

            if (mine || unowned || _playersInside.Count > 0)
            {
                _clearPending = false;
                if (_wasOccupied) return;

                _wasOccupied = true;
                if (triggerOnce && hasTriggered) return;

                SharedEvent.Invoke(OnZoneOccupied);
                return;
            }

            if (!_wasOccupied) return;

            if (isNetworked)
            {
                if (!_clearPending)
                {
                    _clearPending = true;
                    _emptySince = Time.time;
                    return;
                }

                if (Time.time - _emptySince < ClearDelay) return;
            }

            _clearPending = false;
            _wasOccupied = false;
            if (triggerOnce && hasTriggered) return;

            if (triggerOnce) hasTriggered = true;
            SharedEvent.Invoke(OnZoneCleared);
        }

        /// <summary>
        /// Sorts what this machine can see inside the zone. An object owned by another
        /// player is left out, because that player's machine announces it.
        /// </summary>
        private void CountOccupants(bool isNetworked, out bool mine, out bool unowned)
        {
            mine = false;
            unowned = false;

            for (int i = 0; i < _occupants.Count; i++)
            {
                NetEntity entity = _occupants[i].Entity;

                if (isNetworked && entity != null && entity.IsLive && entity.IsOwned)
                {
                    if (entity.HasAuthority) mine = true;
                }
                else
                {
                    unowned = true;
                }
            }
        }

        private ushort Pack(int eventType) => (ushort)((eventType << 8) | _instanceIndex);

        /// <summary>
        /// Another player's machine says whether that player, or an object they own, is
        /// inside. The low byte of the packed UShort selects which instance the message is
        /// for; the high byte is occupied or cleared. This machine's own announcement also
        /// arrives here and is ignored, because its occupants are already counted.
        /// </summary>
        private void OnZoneReceived(PeerId sender, object[] args)
        {
            if (args == null || args.Length == 0 || !(args[0] is ushort packed)) return;
            if ((packed & 0xFF) != _instanceIndex) return;
            if (Session == null || sender == Session.LocalPeer) return;

            if (((packed >> 8) & 0xFF) == EventOccupied)
                _playersInside.Add(sender);
            else
                _playersInside.Remove(sender);

            if (isActiveAndEnabled) RefreshOccupancy();
        }

        private void HandlePeerLeft(PeerId peer)
        {
            if (!_playersInside.Remove(peer)) return;
            if (isActiveAndEnabled) RefreshOccupancy();
        }

        /// <summary>
        /// A newcomer cannot see that this player is inside, so it is told as soon as it
        /// can be sent to.
        /// </summary>
        private void HandlePeerReachable(PeerId peer)
        {
            if (!_announced || _message == null) return;
            _message.SendTo(peer, Pack(EventOccupied));
        }

        /// <summary>
        /// Drops occupants that are gone without an OnTriggerExit: destroyed, switched off,
        /// or moved away while their collider was disabled, which is how a player teleports.
        /// A disabled collider still inside, such as a seated player's, stays counted.
        /// </summary>
        private void RemoveDepartedOccupants()
        {
            if (_occupants.Count == 0) return;

            bool hasZoneBounds = TryGetZoneBounds(out Bounds zoneBounds);

            for (int i = _occupants.Count - 1; i >= 0; i--)
            {
                Occupant occupant = _occupants[i];
                Collider body = occupant.Collider;

                if (body == null || !body.gameObject.activeInHierarchy)
                {
                    _occupants.RemoveAt(i);
                    continue;
                }

                if (body.enabled)
                {
                    occupant.BoundsOffset = body.bounds.center - body.transform.position;
                    occupant.BoundsSize = body.bounds.size;
                }

                if (!hasZoneBounds) continue;

                Bounds bodyBounds = new Bounds(body.transform.position + occupant.BoundsOffset, occupant.BoundsSize);
                if (!zoneBounds.Intersects(bodyBounds)) _occupants.RemoveAt(i);
            }
        }

        private bool TryGetZoneBounds(out Bounds bounds)
        {
            bounds = default;
            bool found = false;

            if (_zoneColliders == null) return false;

            for (int i = 0; i < _zoneColliders.Length; i++)
            {
                Collider zoneCollider = _zoneColliders[i];
                if (zoneCollider == null || !zoneCollider.isTrigger) continue;
                if (!zoneCollider.enabled || !zoneCollider.gameObject.activeInHierarchy) continue;

                if (found) bounds.Encapsulate(zoneCollider.bounds);
                else bounds = zoneCollider.bounds;
                found = true;
            }

            if (found) bounds.Expand(BoundsMargin * 2f);
            return found;
        }

        /// <summary>
        /// Forgets everything inside and clears the fired-once flag so the zone can fire
        /// again. Does not fire OnZoneCleared — this is a reset, not a departure.
        /// </summary>
        public void ResetZone()
        {
            _occupants.Clear();
            _playersInside.Clear();
            _wasOccupied = false;
            _clearPending = false;
            hasTriggered = false;
        }

        /// <summary>
        /// Whether anything is inside, including other players.
        /// </summary>
        public bool IsOccupied
        {
            get
            {
                RemoveDepartedOccupants();
                CountOccupants(IsLive && _message != null, out bool mine, out bool unowned);
                return mine || unowned || _playersInside.Count > 0;
            }
        }

        /// <summary>
        /// How many colliders this machine can see inside. Other players have no collider
        /// here, so they are not included.
        /// </summary>
        public int OccupantCount
        {
            get
            {
                RemoveDepartedOccupants();
                return _occupants.Count;
            }
        }

        /// <summary>
        /// Disabling the zone drops what this machine sees without firing anything here, and
        /// withdraws its announcement. Announcements from other players are kept, so they
        /// are still right if only this machine's zone was disabled.
        /// </summary>
        private void OnDisable()
        {
            _occupants.Clear();
            _wasOccupied = false;
            _clearPending = false;

            if (!_announced) return;

            _announced = false;
            if (IsLive && _message != null && Session != null && Session.IsConnected)
                _message.SendToAll(Pack(EventCleared));
        }
    }
}