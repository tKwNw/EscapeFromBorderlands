namespace EscapeFromBorderlands.Client;

internal static class GrenadeFlashWork
{
    // Only scale EFB's visual input to AddBlindEffect. Keep native bot coefficients
    // and downstream eyewear/AI modifiers intact. Fade to zero at the edge.
    internal static float BotBlindSeconds(float duration, float exposure)
    {
        if (!(duration > 0f && exposure > 0f))
            return 0f;
        var seconds = duration * exposure;
        // Larger proportional boost for partial flashes, at most three extra seconds.
        return seconds + System.Math.Min(3f, seconds * (2f - exposure));
    }

    // Occlusion cannot change a target for which every effect is already zero.
    // Do not discard bot sound-only flashes, owner immunity, or contusion.
    internal static bool HasEffect(float visual, float sound, float contusion, bool stun, bool burn, bool activeBot) =>
        visual > 0f && (stun || burn) || activeBot && (sound > 0f || visual > 0f) || contusion > 2f;
}
