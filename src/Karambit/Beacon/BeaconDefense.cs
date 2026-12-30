using UnityEngine;

namespace Baanish.Beacon;

internal sealed class BeaconDefense : MonoBehaviour
{
    internal Aircraft Drone = null!;
    internal Vector3 Notch { get; private set; }
    private Missile? active;

    private void FixedUpdate()
    {
        if (Drone.disabled)
        {
            enabled = false;
            return;
        }
        Notch = Vector3.zero;
        Missile? infrared = null;
        Missile? radar = null;
        float soonest = float.MaxValue;
        foreach (var missile in Drone.GetMissileWarningSystem().knownMissiles)
        {
            if (missile == null || missile.disabled || missile.targetID != Drone.persistentID) continue;
            switch (missile.GetSeekerType())
            {
                case "IR":
                    infrared = missile;
                    break;
                case "ARH":
                case "SARH":
                    var delta = Drone.transform.position - missile.transform.position;
                    var closing = Vector3.Dot(delta.normalized, missile.rb.linearVelocity - Drone.rb.linearVelocity);
                    float time = delta.magnitude / Mathf.Max(closing, 1f);
                    if (time >= soonest) break;
                    radar = missile;
                    soonest = time;
                    break;
            }
        }
        if (radar != null)
        {
            var across = Vector3.Cross(Vector3.up, radar.GetEvasionPoint() - Drone.GlobalPosition()).normalized;
            Notch = Vector3.Dot(across, Drone.rb.linearVelocity) < 0f ? -across : across;
        }
        var threat = infrared != null ? infrared : soonest < 3f ? radar : null;
        if (ReferenceEquals(active, threat)) return;
        active = threat;
        var manager = Drone.countermeasureManager;
        if (threat == null) Drone.Countermeasures(false, manager.activeIndex);
        else if (manager.ChooseCountermeasure(threat) != "") Drone.Countermeasures(true, manager.activeIndex);
    }
}
