using UnityEngine;

namespace Baanish.Karambit;

internal sealed class Lrmc2Animation : MonoBehaviour
{
    private AnimationClip clip = null!;
    private float time;
    private float end;
    private float speed;

    public static void Unfold(Transform carrier) => Play(carrier, 1f, 3f, 1f);

    public static void OpenBay(Transform carrier) => Play(carrier, 3.4f, 8.75f, 2f);

    private static void Play(Transform carrier, float start, float end, float speed)
    {
        var model = carrier.Find("baanish_lrmc2_interloper");
        if (model == null || !model.TryGetComponent<Animation>(out var animation) || animation.clip == null)
            return;
        if (!model.TryGetComponent<Lrmc2Animation>(out var player))
            player = model.gameObject.AddComponent<Lrmc2Animation>();
        player.clip = animation.clip;
        player.time = start;
        player.end = end;
        player.speed = speed;
        player.enabled = true;
    }

    private void Update()
    {
        time = Mathf.Min(time + Time.deltaTime * speed, end);
        clip.SampleAnimation(gameObject, time);
        if (time >= end)
            enabled = false;
    }
}
