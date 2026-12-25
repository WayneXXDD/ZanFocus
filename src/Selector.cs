using System.Numerics;
using System.Text.Json;

namespace ZanFocus;

internal readonly record struct Enemy(ulong Id, Vector3 Pos, bool Marked, bool Protected, bool Reachable);
internal readonly record struct Choice(ulong Id, int Marks, bool Own, int Total, float Distance2)
{
    public bool Beats(Choice b) =>
        Marks != b.Marks ? Marks > b.Marks :
        Own != b.Own ? Own :
        Total != b.Total ? Total > b.Total :
        Distance2 != b.Distance2 ? Distance2 < b.Distance2 : Id < b.Id;
}

internal static class Selector
{
    public static bool Own(uint status, uint source, uint self, float time)
        => status == 3202 && self != 0 && source == self && time > 0 && float.IsFinite(time);

    public static bool Protected(uint id) => id is 81 or 82 or 418 or 1301 or 1302 or 2413 or 2648 or 3039 or 4352;
    public static bool InZone(bool logged, bool pvp, bool duty, uint job, bool alive)
        => logged && pvp && duty && job == 34 && alive;

    // The game checks cast distance and line of sight for each possible center.
    // Secondary victims can be outside the player's cast range.
    public static Choice Find(ReadOnlySpan<Enemy> all, Vector3 origin, bool anchors, bool exclude)
    {
        Choice best = default;
        foreach (ref readonly var a in all)
        {
            if (!a.Reachable || (!anchors && !a.Marked) || (exclude && a.Protected)) continue;
            float d = Vector3.DistanceSquared(a.Pos,origin);
            if (!float.IsFinite(d)) continue;
            int marks=0, total=0;
            foreach (ref readonly var b in all)
            {
                if (exclude && b.Protected) continue;
                if (Vector3.DistanceSquared(a.Pos,b.Pos) <= 25f)
                {
                    total++;
                    if (b.Marked) marks++;
                }
            }
            var v = new Choice(a.Id,marks,a.Marked,total,d);
            if (marks>0 && v.Beats(best)) best=v;
        }
        return best;
    }

    public static bool OtherOff(string json)
    {
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions { AllowTrailingCommas=true });
        return doc.RootElement.TryGetProperty("ModuleEnabled",out var mods)
            && mods.TryGetProperty("SamuraiZantetsuken",out var m) && m.ValueKind==JsonValueKind.False;
    }
}
internal readonly record struct Gate(bool Conflict, bool Guard, bool Casting, bool Queued, float Lock)
{
    public string? Reason => Conflict ? "PvPAuto 已啟用斬鐵劍或無法確認" :
        Guard ? "防禦中" : Casting ? "遊戲顯示詠唱中" : Queued ? "有技能排隊" :
        Lock > 0 || !float.IsFinite(Lock) ? "動作鎖" : null;
}
internal sealed class Dispatch
{
    private long until;
    public bool Waiting(long now) => now < until;
    public bool Ready(long now, Choice choice, int minimum, Gate gate, uint status)
        => !Waiting(now) && gate.Reason==null && status==0 && choice.Id!=0 && choice.Marks>=Math.Clamp(minimum,1,8);
    public void Sent(long now, bool accepted) => until=now+(accepted?2500:300);
}
