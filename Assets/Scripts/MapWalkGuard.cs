using UnityEngine;

namespace OfficeQuest
{
    // Prevent walking off the edge of an imported section. Portal crossings
    // are allowed before the destination floor is sampled.
    public sealed class MapWalkGuard
    {
        private readonly Transform map;
        private readonly RaycastHit[] hits = new RaycastHit[24];
        private Vector3 lastSafe;
        private bool hasSafe;

        public MapWalkGuard(Transform map) { this.map = map; }
        public void Reset() { hasSafe = false; }

        private bool Floor(Vector3 point, float feetY)
        {
            point.y = feetY + .32f;
            int count = Physics.RaycastNonAlloc(point, Vector3.down, hits, .88f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
                if (hits[i].collider != null && hits[i].normal.y >= .55f &&
                    hits[i].collider.transform.IsChildOf(map)) return true;
            return false;
        }

        public bool Allow(Vector3 feet, Vector3 head, Vector3 nextHead, OfficePortals portals)
        {
            if ((nextHead - head).sqrMagnitude < .000001f) return true;
            if (portals != null && portals.CanCross(head, nextHead)) return true;
            if (!Floor(head, feet.y)) return true;
            Vector3 side = Vector3.Cross(Vector3.up, nextHead - head).normalized * .08f;
            return Floor(nextHead, feet.y) || Floor(nextHead + side, feet.y) || Floor(nextHead - side, feet.y);
        }

        public bool Recover(Transform rig, CharacterController body, Transform head)
        {
            if (Floor(head.position, rig.position.y))
            { lastSafe = rig.position; hasSafe = true; return false; }
            if (!hasSafe || rig.position.y > lastSafe.y - 1.2f) return false;
            bool wasEnabled = body.enabled;
            body.enabled = false; rig.position = lastSafe; body.enabled = wasEnabled;
            return true;
        }
    }
}
