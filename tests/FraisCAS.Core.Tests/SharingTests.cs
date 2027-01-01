using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using FraisCAS.Core.Models;
using FraisCAS.Core.Sharing;

namespace FraisCAS.Core.Tests;

/// <summary>Unit tests for <see cref="CourseCrypto"/>, <see cref="SharedCourseMapper"/> and <see cref="CourseMerge"/>.</summary>
public class SharingTests
{
    /// <summary>Builds a course with a CdC, two participants, a car and every kind of expense that holds text.</summary>
    /// <returns>The course, with share numbers assigned.</returns>
    private static Course Sample()
    {
        var leader = new Person { Name = "Anne Leader", Phone = "+41 79 000 00 01", Email = "anne@example.ch", IsLeader = true };
        var bob = new Person { Name = "Bob Driver", Phone = "+41 79 000 00 02" };
        var carla = new Person { Name = "Carla Walker", TravelsIndependently = true };
        var course = new Course
        {
            Title = "Weissmies",
            Notes = "Meet at the station",
            SectionName = "Neuchâtel",
            Date = new DateTime(2027, 7, 3),
            EndDate = new DateTime(2027, 7, 4),
            People = [leader, bob, carla],
            Expenses =
            [
                new CarExpense { PayerId = bob.Id, Kilometers = 250, Extras = 12.5m },
                new LeaderOvernightExpense { PayerId = leader.Id, Nights = 1, PricePerNight = 70, Place = "Almageller hut" },
                new LeaderPublicTransportExpense { PayerId = leader.Id, Amount = 43.2m, Route = "Neuchâtel – Saas Grund" },
                new GuideExpense { PayerId = leader.Id, Amount = 300, GuideName = "Dora Guide" },
                new OtherExpense { PayerId = bob.Id, Amount = 20, Label = "Parking Saas" },
                new LeaderLiftExpense { PayerId = leader.Id, Amount = 42, Place = "Kreuzboden" },
            ],
        };
        SharedCourseMapper.AssignShareIds(course);
        return course;
    }

    /// <summary>An encrypted text decrypts back to the same text with the same key.</summary>
    [Fact]
    public void Encrypted_text_round_trips()
    {
        var key = CourseCrypto.NewKey();
        var cipher = CourseCrypto.Encrypt("Anne – Bob – Carla", key);

        Assert.DoesNotContain("Anne", cipher);
        Assert.Equal("Anne – Bob – Carla", CourseCrypto.Decrypt(cipher, key));
    }

    /// <summary>The same text encrypted twice gives two different ciphertexts (random IV).</summary>
    [Fact]
    public void Encryption_is_randomised()
    {
        var key = CourseCrypto.NewKey();
        Assert.NotEqual(CourseCrypto.Encrypt("x", key), CourseCrypto.Encrypt("x", key));
    }

    /// <summary>Decrypting with another key fails instead of returning garbage.</summary>
    [Fact]
    public void Wrong_key_is_rejected()
    {
        var cipher = CourseCrypto.Encrypt("secret", CourseCrypto.NewKey());
        Assert.Throws<CryptographicException>(() => CourseCrypto.Decrypt(cipher, CourseCrypto.NewKey()));
    }

    /// <summary>A ciphertext changed by a single byte is rejected by the MAC check.</summary>
    [Fact]
    public void Altered_ciphertext_is_rejected()
    {
        var key = CourseCrypto.NewKey();
        var bytes = System.Buffers.Text.Base64Url.DecodeFromChars(CourseCrypto.Encrypt("secret", key));
        bytes[20] ^= 1;
        var altered = System.Buffers.Text.Base64Url.EncodeToString(bytes);

        Assert.Throws<CryptographicException>(() => CourseCrypto.Decrypt(altered, key));
    }

    /// <summary>Keys and tokens have the expected lengths, and token hashes are stable SHA-256 hex strings.</summary>
    [Fact]
    public void Keys_tokens_and_hashes_have_the_expected_form()
    {
        Assert.Equal(43, CourseCrypto.NewKey().Length);
        Assert.Equal(22, CourseCrypto.NewToken().Length);
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", CourseCrypto.HashToken("abc"));
    }

    /// <summary>Exporting then importing a course gives back the same course.</summary>
    [Fact]
    public void Shared_course_round_trips()
    {
        var course = Sample();
        var key = CourseCrypto.NewKey();

        var payload = SharedCourseMapper.Export(course, key, editorKey: null);
        var copy = SharedCourseMapper.Import(payload.Document, payload.PrivateBlob, key);

        Assert.Null(payload.EditorBlob);
        Assert.Equal(Comparable(course), Comparable(copy));
    }

