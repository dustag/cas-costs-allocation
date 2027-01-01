using System.Security.Cryptography;
using System.Text.Json;
using FraisCAS.Core.Models;
using FraisCAS.Core.Sharing;
using FraisCAS.ViewModels;
using static FraisCAS.Localization.LocalizationManager;

namespace FraisCAS.Services;

/// <summary>A page showing a shared course, which the synchronisation reads and updates.</summary>
public interface ISyncHost
{
    /// <summary>Gets the course as currently edited on the page.</summary>
    Course Course { get; }

    /// <summary>Writes the pending changes of the page to the course and to its file.</summary>
    /// <returns>A task that completes when the course is saved.</returns>
    Task FlushAsync();

    /// <summary>Shows another version of the course (changes received from the server).</summary>
    /// <param name="course">The new version; it replaces <see cref="Course"/>.</param>
    void Reload(Course course);
}

/// <summary>Synchronisation state of a shared course on this phone.</summary>
public enum SyncState
{
    /// <summary>Not synchronised since the app started.</summary>
    Unknown,

    /// <summary>The last exchange with the server succeeded.</summary>
    Synced,

    /// <summary>The server could not be reached; changes are sent on the next attempt.</summary>
    Offline,
}

/// <summary>
/// Shares courses through the online-mode server and keeps the shared copies in step: puts a course online, gives each
/// person their link, sends the CdC's changes and fetches the others'.
/// </summary>
/// <remarks>
/// Every operation runs on the main thread, one at a time (<see cref="_lock"/>): the course of the open page is the
/// object the page edits, so reading it, merging and saving never race with the bindings. Changes are detected by
/// comparing the course with the copy of the last synchronisation (<see cref="CourseSharing.BaseJson"/>), which is also
/// the common ancestor of the three-way merge when another CdC changed the course in the meantime. Shared expenses are
/// compared one by one with their own copy (<see cref="CourseSharing.SharedBaseJson"/>) and sent one by one, since every
/// member may send theirs while only the CdC send the rest of the course.
/// </remarks>
/// <param name="online">The online mode switch: nothing is exchanged while it is off.</param>
/// <param name="api">The server client.</param>
/// <param name="courses">The course store.</param>
public sealed class SyncService(OnlineService online, OnlineApi api, CourseStore courses)
{
    /// <summary>Delay between two fetches while a shared course is on screen.</summary>
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(20);

    /// <summary>Delay between a change and its sending, so that typing a name sends one change instead of one per key.</summary>
    private static readonly TimeSpan PushDelay = TimeSpan.FromSeconds(2);

    /// <summary>Lets one synchronisation run at a time.</summary>
    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <summary>State of each course synchronised since the app started.</summary>
    private readonly Dictionary<Guid, SyncState> _states = [];

    /// <summary>The page showing a shared course, if any.</summary>
    private ISyncHost? _host;

    /// <summary>Stops the periodic fetch of <see cref="_host"/>.</summary>
    private CancellationTokenSource? _poll;

    /// <summary>Cancels the pending delayed sending when a newer change arrives.</summary>
    private CancellationTokenSource? _pendingPush;

    /// <summary>Raised on the main thread when the synchronisation state or the sharing of a course changed.</summary>
    public event EventHandler<Guid>? StateChanged;

    /// <summary>Gets the synchronisation state of a course.</summary>
    /// <param name="id">The course identifier.</param>
    /// <returns>The state of the last exchange, or <see cref="SyncState.Unknown"/>.</returns>
    public SyncState GetState(Guid id) => _states.GetValueOrDefault(id);

    /// <summary>
    /// Gets whether this phone may change a course: a course of this phone only, or a shared course reached with a CdC
    /// link that is still valid.
    /// </summary>
    /// <param name="course">The course.</param>
    /// <returns>true if the course can be edited.</returns>
    /// <remarks>
    /// A person made CdC after receiving a participant link is an editor for the server, but lacks the key of the
    /// editor blob, so their phone could not send the people's tokens back: they need a new code from a CdC.
    /// </remarks>
    public static bool CanEdit(Course course) =>
        course.Sharing is not { } s || (s.CanEdit && s.EditorKey is not null);

