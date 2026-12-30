using HarmonyLib;
using UnityEngine;

namespace Baanish.Boats;

internal sealed class Hull
{
    private const float Shorten = 9.3f / 11.2f;

    private readonly BoatModel standard, sloped;
    private readonly MissileLauncher sam;

    private static Vector3 Pivot(string section) => section switch
    {
        "bow" => new(0, 0, 3.95f * Shorten),
        "stern" => new(0, 0, -3.95f * Shorten),
        "portside" => new(-.8f, 0, 0),
        "starboard" => new(.8f, 0, 0),
        _ => Vector3.zero
    };

    internal Hull(Shader shader, MissileLauncher sam)
    {
        standard = new BoatModel(shader, Pivot);
        sloped = new BoatModel(shader, Pivot, sam: true);
        this.sam = sam;
    }

    internal void Install(GameObject prefab, string module, ArmorProperties armor, float loadedMass)
    {
        var root = prefab.transform;
        var art = module == "sam" ? sloped : standard;
        float massScale = loadedMass / 7500f;
        root.Find("lights_external").gameObject.SetActive(false);
        foreach (var turret in prefab.GetComponentsInChildren<Turret>(true))
            turret.gameObject.SetActive(false);
        foreach (var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            filter.sharedMesh = null;

        Section("core", 1000, new(1.16f, 1.49f, 4.8f), -0.15f);
        Section("bow", 1250, new(1.24f, 1.02f, 3.1f), 0.1f);
        Section("stern", 1250, new(1.72f, 1.02f, 3.1f), 0.1f);
        Section("portside", 1750, new(.44f, .74f, 4.8f), -.04f);
        Section("starboard", 1750, new(.44f, .74f, 4.8f), -.04f);
        Section("bridge", 500, new(1.16f, .36f, 4.8f), .78f);

        void Section(string name, int mass, Vector3 size, float centerY)
        {
            var part = name == "core" ? root : root.Find(name);
            var body = part.GetComponent<ShipPart>();
            body.mass = mass * massScale;
            part.localPosition = Pivot(name);
            part.Find("forceTransform").localPosition = Vector3.right * (part.localPosition.x * .25f);
            var fields = Traverse.Create(body);
            fields.Field("armorProperties").SetValue(armor);
            fields.Field("displacement").SetValue(body.mass * .002f);
            fields.Field("directionalDrag").SetValue(new Vector3(1, 2, .008f));
            fields.Field("damageMaterial").GetValue<DamageMaterial>().indices = System.Array.Empty<byte>();
            Object.DestroyImmediate(part.GetComponent<MeshCollider>());
            var box = part.gameObject.AddComponent<BoxCollider>();
            box.center = Vector3.up * centerY;
            size.z *= Shorten;
            box.size = size;
            art.Section(part, name);
        }

        bool armed = module is "agm" or "sam";
        var bridge = root.Find("bridge");
        var deck = module == "sam" ? new GameObject("tubes").transform :
            art.Mount(bridge, armed ? "vls" : module == "nuclear" ? "clean" : module);
        if (module == "sam")
        {
            deck.SetParent(bridge, false);
            deck.gameObject.layer = bridge.gameObject.layer;
        }
        if (module == "nuclear") art.MarkNuclear(bridge, deck);
        if (armed) InstallCells(root, deck, art);
        var foils = prefab.AddComponent<Hydrofoil>();
        foils.enabled = false;
        if (module == "jam")
        {
            var jammer = prefab.AddComponent<BoatJammer>();
            jammer.bearing = art.Mount(root.Find("bridge"), "bearing");
            jammer.bearing.localPosition = art.Hinge;
            jammer.array = art.Mount(jammer.bearing, "array");
            art.Mount(jammer.array, "radiator");
            jammer.generator = root.Find("stern").GetComponent<ShipPart>();
        }
        foils.forward = art.Leg(root.Find("bow"), 0);
        foils.aft = art.Leg(root.Find("stern"), 1);
        var jet = foils.aft.GetChild(0).Find("jet");
        art.Distances(prefab);
        var thrust = root.Find("stern/thrust");
        thrust.SetParent(jet, false);
        thrust.localPosition = Vector3.zero;

        root.Find("bridge/scanner").localPosition = new(0, .58f, 3 * Shorten);
        root.Find("keel").localPosition = new(0, -.87f, 0);
        root.Find("bow/bowSpray").localPosition = new(0, 0, .25f);
        root.Find("wakefoam/bowFoam").localPosition = new(0, 0, 4 * Shorten);
        root.Find("stern/thrusterMistR").localPosition = new(0, 0, -1.75f * Shorten);
        root.Find("stern/thrusterSprayR").localPosition = new(0, 0, -1.75f * Shorten);
        var engine = Traverse.Create(prefab.GetComponentInChildren<ShipPropulsion>(true));
        engine.Field("thrust").SetValue(28600f * massScale);
        engine.Field("steeringThrust").SetValue(4167f * massScale);
        prefab.GetComponent<Rigidbody>().angularDamping = 1.5f;
    }

    private void InstallCells(Transform root, Transform deck, BoatModel art)
    {
        var cells = art.Cells;
        var station = root.Find("stern/missileStation");
        station.gameObject.SetActive(true);
        station.position = root.TransformPoint(0, cells[0].y, 0);
        var turret = Traverse.Create(station.GetComponent<Turret>());
        var mode = turret.Field("targetAcquisitionMode");
        mode.SetValue(System.Enum.Parse(mode.GetValue().GetType(), "datalink"));
        var launcher = station.GetComponentInChildren<MissileLauncher>(true);
        var fields = Traverse.Create(launcher);
        if (art == sloped)
        {
            launcher.info = sam.info;
            launcher.missile = sam.missile;
            fields.Field("reloadTime").SetValue(Traverse.Create(sam).Field("reloadTime").GetValue());
            fields.Field("ejectionVelocity").SetValue(Vector3.forward * 44f);
            var donor = Traverse.Create(sam.GetComponentInParent<Turret>(true));
            foreach (string field in new[] { "targetAssessmentInterval", "lockTime" })
                turret.Field(field).SetValue(donor.Field(field).GetValue());
        }
        fields.Field("fireInterval").SetValue(art == sloped ? 2f : 1f);
        launcher.ammo = cells.Length;
        var tubes = new Transform[cells.Length];
        for (int i = 0; i < tubes.Length; i++)
        {
            art.Mount(deck, art == sloped ? "lid" + i / 3 : "lid").localPosition = cells[i];
            var tube = new GameObject("Cell " + (i + 1)).transform;
            tube.SetParent(art == sloped ? root : station, false);
            tube.position = root.TransformPoint(art.Starts[i]);
            tube.rotation = root.rotation * (art == sloped
                ? Quaternion.LookRotation(cells[i] - art.Starts[i])
                : Quaternion.Euler(-90, 0, 0));
            tubes[i] = tube;
        }
        fields.Field("launchTransforms").SetValue(tubes);
    }
}