    /// <summary>
    /// No text of the course reaches the readable document: every string property of the model (found by reflection,
    /// so a new text field is caught too) is filled with a marker that must not appear in it.
    /// </summary>
    [Fact]
    public void Document_holds_no_text()
    {
        var course = Sample();
        var markers = new List<string>();
        foreach (var target in new object[] { course }.Concat(course.People).Concat(course.Expenses))
        {
            foreach (var property in target.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                         .Where(p => p.PropertyType == typeof(string) && p.CanWrite))
            {
                var marker = $"MARKER{markers.Count}X";
                property.SetValue(target, marker);
                markers.Add(marker);
            }
        }

        var payload = SharedCourseMapper.Export(course, CourseCrypto.NewKey(), CourseCrypto.NewKey());
        var json = payload.Document.ToJsonString();

        Assert.NotEmpty(markers);
        foreach (var marker in markers) Assert.DoesNotContain(marker, json);
    }

    /// <summary>The people's tokens travel in the editor blob, readable with the editor key only.</summary>
    [Fact]
    public void Tokens_are_in_the_editor_blob_only()
    {
        var course = Sample();
        var token = CourseCrypto.NewToken();
        course.Sharing = new CourseSharing { PersonTokens = { [2] = token } };
        string key = CourseCrypto.NewKey(), editorKey = CourseCrypto.NewKey();

        var payload = SharedCourseMapper.Export(course, key, editorKey);

        Assert.DoesNotContain(token, payload.Document.ToJsonString());
        Assert.Equal(token, SharedCourseMapper.ReadTokens(payload.EditorBlob!, editorKey)[2]);
        Assert.Throws<CryptographicException>(() => SharedCourseMapper.ReadTokens(payload.EditorBlob!, key));
    }

    /// <summary>New people and expenses get the next free share numbers; existing numbers do not change.</summary>
    [Fact]
    public void Share_numbers_continue_from_the_highest()
    {
        var course = Sample();
        course.People.RemoveAt(1);
        course.People.Add(new Person { Name = "Dan" });

        SharedCourseMapper.AssignShareIds(course);

        Assert.Equal([1, 3, 4], course.People.Select(p => p.ShareId!.Value));
    }

    // ----- Merge -----

    /// <summary>Makes an independent copy of a course (JSON round trip).</summary>
    /// <param name="course">The course.</param>
    /// <returns>The copy.</returns>
    private static Course Clone(Course course) => JsonSerializer.Deserialize<Course>(JsonSerializer.Serialize(course))!;

    /// <summary>Serializes a course for comparison, without its local-only fields.</summary>
    /// <param name="course">The course.</param>
    /// <returns>Its JSON without sharing state and timestamps.</returns>
    private static string Comparable(Course course)
    {
        var json = JsonSerializer.SerializeToNode(course)!.AsObject();
        foreach (var name in new[] { "Sharing", "CreatedAt", "UpdatedAt" }) json.Remove(name);
        return json.ToJsonString();
    }

    /// <summary>Changes to different fields and entities on both sides are all kept.</summary>
    [Fact]
    public void Merge_keeps_changes_from_both_sides()
    {
        var ancestor = Sample();
        Course local = Clone(ancestor), remote = Clone(ancestor);
        local.Title = "Weissmies by the south ridge";
        ((CarExpense)local.Expenses[0]).Kilometers = 260;
        remote.Notes = "Meet at 6:00";
        remote.People[2].Name = "Carla W.";

        var merged = CourseMerge.Merge(ancestor, local, remote);

        Assert.Equal("Weissmies by the south ridge", merged.Title);
        Assert.Equal("Meet at 6:00", merged.Notes);
        Assert.Equal(260, ((CarExpense)merged.Expenses[0]).Kilometers);
        Assert.Equal("Carla W.", merged.People[2].Name);
    }

    /// <summary>When both sides changed the same unit, the server copy wins.</summary>
    [Fact]
    public void Merge_conflict_keeps_the_server_version()
    {
        var ancestor = Sample();
        Course local = Clone(ancestor), remote = Clone(ancestor);
        local.People[1].Name = "Bob local";
        remote.People[1].Name = "Bob remote";
        local.Title = "Local title";
        remote.Title = "Remote title";

        var merged = CourseMerge.Merge(ancestor, local, remote);

        Assert.Equal("Bob remote", merged.People[1].Name);
        Assert.Equal("Remote title", merged.Title);
    }

