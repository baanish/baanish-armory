namespace BaanishArmory.Editor
{
    // The loadout panel's figures for an LRMC carrier, worked out from stock values.
    internal static class Lrmc2Stats
    {
        // The panel shows targetRequirements.maxRange, which the stock C450 leaves at a 1,000,000 m placeholder (540 nm).
        // The carrier shows how far its sustainer drives it at cruise speed instead; the glide after burnout is not counted.
        public static float CarrierRange(float burnTime, float cruiseSpeed) => burnTime * cruiseSpeed;
    }
}
