using UnityEngine;

namespace Baanish.Karambit;

internal sealed class Lrmc2Animation : MonoBehaviour
{
    public const string ModelName = "baanish_lrmc2_interloper";

    private AnimationClip clip = null!;
    private float start;
    private float time;
    private float end;
    private float speed;

    public static void Unfold(Transform carrier, float delay, float speed) =>
        Play(carrier, RazorPolicy.UnfoldStart, RazorPolicy.UnfoldEnd, speed, delay);

    // Opens the doors and runs the pushers out; the returned player disables itself once the rounds are fully extended.
    public static Lrmc2Animation? OpenBay(Transform carrier) => Play(carrier, 3.4f, Lrmc2Policy.PushersExtendedClipTime, 2f);

    public static void CloseBay(Transform carrier) => Play(carrier, Lrmc2Policy.PushersExtendedClipTime, 8.75f, 2f);

    private static Lrmc2Animation? Play(Transform carrier, float start, float end, float speed, float delay = 0f)
    {
        var model = carrier.Find(ModelName);
        if (model == null || !model.TryGetComponent<Animation>(out var animation) || animation.clip == null)
            return null;
        if (!model.TryGetComponent<Lrmc2Animation>(out var player))
            player = model.gameObject.AddComponent<Lrmc2Animation>();
        player.clip = animation.clip;
        player.start = start;
        player.time = start - delay * speed;
        player.end = end;
        player.speed = speed;
        player.enabled = true;
        return player;
    }

    private void Update()
    {
        time = Mathf.Min(time + Time.deltaTime * speed, end);
        if (time < start)
            return;
        clip.SampleAnimation(gameObject, time);
        if (time >= end)
            enabled = false;
    }
}
