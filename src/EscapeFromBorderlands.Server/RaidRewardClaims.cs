namespace EscapeFromBorderlands.Server;

// Multiple players can finish one raid concurrently. Keep each profile's
// claim independent and evict only the oldest entry when the window fills.
internal sealed class RaidRewardClaims
{
    private readonly HashSet<(string Profile, string Token)> _seen = new();
    private readonly Queue<(string Profile, string Token)> _order = new();

    internal bool TryClaim(string profile, string token)
    {
        var key = (profile, token);
        lock (_seen)
        {
            if (!_seen.Add(key))
                return false;
            _order.Enqueue(key);
            if (_order.Count > 4096)
                _seen.Remove(_order.Dequeue());
            return true;
        }
    }
}