    /// <summary>Additions and deletions on either side are applied; an unchanged entity deleted on the other side goes.</summary>
    [Fact]
    public void Merge_applies_additions_and_deletions()
    {
        var ancestor = Sample();
        Course local = Clone(ancestor), remote = Clone(ancestor);
        local.People.Add(new Person { Name = "Local newcomer" });
        local.Expenses.RemoveAt(4); // the parking
        remote.People.RemoveAt(2); // Carla
        remote.People.Add(new Person { Name = "Remote newcomer", ShareId = 4 });

        var merged = CourseMerge.Merge(ancestor, local, remote);

        Assert.Equal(["Anne Leader", "Bob Driver", "Remote newcomer", "Local newcomer"], merged.People.Select(p => p.Name));
        Assert.DoesNotContain(merged.Expenses, e => e is OtherExpense);
    }

    /// <summary>
    /// A person added on this phone with a number another CdC used in the meantime gets a new number, and its token
    /// follows it.
    /// </summary>
    [Fact]
    public void Merge_renumbers_a_clashing_local_person_and_moves_its_token()
    {
        var ancestor = Sample();
        Course local = Clone(ancestor), remote = Clone(ancestor);
        var token = CourseCrypto.NewToken();
        local.Sharing = new CourseSharing { PersonTokens = { [4] = token } };
        local.People.Add(new Person { Name = "Local newcomer", ShareId = 4 });
        remote.People.Add(new Person { Name = "Remote newcomer", ShareId = 4 });

        var merged = CourseMerge.Merge(ancestor, local, remote);

        Assert.Equal(4, merged.People.Single(p => p.Name == "Remote newcomer").ShareId);
        Assert.Equal(5, merged.People.Single(p => p.Name == "Local newcomer").ShareId);
        Assert.Equal(token, merged.Sharing!.PersonTokens[5]);
        Assert.False(merged.Sharing.PersonTokens.ContainsKey(4));
    }

    /// <summary>Choosing a section changes its id, name and parameters together, as one unit.</summary>
    [Fact]
    public void Merge_treats_the_section_as_one_unit()
    {
        var ancestor = Sample();
        Course local = Clone(ancestor), remote = Clone(ancestor);
        local.SectionName = "Yverdon";
        local.Parameters.RatePerKm = 0.6m;
        remote.Parameters.RatePerKm = 0.7m;

        var merged = CourseMerge.Merge(ancestor, local, remote);

        // Both changed the section unit: the server's whole unit wins, not a mix of the two.
        Assert.Equal("Neuchâtel", merged.SectionName);
        Assert.Equal(0.7m, merged.Parameters.RatePerKm);
    }

    /// <summary>The canonical form ignores the local-only properties and round-trips the shared content.</summary>
    [Fact]
    public void Canonical_IgnoresLocalStateAndRoundTrips()
    {
        var course = Sample();
        var before = SharedCourseMapper.Canonical(course);

        course.UpdatedAt = course.UpdatedAt.AddHours(1);
        course.Sharing = new CourseSharing { ServerId = 42, Revision = 7 };
        Assert.Equal(before, SharedCourseMapper.Canonical(course));

        Assert.Equal(before, SharedCourseMapper.Canonical(SharedCourseMapper.FromCanonical(before)));
        course.Title = "Other";
        Assert.NotEqual(before, SharedCourseMapper.Canonical(course));
    }

    /// <summary>A CdC link and a participant link are rebuilt from their https form.</summary>
    [Fact]
    public void ShareLink_RoundTripsHttps()
    {
        var baseUri = new Uri("https://fraiscas.example.workers.dev/");
        var cdc = new ShareLink(9007199254740991, CourseCrypto.NewToken(), CourseCrypto.NewKey(), CourseCrypto.NewKey());
        var reader = cdc with { EditorKey = null };

        Assert.True(ShareLink.TryParse(cdc.ToUri(baseUri), out var parsedCdc));
        Assert.Equal(cdc, parsedCdc);
        Assert.True(ShareLink.TryParse(reader.ToUri(baseUri), out var parsedReader));
        Assert.Equal(reader, parsedReader);
    }

