using UnityEngine;

public static class VehicleCollisionUtil
{
    private static readonly Collider[] overlaps = new Collider[32];

    public static bool BlocksMove(Transform self, Vector3 newPosition, Vector3 movement, Vector3 bodySize)
    {
        if (movement.sqrMagnitude < 1e-10f) return false;

        Vector3 halfExtents = bodySize * (0.5f * 0.9f);
        Vector3 center = newPosition + Vector3.up * (halfExtents.y + 0.15f);

        int count = Physics.OverlapBoxNonAlloc(center, halfExtents, overlaps,
            self.rotation, ~0, QueryTriggerInteraction.Ignore);

        Vector3 movementDirection = movement.normalized;

        for (int i = 0; i < count; i++)
        {
            Collider c = overlaps[i];
            if (c.transform == self || c.transform.IsChildOf(self)) continue;

            if (c.GetComponentInParent<AIVehicle>() == null &&
                c.GetComponentInParent<VehicleController>() == null)
                continue;

            Vector3 towardOther = c.bounds.center - self.position;
            towardOther.y = 0f;

            if (towardOther.sqrMagnitude < 1e-6f) return true;

            if (Vector3.Dot(movementDirection, towardOther.normalized) > 0f)
                return true;
        }

        return false;
    }
}
