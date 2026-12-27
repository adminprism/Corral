using Corral.Models;

namespace Corral.Fences;

internal sealed class TabGroups(AppState state)
{
    public static bool IsHost(FenceModel fence) =>
        fence.Kind == FenceKind.Icons && (string.IsNullOrEmpty(fence.GroupId) || fence.TabActive);

    public static bool SameGroup(FenceModel left, FenceModel right) => ReferenceEquals(left, right) ||
        (!string.IsNullOrEmpty(left.GroupId) && left.GroupId == right.GroupId);

    public IReadOnlyList<FenceModel> Members(FenceModel fence)
    {
        if (fence.Kind != FenceKind.Icons || string.IsNullOrEmpty(fence.GroupId)) return [fence];
        return InOrder(state.Fences.Where(item => item.Kind == FenceKind.Icons && SameGroup(item, fence)));
    }

    private static List<FenceModel> InOrder(IEnumerable<FenceModel> fences) =>
        fences.OrderBy(f => f.TabOrder).ThenBy(f => f.Id, StringComparer.Ordinal).ToList();

    public void Activate(FenceModel tab)
    {
        foreach (var member in Members(tab))
            member.TabActive = !string.IsNullOrEmpty(tab.GroupId) && ReferenceEquals(member, tab);
    }

    public void Join(FenceModel incoming, FenceModel target)
    {
        if (incoming.Kind != FenceKind.Icons || target.Kind != FenceKind.Icons || SameGroup(incoming, target)) return;
        var existing = Members(target);
        var host = existing.FirstOrDefault(IsHost) ?? existing[0];
        var members = existing.Concat(Members(incoming)).ToList();
        Normalize(members, host);
        Log.Info($"Области соединены вкладками: {string.Join(", ", members.Select(item => item.Title))}.");
    }

    public void Detach(FenceModel tab)
    {
        if (string.IsNullOrEmpty(tab.GroupId)) return;
        var rest = Members(tab).Where(item => !ReferenceEquals(item, tab)).ToList();
        Clear(tab);
        Normalize(rest);
    }

    public static void Repair(List<FenceModel> fences)
    {
        foreach (var fence in fences)
            if (fence.Kind != FenceKind.Icons || string.IsNullOrWhiteSpace(fence.GroupId)) Clear(fence);
        foreach (var group in fences.Where(fence => fence.GroupId.Length > 0).GroupBy(fence => fence.GroupId))
            Normalize(InOrder(group));
    }

    private static void Normalize(List<FenceModel> members, FenceModel? host = null)
    {
        if (members.Count == 0) return;
        if (members.Count == 1)
        {
            Clear(members[0]);
            return;
        }

        host ??= members.FirstOrDefault(f => f.TabActive) ?? members[0];
        string groupId = string.IsNullOrEmpty(host.GroupId) ? Guid.NewGuid().ToString("N") : host.GroupId;
        bool keep = members.Any(f => f.KeepVisible);
        for (int i = 0; i < members.Count; i++)
        {
            var member = members[i];
            member.GroupId = groupId;
            member.TabOrder = i;
            member.TabActive = ReferenceEquals(member, host);
            member.KeepVisible = keep;
            member.RolledUp = host.RolledUp;
            member.MonitorDevice = host.MonitorDevice;
            member.X = host.X;
            member.Y = host.Y;
            member.Width = host.Width;
            member.Height = host.Height;
        }
    }

    private static void Clear(FenceModel fence)
    {
        fence.GroupId = "";
        fence.TabOrder = 0;
        fence.TabActive = false;
    }
}