    /// <summary>The custom-scheme form forwarded by the server's page is read too, with a query or a fragment.</summary>
    /// <param name="url">The link.</param>
    [Theory]
    [InlineData("fraiscas://j/123?t=abc_DEF-1&k=key&e=ed")]
    [InlineData("fraiscas://j/123#t=abc_DEF-1&k=key&e=ed")]
    public void ShareLink_ParsesAppScheme(string url)
    {
        Assert.True(ShareLink.TryParse(url, out var link));
        Assert.Equal(new ShareLink(123, "abc_DEF-1", "key", "ed"), link);
    }

    /// <summary>Incomplete or foreign links are refused.</summary>
    /// <param name="url">The link.</param>
    [Theory]
    [InlineData(null)]
    [InlineData("not a link")]
    [InlineData("https://example.com/j/12#k=key")]               // no token
    [InlineData("https://example.com/j/12#t=tok")]               // no key
    [InlineData("https://example.com/x/12#t=tok&k=key")]         // other path
    [InlineData("https://example.com/j/abc#t=tok&k=key")]        // id not a number
    [InlineData("https://example.com/j/12345678901234567#t=tok&k=key")] // id over 53 bits
    [InlineData("http://example.com/j/12#t=tok&k=key")]          // not https
    [InlineData("fraiscas://other/12?t=tok&k=key")]
    [InlineData("https://example.com/j/12#t=to%20k&k=key")]      // not base64url
    public void ShareLink_RefusesInvalidLinks(string? url)
    {
        Assert.False(ShareLink.TryParse(url, out var link));
        Assert.Null(link);
    }

    // ----- Shared expenses -----

    /// <summary>Adds a shared expense paid by Bob for everyone, as if the server had already stored it.</summary>
    /// <param name="course">The course built by <see cref="Sample"/>.</param>
    /// <param name="shareId">The number the server gave the expense, or null for one not sent yet.</param>
    /// <returns>The shared expense.</returns>
    private static SharedExpense AddMeal(Course course, int? shareId = 1)
    {
        var meal = new SharedExpense
        {
            ShareId = shareId, Label = "Repas à la cabane", Amount = 84m, PayerId = course.People[1].Id,
            ForIds = course.People.Select(p => p.Id).ToList(), AuthorId = course.People[1].Id, Date = new DateTime(2027, 7, 3),
        };
        course.SharedExpenses.Add(meal);
        return meal;
    }

    /// <summary>
    /// The shared expenses stay out of the course document: the server stores each one apart, with its label encrypted
    /// and its number and author given by the server.
    /// </summary>
    [Fact]
    public void Shared_expense_round_trips_apart_from_the_course()
    {
        var course = Sample();
        var meal = AddMeal(course, shareId: 7);
        var key = CourseCrypto.NewKey();

        var payload = SharedCourseMapper.Export(course, key, editorKey: null);
        var (doc, blob) = SharedCourseMapper.ExportShared(meal, key);
        // Bob is person 2; the document claims another author, which must be ignored.
        doc["AuthorId"] = course.People[0].Id.ToString();
        var copy = SharedCourseMapper.Import(payload.Document, payload.PrivateBlob, key,
            [new SharedExpensePayload(7, 2, doc, blob)]);

        Assert.False(payload.Document.ContainsKey("SharedExpenses"));
        Assert.DoesNotContain("Repas", doc.ToJsonString());
        Assert.False(doc.ContainsKey("ShareId"));
        var back = Assert.Single(copy.SharedExpenses);
        Assert.Equal(7, back.ShareId);
        Assert.Equal(course.People[1].Id, back.AuthorId);
        Assert.Equal(JsonSerializer.Serialize(meal), JsonSerializer.Serialize(back));
    }

    /// <summary>A shared expense whose blob cannot be decrypted is skipped; the course and the other rows still load.</summary>
    [Fact]
    public void Unreadable_shared_expense_is_skipped()
    {
        var course = Sample();
        var meal = AddMeal(course);
        var key = CourseCrypto.NewKey();
        var payload = SharedCourseMapper.Export(course, key, editorKey: null);
        var (doc, blob) = SharedCourseMapper.ExportShared(meal, key);
        var (badDoc, badBlob) = SharedCourseMapper.ExportShared(meal, CourseCrypto.NewKey());

        var copy = SharedCourseMapper.Import(payload.Document, payload.PrivateBlob, key,
            [new SharedExpensePayload(1, null, badDoc, badBlob), new SharedExpensePayload(2, null, doc, blob)]);

        Assert.Equal(2, Assert.Single(copy.SharedExpenses).ShareId);
        Assert.Null(copy.SharedExpenses[0].AuthorId);
    }

