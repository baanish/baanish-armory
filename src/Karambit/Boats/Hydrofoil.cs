using UnityEngine;

namespace Baanish.Boats;

public sealed class Hydrofoil : MonoBehaviour
{
    public Transform forward = null!, aft = null!;
    private Ship ship = null!;
    private BoxCollider? bowBlade, sternBlade;
    private float travel, rise;
    private bool damaged;

    private void Start() => ship = GetComponent<Ship>();

    private void FixedUpdate()
    {
        float goal = ship.disabled ? 0 : 1;
        if (travel != goal)
        {
            travel = Mathf.MoveTowards(travel, goal, 55f / 90 * Time.fixedDeltaTime);
            MoveStrut(forward, true, ref bowBlade);
            MoveStrut(aft, false, ref sternBlade);
        }
        if (!ship.LocalSim || travel < 1 && !ship.disabled) return;
        float speed = Mathf.Max(0, Vector3.Dot(ship.rb.linearVelocity, transform.forward));
        float lift = damaged || ship.disabled ? 0 : 1.45f * Mathf.InverseLerp(64, 484, speed * speed);
        if (lift > 0)
        {
            var rate = transform.InverseTransformDirection(ship.rb.angularVelocity);
            float roll = Mathf.Clamp(-4 * transform.right.y - .65f * rate.z, -.8f, .8f);
            float pitch = Mathf.Clamp(10 * transform.forward.y - 2 * rate.x, -1.8f, 1.8f);
            ship.rb.AddRelativeTorque(new Vector3(pitch, 0, roll) * (ship.rb.mass * 9.81f * lift / 1.45f));
        }
        if (rise == lift) return;
        rise = Mathf.MoveTowards(rise, lift, Time.fixedDeltaTime * 1.2f);
        foreach (var part in ship.parts)
        {
            if (part.IsDetached()) continue;
            if (part.JobFields.IsCreated)
                part.JobFields.RefCheckSafety().directionalDrag.z = Mathf.Lerp(.008f, .0047f, rise / 1.45f);
            var support = part.GetJobTransforms();
            var pos = support.localPosition;
            pos.y = -rise;
            support.localPosition = pos;
        }
    }

    private void MoveStrut(Transform strut, bool bow, ref BoxCollider? blade)
    {
        if (!strut || strut.parent.GetComponent<ShipPart>().IsDetached())
        {
            damaged = true;
            return;
        }
        BoatModel.Extend(strut, bow, travel);
        if (!ship.LocalSim) return;
        if (blade) blade.enabled = !ship.disabled;
        if (travel != 1 || blade) return;
        var part = strut.parent.GetComponent<ShipPart>();
        damaged |= part.hitPoints <= 0;
        part.onApplyDamage += hit => damaged |= hit.detached || hit.hitPoints <= 0;
        blade = part.gameObject.AddComponent<BoxCollider>();
        blade.center = part.transform.InverseTransformPoint(strut.GetChild(0).position);
        blade.size = new(2.06f, .12f, .48f);
    }

    private void OnCollisionEnter(Collision collision)
    {
        for (int i = 0; i < collision.contactCount; i++)
        {
            var hit = collision.GetContact(i).thisCollider;
            if (hit == bowBlade || hit == sternBlade) damaged = true;
        }
    }
}
