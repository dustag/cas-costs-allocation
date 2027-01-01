using System.Text.Json;
using System.Text.Json.Nodes;
using FraisCAS.Core.Models;

namespace FraisCAS.Core.Sharing;

/// <summary>
/// Three-way merge of a shared course, when this phone changed it while another CdC changed the server copy.
/// </summary>
/// <remarks>
/// The unit of merge is a course field (or group of fields), a person or an expense, matched by their Guid. Against the
/// common ancestor (the course as last synchronised), a side that changed a unit wins; when both changed the same unit,
/// the server copy wins (it is already what the others see). Adding and deleting are changes like any other.
/// </remarks>
public static class CourseMerge
{
    /// <summary>
    /// Course fields merged as units. Section id, name and parameters form one unit: they are always changed together
    /// when a section is chosen.
    /// </summary>
    private static readonly string[][] CourseFields =
    [
        ["Title"], ["Date"], ["EndDate"], ["Notes"],
        ["SectionId", "SectionName", "Parameters"],
        ["ParticipantContribution"], ["PaymentsThroughLeader"],
    ];

    /// <summary>Serializer options: the model's defaults.</summary>
    private static readonly JsonSerializerOptions Options = new();

    /// <summary>Merges local changes and server changes made since a common ancestor.</summary>
    /// <param name="ancestor">The course as last synchronised.</param>
    /// <param name="local">The course on this phone, with its unsent changes.</param>
    /// <param name="remote">The course on the server.</param>
    /// <returns>
    /// The merged course, with the local sharing state and creation date. A person or expense added on this phone
    /// whose share number was taken in the meantime on the server gets a new number, and its token follows it.
    /// </returns>
    public static Course Merge(Course ancestor, Course local, Course remote)
    {
        JsonObject a = ToJson(ancestor), l = ToJson(local), r = ToJson(remote);
        var merged = r.DeepClone().AsObject();

        foreach (var unit in CourseFields)
        {
            var localChanged = unit.Any(f => !JsonNode.DeepEquals(a[f], l[f]));
            var remoteChanged = unit.Any(f => !JsonNode.DeepEquals(a[f], r[f]));
            if (!localChanged || remoteChanged) continue;
            foreach (var f in unit) merged[f] = l[f]?.DeepClone();
        }

        merged["People"] = MergeEntities(a["People"], l["People"], r["People"], out var fromLocalPeople);
        merged["Expenses"] = MergeEntities(a["Expenses"], l["Expenses"], r["Expenses"], out var fromLocalExpenses);
        // Shared expenses get their number from the server: a new one has none yet, so none is renumbered.
        merged["SharedExpenses"] = MergeEntities(a["SharedExpenses"], l["SharedExpenses"], r["SharedExpenses"], out _);

        var result = merged.Deserialize<Course>(Options)!;
        result.Sharing = local.Sharing;
        result.CreatedAt = local.CreatedAt;
        result.UpdatedAt = local.UpdatedAt;

        var renumbered = Renumber(result.People, fromLocalPeople, p => p.Id, p => p.ShareId, (p, id) => p.ShareId = id);
        Renumber(result.Expenses, fromLocalExpenses, e => e.Id, e => e.ShareId, (e, id) => e.ShareId = id);
        if (result.Sharing is { } sharing)
        {
            // The token of a renumbered person moves with it (tokens are indexed by share number).
            foreach (var (oldId, newId) in renumbered)
            {
                if (sharing.PersonTokens.Remove(oldId, out var token)) sharing.PersonTokens[newId] = token;
            }
        }
        return result;
    }

    /// <summary>
    /// Merges only the shared expenses, for a participant: they may add and change their own shared expenses, while
    /// the rest of the course always comes from the server.
    /// </summary>
    /// <param name="ancestor">The shared expenses as last synchronised.</param>
    /// <param name="local">The shared expenses on this phone, with their unsent changes.</param>
    /// <param name="remote">The shared expenses on the server.</param>
    /// <returns>The merged shared expenses: a side that changed one wins, the server when both did.</returns>
    public static List<SharedExpense> MergeShared(IEnumerable<SharedExpense> ancestor, IEnumerable<SharedExpense> local,
        IEnumerable<SharedExpense> remote)
    {
        var merged = MergeEntities(JsonSerializer.SerializeToNode(ancestor.ToList(), Options),
            JsonSerializer.SerializeToNode(local.ToList(), Options),
            JsonSerializer.SerializeToNode(remote.ToList(), Options), out _);
        return merged.Deserialize<List<SharedExpense>>(Options) ?? [];
    }

