using TravelCompanion.Mobile.Services;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed class BuilderTripDeletionFlowTests : IAsyncLifetime
{
    private readonly AuthSessionService _sessions = new();
    private readonly AuthSessionDto _editor = new(Guid.NewGuid(), "editor@example.test", "Editor", false,
        "test-token", Guid.NewGuid(), AccessMode: SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder,
        Capabilities: new(true, false, true, false, false));
    private Guid TripId => _editor.TripId!.Value;
    private BuilderTripDeletionFlow Flow(Func<bool>? canManage = null) => new(_sessions, TripId, canManage ?? (() => true));

    public Task InitializeAsync() => _sessions.SaveAsync(_editor);
    public Task DisposeAsync()
    {
        SecureStorage.Default.BeforeGet = null;
        _sessions.Clear();
        return Task.CompletedTask;
    }

    private void Deny(string denial)
    {
        var version = _sessions.ContextVersion;
        Assert.True(_sessions.CanEditItinerary);
        if (denial == "expired") _sessions.ExpireIfCurrent(version);
        else _sessions.ApplySyncState(new(_editor.Capabilities! with { CanEditItinerary = denial == "read-only" },
            DateTimeOffset.UtcNow.AddDays(1), TripId, null, null, 1, 2, 1, 1, 1,
            AccessMode: denial == "read-only" ? SessionAccessMode.BuilderReadOnly : _editor.AccessMode));
        Assert.Equal(version, _sessions.ContextVersion);
        Assert.Equal(_editor.UserId, _sessions.CurrentUserId);
        Assert.Equal(TripId, _sessions.CurrentTripId);
        Assert.False(_sessions.CanEditItinerary);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("capability")]
    [InlineData("read-only")]
    public async Task Losing_edit_access_during_confirmation_prevents_deletion_even_in_the_same_session(string denial)
    {
        var deletions = 0;
        var result = await Flow().ExecuteAsync(
            (_, _) => Task.FromResult<BuilderTripSetupDto?>(Setup(TripId, 2)),
            _ => { Deny(denial); return Task.FromResult(true); },
            (_, _, _) => { deletions++; return Task.CompletedTask; }, default);
        Assert.Equal(0, deletions);
        Assert.Equal(BuilderTripDeletionResult.Cancelled, result);
        Assert.False(_sessions.CanEditItinerary);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("capability")]
    [InlineData("read-only")]
    public async Task Losing_edit_access_during_confirmation_prevents_reservation_deletion(string denial)
    {
        var deletions = 0;
        var (sent, _) = await Flow().DeleteItemAsync(
            () => { Deny(denial); return Task.FromResult(true); },
            () => 2, _ => throw new Exception("Revision already known"),
            (_, _) => { deletions++; return Task.FromResult<ItineraryItemMutationResponse?>(null); });
        Assert.Equal(0, deletions);
        Assert.False(sent);
        Assert.False(_sessions.CanEditItinerary);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Losing_access_or_switching_sessions_during_token_read_cancels_without_contacting_the_api(
        bool reservation, bool switchUser)
    {
        var next = switchUser ? _editor with { UserId = Guid.NewGuid(), TripId = Guid.NewGuid(), Token = "next-token" } : _editor;
        var flow = Flow();
        SecureStorage.Default.BeforeGet = _ =>
        {
            SecureStorage.Default.BeforeGet = null;
            if (switchUser) return _sessions.SaveAsync(next);
            _sessions.ExpireIfCurrent(flow.ContextVersion);
            return Task.CompletedTask;
        };
        if (reservation)
        {
            var (sent, _) = await flow.DeleteItemAsync(() => Task.FromResult(true), () => null,
                _ => throw new Exception("Must not load in another session"),
                (_, _) => throw new Exception("Must not delete in another session"));
            Assert.False(sent);
        }
        else
        {
            var result = await flow.ExecuteAsync(
                (_, _) => throw new Exception("Must not load in another session"),
                _ => throw new Exception("Must not confirm in another session"),
                (_, _, _) => throw new Exception("Must not delete in another session"), default);
            Assert.Equal(BuilderTripDeletionResult.Cancelled, result);
        }
        Assert.Equal(!switchUser, flow.IsCurrent);
        Assert.Equal(switchUser, _sessions.CanEditItinerary);
        Assert.Equal(next.UserId, _sessions.CurrentUserId);
        Assert.Equal(next.TripId, _sessions.CurrentTripId);
        Assert.Equal(next.Token, await _sessions.GetTokenAsync());
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Another_trip_in_the_session_or_on_screen_cancels_confirmation(bool reservation, bool sessionChanged)
    {
        var displayedTrip = TripId;
        var flow = Flow(() => displayedTrip == TripId);
        Task<bool> Confirm()
        {
            if (sessionChanged) _sessions.MarkTripConfigured(Guid.NewGuid());
            else displayedTrip = Guid.NewGuid();
            return Task.FromResult(true);
        }
        if (reservation)
        {
            var (sent, _) = await flow.DeleteItemAsync(Confirm, () => 2,
                _ => throw new Exception("Revision already known"),
                (_, _) => throw new Exception("Must not delete a reservation from another trip"));
            Assert.False(sent);
        }
        else
        {
            var result = await flow.ExecuteAsync(
                (_, _) => Task.FromResult<BuilderTripSetupDto?>(Setup(TripId, 2)), _ => Confirm(),
                (_, _, _) => throw new Exception("Must not delete another trip"), default);
            Assert.Equal(BuilderTripDeletionResult.Cancelled, result);
        }
        Assert.True(sessionChanged ? _sessions.CurrentTripId != TripId : displayedTrip != TripId);
    }

    [Fact]
    public async Task Missing_token_in_an_unchanged_session_still_reports_the_sign_in_error()
    {
        SecureStorage.Default.BeforeGet = _ => throw new IOException("Storage unavailable");
        var result = await Flow().ExecuteAsync(
            (_, _) => throw new Exception("Must not load without a token"),
            _ => throw new Exception("Must not confirm without a token"),
            (_, _, _) => throw new Exception("Must not delete without a token"), default);
        Assert.Equal(BuilderTripDeletionResult.MissingToken, result);
    }

    [Fact]
    public async Task Access_revoked_while_loading_trip_skips_the_dialog()
    {
        var result = await Flow().ExecuteAsync((_, _) =>
            {
                Deny("capability");
                return Task.FromResult<BuilderTripSetupDto?>(Setup(TripId, 2));
            },
            _ => throw new Exception("Must not confirm after losing access"),
            (_, _, _) => throw new Exception("Must not delete after losing access"), default);
        Assert.Equal(BuilderTripDeletionResult.Cancelled, result);
        Assert.False(_sessions.CanEditItinerary);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reservation_requires_the_same_trip_and_access_after_loading_a_missing_revision(bool revoke)
    {
        var (sent, _) = await Flow().DeleteItemAsync(() => Task.FromResult(true), () => null,
            _ =>
            {
                if (revoke) Deny("read-only");
                return Task.FromResult<BuilderTripSetupDto?>(Setup(revoke ? TripId : Guid.NewGuid(), 2));
            },
            (_, _) => throw new Exception("Must not delete without a current revision and access"));
        Assert.False(sent);
        Assert.Equal(!revoke, _sessions.CanEditItinerary);
    }

    [Theory]
    [InlineData(SessionAccessMode.Builder, ExperienceMode.SelfServiceBuilder, true)]
    [InlineData(SessionAccessMode.FreeMapPreview, ExperienceMode.SelfServiceBuilder, false)]
    [InlineData(SessionAccessMode.FreeMapPreview, ExperienceMode.FreePreview, true)]
    public async Task Editable_reservations_keep_their_allowed_modes_and_revision(
        SessionAccessMode mode, ExperienceMode experience, bool cached)
    {
        await _sessions.SaveAsync(_editor with { AccessMode = mode, ExperienceMode = experience });
        var response = new ItineraryItemMutationResponse(true, "", 3);
        var sends = 0;
        var (sent, result) = await Flow().DeleteItemAsync(() => Task.FromResult(true), () => cached ? 2 : null,
            _ =>
            {
                Assert.False(cached);
                return Task.FromResult<BuilderTripSetupDto?>(Setup(TripId, 2));
            },
            (token, revision) =>
            {
                sends++;
                Assert.Equal(_editor.Token, token);
                Assert.Equal(2, revision);
                return Task.FromResult<ItineraryItemMutationResponse?>(response);
            });
        Assert.True(sent);
        Assert.Equal(1, sends);
        Assert.Same(response, result);
    }

    [Fact]
    public async Task Fetches_latest_revision_before_confirmation_and_uses_that_revision()
    {
        var tripId = TripId;
        var steps = new List<string>();
        var result = await Flow().ExecuteAsync(
            (_, _) => { steps.Add("fetch"); return Task.FromResult<BuilderTripSetupDto?>(Setup(tripId, 42)); },
            setup => { steps.Add("confirm"); Assert.Equal(42, setup.Revision); return Task.FromResult(true); },
            (token, request, _) =>
            {
                Assert.Equal(_editor.Token, token);
                steps.Add("delete");
                Assert.Equal(new DeleteBuilderTripSetupRequest(tripId, 42), request);
                return Task.CompletedTask;
            }, default);
        Assert.Equal(BuilderTripDeletionResult.Deleted, result);
        Assert.Equal(new[] { "fetch", "confirm", "delete" }, steps);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Missing_or_replaced_trip_is_not_confirmed_or_deleted(bool unavailable)
    {
        var result = await Flow().ExecuteAsync(
            (_, _) => Task.FromResult<BuilderTripSetupDto?>(unavailable ? null : Setup(Guid.NewGuid(), 2)),
            _ => throw new Exception("Must not confirm another trip"),
            (_, _, _) => throw new Exception("Must not delete another trip"), default);
        Assert.Equal(unavailable ? BuilderTripDeletionResult.Unavailable : BuilderTripDeletionResult.TripChanged, result);
    }

    [Fact]
    public async Task Cancelled_confirmation_does_not_delete()
    {
        var result = await Flow().ExecuteAsync(
            (_, _) => Task.FromResult<BuilderTripSetupDto?>(Setup(TripId, 2)),
            _ => Task.FromResult(false),
            (_, _, _) => throw new Exception("Must not delete"), default);
        Assert.Equal(BuilderTripDeletionResult.Cancelled, result);
    }

    [Fact]
    public async Task Network_failure_does_not_fall_back_to_a_cached_revision()
    {
        await Assert.ThrowsAsync<HttpRequestException>(() => Flow().ExecuteAsync(
            (_, _) => throw new HttpRequestException("Offline"),
            _ => throw new Exception("Must not confirm offline"),
            (_, _, _) => throw new Exception("Must not delete offline"), default));
    }

    [Fact]
    public async Task Conflict_after_confirmation_is_not_retried()
    {
        var confirmations = 0;
        var deletions = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(() => Flow().ExecuteAsync(
            (_, _) => Task.FromResult<BuilderTripSetupDto?>(Setup(TripId, 2)),
            _ => { confirmations++; return Task.FromResult(true); },
            (_, _, _) => { deletions++; throw new InvalidOperationException("Revision changed"); }, default));
        Assert.Equal(1, confirmations);
        Assert.Equal(1, deletions);
    }

    [Fact]
    public async Task Cancellation_while_confirmation_is_open_prevents_delete()
    {
        using var cancellation = new CancellationTokenSource();
        await Assert.ThrowsAsync<OperationCanceledException>(() => Flow().ExecuteAsync(
            (_, _) => Task.FromResult<BuilderTripSetupDto?>(Setup(TripId, 2)),
            _ => { cancellation.Cancel(); return Task.FromResult(true); },
            (_, _, _) => throw new Exception("Must not delete after cancellation"), cancellation.Token));
    }

    private static BuilderTripSetupDto Setup(Guid tripId, int revision) =>
        new(true, tripId, revision, new DateOnly(2026, 9, 20), new DateOnly(2026, 9, 24), "Japan", "Asia/Tokyo", []);
}