    /// <summary>The canonical form of the course ignores the shared expenses, which are compared one by one.</summary>
    [Fact]
    public void Canonical_ignores_shared_expenses()
    {
        var course = Sample();
        var before = SharedCourseMapper.Canonical(course);
        var meal = AddMeal(course);

        Assert.Equal(before, SharedCourseMapper.Canonical(course));
        var synced = SharedCourseMapper.FromSharedCanonical(SharedCourseMapper.SharedCanonical(course.SharedExpenses));
        Assert.Equal(JsonSerializer.Serialize(meal), JsonSerializer.Serialize(Assert.Single(synced)));
        Assert.Empty(SharedCourseMapper.FromSharedCanonical(null));
    }

    /// <summary>A participant's new shared expense and a CdC's change to another one are both kept by the merge.</summary>
    [Fact]
    public void Merge_keeps_shared_expenses_from_both_sides()
    {
        var ancestor = Sample();
        AddMeal(ancestor);
        Course local = Clone(ancestor), remote = Clone(ancestor);
        AddMeal(local, shareId: null).Label = "Cafés";
        remote.SharedExpenses[0].Amount = 90m;

        var merged = CourseMerge.Merge(ancestor, local, remote);
        var shared = CourseMerge.MergeShared(ancestor.SharedExpenses, local.SharedExpenses, remote.SharedExpenses);

        foreach (var list in new[] { merged.SharedExpenses, shared })
        {
            Assert.Equal([90m, 84m], list.Select(e => e.Amount));
            Assert.Equal("Cafés", list[1].Label);
            Assert.Null(list[1].ShareId);
        }
    }

    /// <summary>
    /// Pending changes: a new expense is added, a changed one updated, a deleted one removed; once accepted, nothing is
    /// pending any more.
    /// </summary>
    [Fact]
    public void Pending_shared_changes_are_found_and_accepted()
    {
        var course = Sample();
        var kept = AddMeal(course, 1);
        var changed = AddMeal(course, 2);
        var gone = AddMeal(course, 3);
        var synced = course.SharedExpenses.Select(SharedExpenseSync.Clone).ToList();
        changed.Amount = 60m;
        course.SharedExpenses.Remove(gone);
        var added = AddMeal(course, shareId: null);

        var pending = SharedExpenseSync.Pending(course, synced);

        Assert.Equal([(SharedExpenseChangeKind.Add, added.Id), (SharedExpenseChangeKind.Update, changed.Id), (SharedExpenseChangeKind.Delete, gone.Id)],
            pending.Select(c => (c.Kind, c.Expense.Id)));
        added.ShareId = 4; // given by the server
        foreach (var change in pending) SharedExpenseSync.Accept(synced, change);
        Assert.Empty(SharedExpenseSync.Pending(course, synced));
        Assert.Equal([kept.Id, changed.Id, added.Id], synced.Select(e => e.Id));
        changed.Amount = 61m;
        Assert.Equal(60m, synced[1].Amount); // the synchronised copy does not follow later edits
    }

    /// <summary>
    /// A participant may add shared expenses and change their own only; a CdC may change all of them; a revoked link
    /// may change none.
    /// </summary>
    [Fact]
    public void Shared_expense_rights_follow_the_role_and_the_author()
    {
        var course = Sample();
        var bobs = AddMeal(course);
        var annes = AddMeal(course, 2);
        annes.AuthorId = course.People[0].Id;

        Assert.True(SharedExpenseSync.CanChange(course, annes)); // a course of this phone only

        course.Sharing = new CourseSharing { Role = ShareRole.Reader, PersonShareId = 2 }; // Bob
        Assert.True(SharedExpenseSync.CanAdd(course));
        Assert.Equal(course.People[1], SharedExpenseSync.Me(course));
        Assert.True(SharedExpenseSync.CanChange(course, bobs));
        Assert.False(SharedExpenseSync.CanChange(course, annes));
        Assert.True(SharedExpenseSync.CanChange(course, new SharedExpense()));
        // Anne's expense changed on Bob's phone is not sent: the next merge brings the server version back.
        var synced = course.SharedExpenses.Select(SharedExpenseSync.Clone).ToList();
        annes.Amount = 1m;
        Assert.Empty(SharedExpenseSync.Pending(course, synced));

        course.Sharing.Role = ShareRole.Editor;
        Assert.True(SharedExpenseSync.CanChange(course, annes));

        course.Sharing.Detached = true;
        Assert.False(SharedExpenseSync.CanAdd(course));
        Assert.False(SharedExpenseSync.CanChange(course, bobs));
    }
}