    /// <summary>Serializes a course for comparison, without the fields that are not merged.</summary>
    /// <param name="course">The course.</param>
    /// <returns>Its JSON object.</returns>
    private static JsonObject ToJson(Course course)
    {
        var json = JsonSerializer.SerializeToNode(course, Options)!.AsObject();
        json.Remove("Sharing");
        return json;
    }

    /// <summary>Merges a list of people, expenses or shared expenses, matched by their <c>Id</c>.</summary>
    /// <param name="ancestor">The list in the ancestor.</param>
    /// <param name="local">The list on this phone.</param>
    /// <param name="remote">The list on the server.</param>
    /// <param name="fromLocal">The ids of the entities whose local version was kept.</param>
    /// <returns>
    /// The merged list: the server order, then the entities that exist only on this phone, in their local order.
    /// </returns>
    private static JsonArray MergeEntities(JsonNode? ancestor, JsonNode? local, JsonNode? remote, out HashSet<Guid> fromLocal)
    {
        Dictionary<Guid, JsonNode> a = Index(ancestor), l = Index(local), r = Index(remote);
        fromLocal = [];
        var order = r.Keys.Concat(l.Keys.Where(id => !r.ContainsKey(id))).Concat(a.Keys).Distinct();
        var result = new JsonArray();
        foreach (var id in order)
        {
            a.TryGetValue(id, out var av);
            l.TryGetValue(id, out var lv);
            r.TryGetValue(id, out var rv);
            var localChanged = !JsonNode.DeepEquals(av, lv);
            var remoteChanged = !JsonNode.DeepEquals(av, rv);
            var keepLocal = localChanged && !remoteChanged;
            var chosen = keepLocal ? lv : rv;
            if (chosen is null) continue; // deleted on the side that wins
            if (keepLocal) fromLocal.Add(id);
            result.Add(chosen.DeepClone());
        }
        return result;
    }

    /// <summary>Indexes the entities of a JSON array by their <c>Id</c>.</summary>
    /// <param name="list">The array, or null.</param>
    /// <returns>Each entity by id.</returns>
    private static Dictionary<Guid, JsonNode> Index(JsonNode? list) =>
        list?.AsArray().Where(e => e is not null).ToDictionary(e => e!["Id"]!.GetValue<Guid>(), e => e!) ?? [];

    /// <summary>
    /// Gives a new share number to the entities kept from this phone whose number is also used by another entity.
    /// </summary>
    /// <typeparam name="T">Person or expense.</typeparam>
    /// <param name="items">The merged entities.</param>
    /// <param name="fromLocal">The ids of the entities kept from this phone.</param>
    /// <param name="id">Gets the Guid of an entity.</param>
    /// <param name="getShareId">Gets the share number of an entity.</param>
    /// <param name="setShareId">Sets the share number of an entity.</param>
    /// <returns>The old and new number of each renumbered entity.</returns>
    private static List<(int Old, int New)> Renumber<T>(List<T> items, HashSet<Guid> fromLocal, Func<T, Guid> id,
        Func<T, int?> getShareId, Action<T, int> setShareId)
    {
        var renumbered = new List<(int, int)>();
        // Numbers of the entities that keep theirs: those from the server, which the others already know.
        var taken = items.Where(i => !fromLocal.Contains(id(i))).Select(getShareId).OfType<int>().ToHashSet();
        var next = items.Max(getShareId) ?? 0;
        foreach (var item in items.Where(i => fromLocal.Contains(id(i))))
        {
            if (getShareId(item) is not { } number) continue;
            if (taken.Add(number)) continue;
            setShareId(item, ++next);
            renumbered.Add((number, next));
            taken.Add(next);
        }
        return renumbered;
    }
}