    /// <summary>Gets whether a shared course has changes that the server does not have yet.</summary>
    /// <param name="course">The course.</param>
    /// <returns>true if the course must be sent.</returns>
    public static bool HasUnsentChanges(Course course) =>
        course.Sharing is { } s && CanEdit(course) &&
        (s.Dirty || s.BaseJson != SharedCourseMapper.Canonical(course));

    /// <summary>Gets whether a shared course has shared expenses added, changed or deleted here that the server does not have yet.</summary>
    /// <param name="course">The course.</param>
    /// <returns>true if some shared expenses must be sent.</returns>
    public static bool HasUnsentShared(Course course) =>
        course.Sharing is { Detached: false } s &&
        SharedExpenseSync.Pending(course, SharedCourseMapper.FromSharedCanonical(s.SharedBaseJson)).Count > 0;

    /// <summary>Gets whether a shared course has anything to send: changes of the course or shared expenses.</summary>
    /// <param name="course">The course.</param>
    /// <returns>true if something must be sent.</returns>
    private static bool HasAnythingUnsent(Course course) => HasUnsentChanges(course) || HasUnsentShared(course);

    // ----- Open page -----

    /// <summary>Starts synchronising the course of a page: now, then every 20 s until <see cref="Detach"/>.</summary>
    /// <param name="host">The page.</param>
    public void Attach(ISyncHost host)
    {
        Detach(_host);
        _host = host;
        var poll = _poll = new CancellationTokenSource();
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            try
            {
                while (!poll.IsCancellationRequested)
                {
                    await RefreshAsync();
                    await Task.Delay(PollInterval, poll.Token);
                }
            }
            catch (OperationCanceledException)
            {
                // The page was left.
            }
            catch (Exception ex)
            {
                MauiProgram.LogCrash(ex); // fire-and-forget loop: must not close the app
            }
        });
    }

    /// <summary>Stops synchronising the course of a page; a change not sent yet stays pending.</summary>
    /// <param name="host">The page, or null.</param>
    public void Detach(ISyncHost? host)
    {
        if (host is null || _host != host) return;
        _poll?.Cancel();
        _poll = null;
        _host = null;
    }

    /// <summary>Fetches the changes of the course on screen and sends its own (pull-to-refresh and periodic fetch).</summary>
    /// <returns>A task that completes when the exchange is over, successful or not.</returns>
    public async Task RefreshAsync()
    {
        var host = _host;
        if (host?.Course is not { Sharing.Detached: false } course || !online.IsEnabled) return;
        await RunAsync(course.Id, async () =>
        {
            await host.FlushAsync();
            if (host.Course.Sharing is { Detached: false }) await PullCoreAsync(host.Course);
            return true;
        });
    }

    /// <summary>Sends the changes of a course shortly after the last one (debounced).</summary>
    /// <param name="course">The course that was saved.</param>
    public async void SchedulePush(Course course)
    {
        if (!HasAnythingUnsent(course) || !online.IsEnabled) return;
        _pendingPush?.Cancel();
        var cts = _pendingPush = new CancellationTokenSource();
        try
        {
            await Task.Delay(PushDelay, cts.Token);
            await RunAsync(course.Id, async () =>
            {
                // The page may have reloaded another version of the course in the meantime.
                var current = _host?.Course.Id == course.Id ? _host.Course : course;
                await PushCoreAsync(current);
                return true;
            });
        }
        catch (OperationCanceledException)
        {
            // A newer change rescheduled the sending.
        }
        catch (Exception ex)
        {
            MauiProgram.LogCrash(ex); // async void: must not close the app
        }
    }

    /// <summary>Sends the pending changes of every shared course, e.g. when the course list appears again.</summary>
    /// <returns>A task that completes when every course was tried.</returns>
    public async Task PushPendingAsync()
    {
        if (!online.IsEnabled) return;
        foreach (var course in await courses.GetAllAsync())
        {
            if (!HasAnythingUnsent(course) || course.Id == _host?.Course.Id) continue;
            // Stops at the first outage: the others would fail the same way.
            if (!await RunAsync(course.Id, async () => { await PushCoreAsync(course); return true; })) return;
        }
    }

    // ----- Sharing -----

    /// <summary>
    /// Gives the link of a person of a course, putting the course online first if needed (CdC only). A person who has
    /// no link yet gets one, which the server must know before it is shown.
    /// </summary>
    /// <param name="course">The course, as edited on the page.</param>
    /// <param name="personId">The person's identifier.</param>
    /// <returns>The link, or null if the person is no longer in the course.</returns>
    /// <exception cref="OnlineException">The server could not be reached or refused the operation.</exception>
    public async Task<ShareLink?> GetLinkAsync(Course course, Guid personId)
    {
        await _lock.WaitAsync();
        try
        {
            course = await FlushedAsync(course);
            if (course.Sharing is null) course = await CreateCoreAsync(course);
            var s = course.Sharing!;
            if (!CanEdit(course)) return null;

            var person = course.People.FirstOrDefault(p => p.Id == personId);
            if (person?.ShareId is { } known && s.PersonTokens.TryGetValue(known, out var existing))
                return new ShareLink(s.ServerId, existing, s.Key, person.IsLeader ? s.EditorKey : null);

            // A person added since the course went online: the server must have the person before their token.
            course = await PushCoreAsync(course);
            person = course.People.FirstOrDefault(p => p.Id == personId);
            if (person?.ShareId is not { } shareId) return null;
            var token = await RegisterTokenAsync(course, shareId);
            return new ShareLink(s.ServerId, token, s.Key, person.IsLeader ? s.EditorKey : null);
        }
        catch (OnlineException ex)
        {
            await OnFailureAsync(course, ex);
            throw;
        }
        finally
        {
            _lock.Release();
            StateChanged?.Invoke(this, course.Id);
        }
    }

    /// <summary>Replaces the link of a person: their previous QR code stops working.</summary>
    /// <param name="course">The course, as edited on the page.</param>
    /// <param name="personId">The person's identifier.</param>
    /// <returns>The new link, or null if the person is no longer in the course.</returns>
    /// <exception cref="OnlineException">The server could not be reached or refused the operation.</exception>
    public async Task<ShareLink?> RenewLinkAsync(Course course, Guid personId)
    {
        await _lock.WaitAsync();
        try
        {
            course = await FlushedAsync(course);
            if (course.Sharing is not { } s || !CanEdit(course)) return null;
            if (course.People.FirstOrDefault(p => p.Id == personId) is not { ShareId: { } shareId } person) return null;
            var token = await RegisterTokenAsync(course, shareId);
            return new ShareLink(s.ServerId, token, s.Key, person.IsLeader ? s.EditorKey : null);
        }
        catch (OnlineException ex)
        {
            await OnFailureAsync(course, ex);
            throw;
        }
        finally
        {
            _lock.Release();
            StateChanged?.Invoke(this, course.Id);
        }
    }

    /// <summary>
    /// Adds the course of a link to this phone: fetches it, decrypts it and saves it with the access the link gives.
    /// A course that this phone put online itself is kept as it is.
    /// </summary>
    /// <param name="link">The link.</param>
    /// <returns>The identifier of the local course.</returns>
    /// <exception cref="OnlineException">The server could not be reached, the link is no longer valid or cannot be read.</exception>
    public async Task<Guid> JoinAsync(ShareLink link)
    {
        await _lock.WaitAsync();
        try
        {
            var remote = await api.GetAsync(link.ServerId, link.Token, null)
                         ?? throw new OnlineException(OnlineFailure.Error, "No course in the response.");
            var course = Decrypt(remote, link.Key);

            var existing = await courses.GetAsync(course.Id);
            if (existing?.Sharing is { Role: ShareRole.Owner, Detached: false } mine && mine.ServerId == link.ServerId)
                return existing.Id;

            var sharing = new CourseSharing
            {
                ServerId = link.ServerId,
                Revision = remote.Revision,
                Role = remote.Role,
                Token = link.Token,
                PersonShareId = remote.PersonId,
                Key = link.Key,
                EditorKey = link.EditorKey,
                BaseJson = SharedCourseMapper.Canonical(course),
                SharedBaseJson = SharedCourseMapper.SharedCanonical(course.SharedExpenses),
                SharedRevision = remote.SharedRevision,
                LastSync = DateTime.Now,
            };
            ReadTokens(sharing, remote.EditorBlob);
            course.Sharing = sharing;
            course.CreatedAt = existing?.CreatedAt ?? DateTime.Now;
            await courses.SaveAsync(course);
            _states[course.Id] = SyncState.Synced;
            return course.Id;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// Deletes from the server a course this phone put online, when the course is deleted from this phone. Best effort:
    /// a course that cannot be deleted now disappears after 90 days without changes.
    /// </summary>
    /// <param name="course">The deleted course.</param>
    /// <returns>A task that completes when the server answered or could not be reached.</returns>
    public async Task ForgetAsync(Course course)
    {
        if (course.Sharing is not { Role: ShareRole.Owner, Detached: false } s || !online.IsEnabled) return;
        try
        {
            await api.DeleteAsync(s.ServerId, s.Token);
        }
        catch (OnlineException ex)
        {
            MauiProgram.LogCrash(ex);
        }
    }

    // ----- Core operations (called with the lock held) -----

    /// <summary>Runs a synchronisation with the lock held and records its outcome.</summary>
    /// <param name="id">The course identifier.</param>
    /// <param name="operation">The operation.</param>
    /// <returns>false if the server could not be reached.</returns>
    private async Task<bool> RunAsync(Guid id, Func<Task<bool>> operation)
    {
        await _lock.WaitAsync();
        try
        {
            return await operation();
        }
        catch (OnlineException ex)
        {
            var course = _host?.Course.Id == id ? _host.Course : await courses.GetAsync(id);
            if (course is not null) await OnFailureAsync(course, ex);
            return ex.Failure != OnlineFailure.Offline;
        }
        finally
        {
            _lock.Release();
            StateChanged?.Invoke(this, id);
        }
    }

    /// <summary>Saves the pending changes of the page when it shows this course.</summary>
    /// <param name="course">The course.</param>
    /// <returns>The current version of the course.</returns>
    private async Task<Course> FlushedAsync(Course course)
    {
        if (_host?.Course.Id != course.Id) return course;
        await _host.FlushAsync();
        return _host.Course;
    }

    /// <summary>Puts a course online: new keys, a token for this phone and one per person.</summary>
    /// <param name="course">The course, not shared yet.</param>
    /// <returns>The course, now shared.</returns>
    /// <exception cref="OnlineException">The server could not be reached or refused the course.</exception>
    private async Task<Course> CreateCoreAsync(Course course)
    {
        SharedCourseMapper.AssignShareIds(course);
        var sharing = new CourseSharing
        {
            Role = ShareRole.Owner,
            Token = CourseCrypto.NewToken(),
            Key = CourseCrypto.NewKey(),
            EditorKey = CourseCrypto.NewKey(),
        };
        foreach (var p in course.People) sharing.PersonTokens[p.ShareId!.Value] = CourseCrypto.NewToken();

        // Export reads the tokens from the course; they only stay if the server accepted the course.
        course.Sharing = sharing;
        // Taken with the payload, before the request: later changes must count as unsent (see PushCoreAsync).
        var sent = SharedCourseMapper.Canonical(course);
        try
        {
            var payload = SharedCourseMapper.Export(course, sharing.Key, sharing.EditorKey);
            (sharing.ServerId, sharing.Revision) = await api.CreateAsync(payload, sharing.Token, sharing.PersonTokens);
        }
        catch
        {
            course.Sharing = null;
            throw;
        }
        sharing.BaseJson = sent;
        sharing.LastSync = DateTime.Now;
        await courses.SaveAsync(course);
        _states[course.Id] = SyncState.Synced;
        try
        {
            // The shared expenses entered before the course went online are sent right away.
            course = await PushSharedCoreAsync(course);
        }
        catch (OnlineException ex) when (ex.Failure == OnlineFailure.Offline)
        {
            // Sent with the next synchronisation.
        }
        return course;
    }

    /// <summary>
    /// Gives a person a new token: the server stores it (revoking the previous one), then the editor blob that holds it
    /// is sent, so that the other CdC can show the same code.
    /// </summary>
    /// <param name="course">The shared course.</param>
    /// <param name="shareId">The person's share number, known by the server.</param>
    /// <returns>The new token.</returns>
    /// <exception cref="OnlineException">The server could not store the token.</exception>
    private async Task<string> RegisterTokenAsync(Course course, int shareId)
    {
        var s = course.Sharing!;
        var token = CourseCrypto.NewToken();
        await api.PutTokensAsync(s.ServerId, s.Token, new Dictionary<int, string> { [shareId] = token });
        s.PersonTokens[shareId] = token;
        s.Dirty = true;
        await courses.SaveAsync(course);
        try
        {
            await PushCoreAsync(course);
        }
        catch (OnlineException ex) when (ex.Failure == OnlineFailure.Offline)
        {
            // The token works already; the editor blob is sent with the next change (Dirty).
        }
        return token;
    }

    /// <summary>Fetches the server copy of a course and merges it with the local one; sends local changes left over.</summary>
    /// <param name="local">The course.</param>
    /// <returns>The current version of the course.</returns>
    /// <exception cref="OnlineException">The server could not be reached or the access was revoked.</exception>
    private async Task<Course> PullCoreAsync(Course local)
    {
        var s = local.Sharing!;
        var remote = await api.GetAsync(s.ServerId, s.Token, s.Revision, s.SharedRevision);
        if (remote is not null) local = await ApplyRemoteAsync(local, remote);
        else s.LastSync = DateTime.Now;
        _states[local.Id] = SyncState.Synced;
        if (HasAnythingUnsent(local)) local = await PushCoreAsync(local);
        return local;
    }

    /// <summary>Sends the changes of a course (CdC only), then the shared expenses changed on this phone (any member).</summary>
    /// <param name="local">The course.</param>
    /// <returns>The current version of the course.</returns>
    /// <exception cref="OnlineException">The server could not be reached, refused the change, or kept conflicting.</exception>
    private async Task<Course> PushCoreAsync(Course local)
    {
        if (!online.IsEnabled) return local;
        local = await PushCourseCoreAsync(local);
        return await PushSharedCoreAsync(local);
    }

    /// <summary>
    /// Sends the changes of a course, without its shared expenses. When another CdC changed it in the meantime, merges
    /// both changes and tries again.
    /// </summary>
    /// <param name="local">The course.</param>
    /// <returns>The current version of the course.</returns>
    /// <exception cref="OnlineException">The server could not be reached, refused the change, or kept conflicting.</exception>
    private async Task<Course> PushCourseCoreAsync(Course local)
    {
        if (!HasUnsentChanges(local)) return local;
        // A few attempts: each conflict brings the latest server copy, so a second conflict needs a third change
        // within the same second.
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var s = local.Sharing!;
            SharedCourseMapper.AssignShareIds(local);
            // The tokens of removed people are dropped: the server deletes them with the people.
            foreach (var gone in s.PersonTokens.Keys.Except(local.People.Select(p => p.ShareId ?? 0)).ToList())
                s.PersonTokens.Remove(gone);

            // Taken together with the payload: the user may keep typing while the request is on its way, and those
            // changes must still count as unsent afterwards.
            var sent = SharedCourseMapper.Canonical(local);
            var payload = SharedCourseMapper.Export(local, s.Key, s.EditorKey);
            var (revision, conflict) = await api.PutAsync(s.ServerId, s.Token, s.Revision, payload);
            if (revision is { } rev)
            {
                s.Revision = rev;
                s.BaseJson = sent;
                s.Dirty = false;
                s.LastSync = DateTime.Now;
                await courses.SaveAsync(local);
                _states[local.Id] = SyncState.Synced;
                return local;
            }
            local = await ApplyRemoteAsync(local, conflict!);
            if (!HasUnsentChanges(local)) return local;
        }
        throw new OnlineException(OnlineFailure.Error, "The course kept changing on the server.");
    }

    /// <summary>
    /// Sends the shared expenses added, changed or deleted on this phone, one by one. Each change the server accepts is
    /// recorded at once in the copy of the last synchronisation, so that an outage halfway sends only the rest later.
    /// </summary>
    /// <param name="local">The course.</param>
    /// <returns>The current version of the course.</returns>
    /// <exception cref="OnlineException">The server could not be reached, or the access was revoked.</exception>
    /// <remarks>
    /// The revision of the shared expenses is not advanced here: the next fetch then brings the changes other members
    /// made in the meantime, and the merge finds this phone's own changes already in the copy of the server.
    /// </remarks>
    private async Task<Course> PushSharedCoreAsync(Course local)
    {
        if (local.Sharing is not { Detached: false } s) return local;
        var synced = SharedCourseMapper.FromSharedCanonical(s.SharedBaseJson);
        var reload = false;
        foreach (var change in SharedExpenseSync.Pending(local, synced))
        {
            var e = change.Expense;
            var result = SharedWriteResult.Done;
            switch (change.Kind)
            {
                case SharedExpenseChangeKind.Add:
                    var (addDoc, addBlob) = SharedCourseMapper.ExportShared(e, s.Key);
                    e.ShareId = await api.AddSharedAsync(s.ServerId, s.Token, addDoc, addBlob);
                    // The server records the caller as author: the owner (no person) or this phone's person.
                    e.AuthorId = SharedExpenseSync.Me(local)?.Id;
                    break;
                case SharedExpenseChangeKind.Update:
                    var (doc, blob) = SharedCourseMapper.ExportShared(e, s.Key);
                    result = await api.PutSharedAsync(s.ServerId, s.Token, e.ShareId!.Value, doc, blob);
                    break;
                default:
                    result = await api.DeleteSharedAsync(s.ServerId, s.Token, e.ShareId!.Value);
                    break;
            }

            if (result == SharedWriteResult.Done || (result == SharedWriteResult.Gone && change.Kind == SharedExpenseChangeKind.Delete))
            {
                SharedExpenseSync.Accept(synced, change);
            }
            else
            {
                // Deleted by a CdC in the meantime, or not this phone's to change: the server version wins.
                var index = local.SharedExpenses.FindIndex(x => x.Id == e.Id);
                var serverVersion = result == SharedWriteResult.Gone ? null : synced.FirstOrDefault(x => x.Id == e.Id);
                if (result == SharedWriteResult.Gone) synced.RemoveAll(x => x.Id == e.Id);
                if (index >= 0) local.SharedExpenses.RemoveAt(index);
                if (serverVersion is not null)
                    local.SharedExpenses.Insert(index >= 0 ? index : local.SharedExpenses.Count, SharedExpenseSync.Clone(serverVersion));
                reload = true;
            }
            s.SharedBaseJson = SharedCourseMapper.SharedCanonical(synced);
            s.LastSync = DateTime.Now;
            await courses.SaveAsync(local);
        }
        if (reload && _host?.Course.Id == local.Id) _host.Reload(local);
        return local;
    }

    /// <summary>
    /// Takes a server copy into the local course: merged with the local changes for a CdC, as is for a reader. Updates
    /// the access, the tokens and the common ancestor, saves, and shows the result on the page.
    /// </summary>
    /// <param name="local">The course on this phone.</param>
    /// <param name="remote">The server copy.</param>
    /// <returns>The current version of the course.</returns>
    /// <exception cref="OnlineException">The server copy cannot be decrypted.</exception>
    private async Task<Course> ApplyRemoteAsync(Course local, RemoteCourse remote)
    {
        var s = local.Sharing!;
        var remoteCourse = Decrypt(remote, s.Key);
        var syncedShared = SharedCourseMapper.FromSharedCanonical(s.SharedBaseJson);

        Course result;
        if (CanEdit(local))
        {
            var ancestor = s.BaseJson is { } b ? SharedCourseMapper.FromCanonical(b) : remoteCourse;
            ancestor.SharedExpenses = syncedShared;
            result = CourseMerge.Merge(ancestor, local, remoteCourse); // keeps local.Sharing
        }
        else
        {
            // A participant only changes shared expenses: the rest of the course comes from the server as is.
            result = remoteCourse;
            result.SharedExpenses = CourseMerge.MergeShared(syncedShared, local.SharedExpenses, remoteCourse.SharedExpenses);
            result.Sharing = s;
            result.CreatedAt = local.CreatedAt;
        }

        s.Revision = remote.Revision;
        // The owner token gives the owner role; a person's role follows their CdC flag on the server.
        if (s.Role != ShareRole.Owner) s.Role = remote.Role;
        s.PersonShareId = remote.PersonId ?? s.PersonShareId;
        ReadTokens(s, remote.EditorBlob);
        s.BaseJson = SharedCourseMapper.Canonical(remoteCourse);
        s.SharedBaseJson = SharedCourseMapper.SharedCanonical(remoteCourse.SharedExpenses);
        s.SharedRevision = remote.SharedRevision;
        s.LastSync = DateTime.Now;

        var changed = SharedCourseMapper.Canonical(result) != SharedCourseMapper.Canonical(local)
                      || SharedCourseMapper.SharedCanonical(result.SharedExpenses) != SharedCourseMapper.SharedCanonical(local.SharedExpenses);
        if (!changed) result = local; // same content: the page keeps its objects (no reload while typing)
        await courses.SaveAsync(result);
        if (changed && _host?.Course.Id == result.Id) _host.Reload(result);
        return result;
    }

    /// <summary>Records a failure: offline state, or the end of the sharing when the access was revoked.</summary>
    /// <param name="course">The course.</param>
    /// <param name="ex">The failure.</param>
    /// <returns>A task that completes when the course was updated and the user informed.</returns>
    private async Task OnFailureAsync(Course course, OnlineException ex)
    {
        MauiProgram.LogCrash(ex);
        _states[course.Id] = SyncState.Offline;
        if (ex.Failure != OnlineFailure.Revoked || course.Sharing is not { Detached: false } s) return;

        string message;
        if (s.Role == ShareRole.Owner)
        {
            // The server no longer has the course (90 days without changes): it becomes a course of this phone only.
            SharedCourseMapper.Unshare(course);
            message = T("Sync_GoneOwner");
        }
        else
        {
            // Removed from the course or link renewed: the last version stays readable on this phone.
            s.Detached = true;
            message = T("Sync_Revoked");
        }
        _states.Remove(course.Id);
        await courses.SaveAsync(course);
        if (_host?.Course.Id == course.Id) _host.Reload(course);
        await Dialogs.AlertAsync(course.Title, message);
    }

    /// <summary>Decrypts a server copy.</summary>
    /// <param name="remote">The server copy.</param>
    /// <param name="key">The key of the private blob.</param>
    /// <returns>The course, without sharing state.</returns>
    /// <exception cref="OnlineException">The key does not match or the content is damaged.</exception>
    private static Course Decrypt(RemoteCourse remote, string key)
    {
        try
        {
            return SharedCourseMapper.Import(remote.Document, remote.PrivateBlob, key, remote.Shared);
        }
        catch (Exception ex) when (ex is not OnlineException)
        {
            // Wrong key, tampered blob, or a document this version cannot read (CryptographicException, JsonException…).
            throw new OnlineException(OnlineFailure.Error, "The shared course cannot be decrypted.", ex);
        }
    }

    /// <summary>Reads the people's tokens of the editor blob, which a CdC link can decrypt; the server's tokens win.</summary>
    /// <param name="sharing">The sharing state to update.</param>
    /// <param name="editorBlob">The editor blob, or null for a reader.</param>
    private static void ReadTokens(CourseSharing sharing, string? editorBlob)
    {
        if (editorBlob is null || sharing.EditorKey is null) return;
        try
        {
            foreach (var (id, token) in SharedCourseMapper.ReadTokens(editorBlob, sharing.EditorKey))
                sharing.PersonTokens[id] = token;
        }
        catch (Exception ex) when (ex is CryptographicException or JsonException or FormatException)
        {
            MauiProgram.LogCrash(ex); // unreadable tokens: the codes are shown again once a CdC sends them
        }
    }
}
