using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Baanish.Boats;

internal static class BoatChutes
{
    private static readonly Vector3 Bow = new(0, .42f, 3.09f);
    private static readonly Vector3 Stern = new(0, .25f, -3.81f);
    private const float Spring = 2250;
    private static CargoDeploymentSystem prefab = null!;

    internal static void Build(GroundVehicle scout, Transform holder)
    {
        var stock = Traverse.Create(scout).Field("parachuteSystem").GetValue<GameObject>();
        prefab = Object.Instantiate(stock, holder).GetComponent<CargoDeploymentSystem>();
        var frame = prefab.transform.Find("LiftingFrame");
        frame.GetComponent<Renderer>().enabled = false;
        foreach (var rail in frame.GetComponentsInChildren<Collider>(true)) rail.enabled = false;
        var pair = Chutes(prefab);
        Object.DestroyImmediate(pair[1].gameObject);
        pair.RemoveAt(1);

        using var stream = typeof(BoatChutes).Assembly.GetManifestResourceStream("chute.mesh");
        using var data = new BinaryReader(stream);
        var canopy = ReadMesh(data, "Gores");
        var lines = ReadMesh(data, "Suspension lines");
        var fabric = new Material(pair[0].transform.Find("canopy").GetComponent<Renderer>().sharedMaterial);
        var mask = new Texture2D(1, 1);
        mask.SetPixel(0, 0, new Color(0, 0, 0, .18f));
        mask.Apply();
        foreach (string key in fabric.GetTexturePropertyNames())
        {
            var map = fabric.GetTexture(key);
            if (!map) continue;
            fabric.SetTexture(key, map.name switch
            {
                "parachute_b" => BoatModel.Texture("chute.png", false),
                "parachute_n" => BoatModel.Texture("chute-normal.png", true),
                _ => mask
            });
        }
        foreach (var chute in pair)
        {
            chute.transform.localRotation = Quaternion.identity;
            Traverse.Create(chute).Field("canopyMass").SetValue(60f);
            Traverse.Create(chute).Field("lineSpring").SetValue(Spring);
            foreach (var filter in chute.GetComponentsInChildren<MeshFilter>(true))
            {
                filter.sharedMesh = filter.name == "canopy" ? canopy : lines;
                filter.GetComponent<Renderer>().sharedMaterial = fabric;
            }
        }
    }

    private static Mesh ReadMesh(BinaryReader data, string name)
    {
        var points = new Vector3[data.ReadUInt16()];
        var uv = new Vector2[points.Length];
        var indices = new int[data.ReadUInt16()];
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = new(data.ReadSingle(), data.ReadSingle(), data.ReadSingle());
            uv[i] = new(data.ReadSingle(), data.ReadSingle());
        }
        for (int i = 0; i < indices.Length; i++) indices[i] = data.ReadUInt16();
        var mesh = new Mesh { name = name, vertices = points, uv = uv, triangles = indices };
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        return mesh;
    }

    private static List<Parachute> Chutes(CargoDeploymentSystem rig) =>
        Traverse.Create(rig).Field("listParachutes").GetValue<List<Parachute>>();

    internal static CargoDeploymentSystem Deploy(Ship ship)
    {
        var rig = Object.Instantiate(prefab, ship.transform);
        if (ship.IsServer) rig.Initialize(ship);
        else rig.enabled = false;
        var pair = Chutes(rig);
        pair[0].transform.position = ship.transform.TransformPoint(Bow);
        pair[1].transform.position = ship.transform.TransformPoint(Stern);
        return rig;
    }

    internal static System.Collections.IEnumerator ShowRemote(Ship ship)
    {
        var rig = Deploy(ship);
        var pair = Chutes(rig);
        var fields = Traverse.Create(pair[0]);
        var width = fields.Field("chuteScaleHorizontal").GetValue<AnimationCurve>();
        var depth = fields.Field("chuteScaleVertical").GetValue<AnimationCurve>();
        float rate = fields.Field("openRate").GetValue<float>();
        float radius = fields.Field("maxRadius").GetValue<float>();
        float length = fields.Field("lineSlackLength").GetValue<float>() + ship.definition.mass * 9.81f / (2 * Spring);
        float delay = Traverse.Create(rig).Field("chuteDelay").GetValue<float>();
        float open = 0;
        var direction = -ship.transform.forward;
        while (!ship.disabled && WaterManager.GetHeightAboveWater(ship.transform.position, 1) > .8f)
        {
            yield return null;
            delay -= Time.deltaTime;
            if (delay > 0) continue;
            var flow = NetworkSceneSingleton<LevelInfo>.i.GetWind(ship.GlobalPosition()) - ship.rb.linearVelocity;
            direction = Vector3.Slerp(direction, flow.normalized, Time.deltaTime * 3);
            open = Mathf.Min(1, open + rate * Time.deltaTime);
            float scale = width.Evaluate(open) * radius;
            foreach (var chute in pair)
            {
                var root = chute.transform;
                var canopy = root.GetChild(0);
                var lines = root.GetChild(1);
                if (!root.gameObject.activeSelf)
                {
                    root.gameObject.SetActive(true);
                    canopy.gameObject.SetActive(true);
                    lines.gameObject.SetActive(true);
                }
                float spread = 4 * scale - Mathf.Abs(root.localPosition.z);
                var axis = direction * (length * Mathf.Min(open * 4, 1)) +
                    ship.transform.forward * (Mathf.Sign(root.localPosition.z) * Mathf.Max(0, spread));
                canopy.position = root.position + axis;
                canopy.LookAt(root, ship.transform.forward);
                lines.LookAt(canopy, ship.transform.forward);
                canopy.localScale = new(scale, scale, radius * depth.Evaluate(open));
                lines.localScale = new(scale, scale, axis.magnitude);
            }
        }
        Object.Destroy(rig.gameObject);
    }
}
