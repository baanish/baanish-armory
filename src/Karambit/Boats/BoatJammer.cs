using UnityEngine;

namespace Baanish.Boats;

public sealed class BoatJammer : MonoBehaviour
{
    internal const float Range = 5000;
    internal const float Standoff = 4500;
    public Transform bearing = null!, array = null!;
    public ShipPart generator = null!;
    private Ship ship = null!;
    private ShipPart deck = null!;
    private Hydrofoil foils = null!;
    private float travel, yaw, scan, pulse, received = -1;
    private Vector3 stowed;
    private Unit? target, jammed;
    internal bool Transmitting => Time.time - received <= .6f;
    internal Unit? Held => Time.time - received < 2 ? jammed : null;
    private bool Powered => deck && !deck.IsDetached() && deck.hitPoints > 0 &&
        generator && !generator.IsDetached() && generator.hitPoints > 0;

    private void Start()
    {
        ship = GetComponent<Ship>();
        foils = GetComponent<Hydrofoil>();
        deck = bearing.parent.GetComponent<ShipPart>();
        stowed = bearing.localPosition;
    }

    internal void ObservePulse(Unit radarOwner)
    {
        target = radarOwner;
        received = Time.time;
    }

    private void FixedUpdate()
    {
        if (!foils.enabled || !deck || deck.IsDetached()) return;
        if (ship.disabled && yaw != 0)
        {
            yaw = Mathf.MoveTowardsAngle(yaw, 0, 90 * Time.fixedDeltaTime);
            bearing.localRotation = Quaternion.Euler(0, yaw, 0);
            return;
        }
        float goal = ship.disabled ? 0 : 1;
        if (travel != goal)
        {
            travel = Mathf.MoveTowards(travel, goal, Time.fixedDeltaTime / 2.2f);
            bearing.localPosition = stowed + Vector3.up * (.31f * Mathf.Clamp01(travel * 5));
            array.localRotation = Quaternion.Euler(-90 * Mathf.InverseLerp(.2f, 1, travel), 0, 0);
            if (ship.LocalSim)
            {
                ship.rb.ResetCenterOfMass();
                var shift = bearing.localPosition - stowed + (array.localRotation * Vector3.forward - Vector3.forward) * 1.02f;
                ship.rb.centerOfMass += shift * (420 / ship.rb.mass);
            }
            return;
        }

        if (ship.disabled || !ship.NetworkHQ || !Powered) return;
        if (!ship.IsServer && !Transmitting) return;
        var origin = array.position + transform.up * 1.02f;
        if (ship.IsServer && Time.time >= scan)
        {
            scan = Time.time + 1;
            target = null;
            float nearest = Range * Range;
            foreach (var track in ship.NetworkHQ.trackingDatabase.Values)
            {
                if (!track.TryGetUnit(out var unit) || !Eligible(unit)) continue;
                var point = unit.radar.GetScanPoint().position;
                float distance = (point - origin).sqrMagnitude;
                if (distance > nearest || Physics.Linecast(origin, point, PhysicsLayers.StaticsMask)) continue;
                nearest = distance;
                target = unit;
            }
        }
        if (!target || !target.radar) return;
        var radar = target.radar.GetScanPoint().position;
        var offset = transform.InverseTransformDirection(radar - origin);
        float heading = Mathf.Atan2(offset.x, offset.z) * Mathf.Rad2Deg;
        yaw = Mathf.MoveTowardsAngle(yaw, heading, 90 * Time.fixedDeltaTime);
        bearing.localRotation = Quaternion.Euler(0, yaw, 0);
        if (!ship.IsServer || Time.time < pulse || Mathf.Abs(Mathf.DeltaAngle(yaw, heading)) > 3) return;
        pulse = Time.time + .2f;
        if (!Eligible(target) || offset.sqrMagnitude > Range * Range ||
            Physics.Linecast(origin, radar, PhysicsLayers.StaticsMask)) return;
        float supplied = Mathf.Clamp01(generator.hitPoints / 100);
        received = Time.time;
        jammed = target;
        target.Jam(new Unit.JamEventArgs { jamAmount = .32f * supplied, jammingUnit = ship });
    }

    internal bool Eligible(Unit unit) => Powered && unit && !unit.disabled && unit.NetworkHQ && unit.NetworkHQ != ship.NetworkHQ &&
        unit.radar && unit.radar.GetAttachedUnit() == unit && unit.HasRadarEmission() &&
        (unit == Held || ship.NetworkHQ.IsTargetPositionAccurate(unit, 10));
}
