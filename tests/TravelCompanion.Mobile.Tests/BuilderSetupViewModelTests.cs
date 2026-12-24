using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed partial class BuilderSetupViewModelTests
{
    private static readonly DateOnly Start = new(2026, 10, 20);

    [Fact]
    public void Hotel_check_in_is_optional_round_trips_and_clears_on_replacement()
    {
        var dto = new BuilderTripSetupSegmentDto("Tokyo", Start, Start.AddDays(2), "Sakura") { HotelCheckIn = new(15, 30) };
        var segment = BuilderSegmentViewModel.FromDto(dto);
        Assert.Equal(dto, segment.ToDto());
        segment.HasCheckIn = false;
        Assert.Null(segment.ToDto().HotelCheckIn);
        segment.HasCheckIn = true;
        segment.CheckInTime = new TimeSpan(16, 0, 0);
        Assert.Equal(new TimeOnly(16, 0), segment.ToDto().HotelCheckIn);
        segment.HotelName = "Other";
        Assert.Null(segment.ToDto().HotelCheckIn);
    }

    [Fact]
    public void Correcting_a_manual_hotel_name_keeps_its_address_but_changing_city_clears_it()
    {
        var segment = BuilderSegmentViewModel.FromDto(new("Tokyo", Start, Start, "Sakura", "Base A Tokyo"));
        segment.HotelName = "";
        segment.HotelName = "Sakura II";
        Assert.Equal("Base A Tokyo", segment.ToDto().HotelAddress);
        segment.City = "Kyoto";
        Assert.Null(segment.ToDto().HotelName);
        Assert.Null(segment.ToDto().HotelAddress);
    }

    [Fact]
    public void Hotel_details_can_refine_the_same_selected_name_without_erasing_the_check_in()
    {
        var segment = BuilderSegmentViewModel.FromDto(new("Tokyo", Start, Start.AddDays(1), "Sakura", HotelPlaceId: "test")
            { HotelCheckIn = new(16, 15) });
        segment.ApplyingHotelSelection = true;
        segment.HotelName = "Hotel Sakura";
        segment.ApplyingHotelSelection = false;
        Assert.Equal(new TimeOnly(16, 15), segment.ToDto().HotelCheckIn);
        segment.City = "Kyoto";
        Assert.Null(segment.ToDto().HotelName);
        Assert.Null(segment.ToDto().HotelCheckIn);
    }

    [Fact]
    public void Renaming_a_linked_hotel_drops_the_old_location_and_provider_reference()
    {
        var segment = BuilderSegmentViewModel.FromDto(new("Tokyo", Start, Start, "Sakura", "Base A", 35, 139, "hotel-qa"));
        segment.HotelName = "Another hotel";
        var updated = segment.ToDto();
        Assert.Null(updated.HotelAddress);
        Assert.Null(updated.HotelPlaceId);
        Assert.Null(updated.HotelLatitude);
        Assert.Null(updated.HotelLongitude);
    }

    [Fact]
    public async Task Late_setup_acknowledgement_cannot_lower_the_revision_or_copy_a_previous_trip()
    {
        var setup = EmptySetup() with { IsConfigured = true, TripId = Guid.NewGuid(), Revision = 4 };
        using var fixture = await Fixture.CreateAsync(setup);
        var cache = new OfflineCacheService();
        var store = new BuilderTripStore(fixture.Api, fixture.Session, cache, new(), NullLogger<BuilderTripStore>.Instance);
        await store.SaveAsync(setup);
        await store.UpdateRevisionAsync(5);
        await store.UpdateRevisionAsync(3);
        Assert.Equal(5, (await store.GetAsync("first"))!.Revision);
        await fixture.Session.SaveAsync(new(Guid.NewGuid(), "b@example.test", "B", false, "second", Guid.NewGuid()));
        await store.UpdateRevisionAsync(6);
        Assert.Equal(2, cache.Writes);
        Assert.Single(cache.Entries);
    }

    [Fact]
    public async Task New_trip_loads_with_an_empty_city_and_preserves_the_trip_dates()
    {
        using var fixture = await Fixture.CreateAsync(EmptySetup());

        await fixture.ViewModel.LoadSetupCommand.ExecuteAsync(null);

        var segment = Assert.Single(fixture.ViewModel.Segments);
        Assert.Equal(string.Empty, segment.City);
        Assert.Equal(Start.ToDateTime(TimeOnly.MinValue), segment.StartsOn);
        Assert.Equal(Start.AddDays(6).ToDateTime(TimeOnly.MinValue), segment.EndsOn);
        Assert.False(fixture.ViewModel.IsEditing);
        Assert.False(fixture.ViewModel.HasError);
    }

    [Fact]
    public async Task Adding_a_city_requires_a_new_choice_instead_of_copying_the_previous_city()
    {
        using var fixture = await Fixture.CreateAsync(EmptySetup());
        await fixture.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        fixture.ViewModel.Segments[0].City = "Kyoto";

        fixture.ViewModel.AddSegmentCommand.Execute(null);

        Assert.Equal(2, fixture.ViewModel.Segments.Count);
        Assert.Equal("Kyoto", fixture.ViewModel.Segments[0].City);
        Assert.Equal(string.Empty, fixture.ViewModel.Segments[1].City);
        Assert.Equal(string.Empty, fixture.ViewModel.Segments[1].HotelName);
        Assert.Equal(fixture.ViewModel.ArrivalDate, fixture.ViewModel.Segments[0].StartsOn);
        Assert.Equal(fixture.ViewModel.DepartureDate, fixture.ViewModel.Segments[1].EndsOn);
    }

    [Fact]
    public async Task Editing_a_saved_trip_preserves_every_city_date_and_selected_hotel()
    {
        BuilderTripSetupSegmentDto[] segments =
        [
            new("Kyoto", Start, Start.AddDays(2), "Kyoto Hotel", "Kyoto address", 35.01m, 135.76m, "kyoto-hotel"),
            new("Osaka", Start.AddDays(3), Start.AddDays(6), "Osaka Hotel", "Osaka address", 34.69m, 135.50m, "osaka-hotel")
        ];
        var setup = EmptySetup() with { IsConfigured = true, TripId = Guid.NewGuid(), Revision = 4, Segments = segments };
        using var fixture = await Fixture.CreateAsync(setup);

        await fixture.ViewModel.LoadSetupCommand.ExecuteAsync(null);

        Assert.True(fixture.ViewModel.IsEditing);
        Assert.Equal(segments, fixture.ViewModel.Segments.Select(segment => segment.ToDto()).ToArray());
        Assert.False(fixture.ViewModel.HasError);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Saving_without_a_city_shows_validation_and_never_sends_a_save_request(string city)
    {
        using var fixture = await Fixture.CreateAsync(EmptySetup());
        await fixture.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        fixture.ViewModel.Segments[0].City = city;

        await fixture.ViewModel.SaveSetupCommand.ExecuteAsync(null);

        Assert.Equal(LocalizationResourceManager.Instance["SetupCityNames"], fixture.ViewModel.ErrorMessage);
        Assert.Empty(fixture.Api.BuilderSaveRequests);
        Assert.Empty(Shell.Current.Navigations);
    }

    private static BuilderTripSetupDto EmptySetup() =>
        new(false, null, 0, Start, Start.AddDays(6), "japan", "Asia/Tokyo", []);

    [Theory]
    [InlineData(true, false, "//main/schedule")]
    [InlineData(false, false, "//main/map")]
    [InlineData(false, true, "//main/map")]
    public async Task Cancel_returns_to_the_original_tab_with_valid_access(bool editing, bool free, string route)
    {
        var setup = editing ? TwoWeekSetup() : EmptySetup();
        if (free) setup = setup with { TrialAccess = new(true, TrialAccessState.NotStarted, null, null, 3, 0, "EUR", null) };
        using var f = await Fixture.CreateAsync(setup);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);

        await f.ViewModel.CancelCommand.ExecuteAsync(null);

        Assert.True(f.Session.HasSession);
        Assert.Equal(route, Assert.Single(Shell.Current.Navigations).Route);
        Assert.Empty(f.Api.BuilderSaveRequests);
    }

    [Fact]
    public async Task Cancel_after_expired_save_and_retry_returns_to_login_without_saving()
    {
        using var f = await Fixture.CreateAsync(TwoWeekSetup());
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[0].HotelName = "Draft";
        f.Session.ExpireIfCurrent(f.Session.ContextVersion);
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        await f.ViewModel.RetryCommand.ExecuteAsync(null);
        Assert.Equal("Draft", f.ViewModel.Segments[0].HotelName);

        await f.ViewModel.CancelCommand.ExecuteAsync(null);

        Assert.Equal("//login", Assert.Single(Shell.Current.Navigations).Route);
        Assert.False(f.Session.HasSession);
        Assert.Empty(f.Api.BuilderSaveRequests);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Closing_setup_cannot_navigate_to_a_hidden_tab_or_override_another_session(bool save, bool replace)
    {
        var setup = TwoWeekSetup();
        using var f = await Fixture.CreateAsync(setup);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.Api.SaveBuilderSetup = _ => Task.FromResult<BuilderTripSetupDto?>(setup with { Revision = 5 });
        var otherTrip = Guid.NewGuid();
        BuilderSetupNavigation.OnClose = async () =>
        {
            f.Session.Clear();
            if (replace)
                await f.Session.SaveAsync(new(Guid.NewGuid(), "other@example.test", "Other", false, "other-token", otherTrip));
        };

        if (save) await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        else await f.ViewModel.CancelCommand.ExecuteAsync(null);

        Assert.Equal(save ? 1 : 0, f.Api.BuilderSaveRequests.Count);
        if (replace)
        {
            Assert.Equal(otherTrip, f.Session.CurrentTripId);
            Assert.Empty(Shell.Current.Navigations);
        }
        else
        {
            Assert.False(f.Session.HasSession);
            Assert.Equal("//login", Assert.Single(Shell.Current.Navigations).Route);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Authorized_free_and_paid_setup_can_create_a_trip(bool free)
    {
        TrialAccessStatusDto? trial = free
            ? new(true, TrialAccessState.NotStarted, null, null, 3, 0, "EUR", null)
                { FreePolicy = FreeAccessPolicy.PersistentFree }
            : null;
        var setup = EmptySetup() with { TrialAccess = trial };
        using var f = await Fixture.CreateAsync(setup);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[0].City = "Tokyo";
        f.ViewModel.Segments[0].HotelName = "Sakura";
        var trip = Guid.NewGuid();
        f.Api.SaveBuilderSetup = request => Task.FromResult<BuilderTripSetupDto?>(setup with
        {
            IsConfigured = true, TripId = trip, Revision = 1, Segments = request.Segments,
            TrialAccess = trial is null ? null : trial with { State = TrialAccessState.Editing }
        });

        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);

        Assert.False(f.ViewModel.HasError, f.ViewModel.ErrorMessage);
        Assert.Equal("Sakura", Assert.Single(f.Api.BuilderSaveRequests).Segments[0].HotelName);
        Assert.Equal(trip, f.Session.CurrentTripId);
        Assert.Equal(free, f.Session.IsFreeMapPreview);
        Assert.True(f.Session.CanEditItinerary);
        Assert.Equal("//main/schedule", Assert.Single(Shell.Current.Navigations).Route);
    }

    [Theory]
    [InlineData("expired")]
    [InlineData("read-only")]
    [InlineData("revoked")]
    [InlineData("during-token-read")]
    public async Task Cached_hotel_draft_survives_denied_save_and_retry_without_sending(string loss)
    {
        var setup = TwoWeekSetup();
        using var f = await Fixture.CreateAsync(setup);
        await f.NewStore().SaveAsync(setup);
        f.Api.FetchBuilderSetup = () => throw new HttpRequestException("offline");
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        Assert.True(f.Session.CanEditItinerary);
        var hotel = f.ViewModel.Segments[1];
        hotel.HotelName = "Kamo II";
        if (loss == "expired") f.Session.ExpireIfCurrent(f.Session.ContextVersion);
        else if (loss == "during-token-read")
            SecureStorage.Default.BeforeGet = _ =>
            {
                f.Session.ExpireIfCurrent(f.Session.ContextVersion);
                return Task.CompletedTask;
            };
        else
            f.Session.ApplySyncState(new(new(true, true, loss == "read-only", false, false),
                DateTimeOffset.UtcNow.AddDays(1), setup.TripId, null, null, 1, setup.Revision, 1, 1, 1,
                AccessMode: loss == "read-only" ? SessionAccessMode.BuilderReadOnly : SessionAccessMode.Builder));

        try { await f.ViewModel.SaveSetupCommand.ExecuteAsync(null); }
        finally { SecureStorage.Default.BeforeGet = null; }
        Assert.False(f.Session.CanEditItinerary);
        await f.ViewModel.RetryCommand.ExecuteAsync(null);

        Assert.Empty(f.Api.BuilderSaveRequests);
        Assert.Same(hotel, f.ViewModel.Segments[1]);
        Assert.Equal("Kamo II", hotel.HotelName);
        Assert.Equal("Base B", hotel.HotelAddress);
        Assert.Equal(LocalizationResourceManager.Instance[f.Session.HasKnownValidAccess
            ? "ItemEditingUnavailable" : "SetupSessionExpired"], f.ViewModel.ErrorMessage);
        Assert.Empty(Shell.Current.Navigations);
    }

    [Fact]
    public async Task Retry_after_transport_failure_rechecks_permission_before_resending_the_draft()
    {
        using var f = await Fixture.CreateAsync(TwoWeekSetup());
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[1].HotelName = "Kamo II";
        f.Api.SaveBuilderSetup = _ => throw new HttpRequestException("offline");
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.Single(f.Api.BuilderSaveRequests);
        f.Session.ExpireIfCurrent(f.Session.ContextVersion);

        await f.ViewModel.RetryCommand.ExecuteAsync(null);

        Assert.Single(f.Api.BuilderSaveRequests);
        Assert.Equal("Kamo II", f.ViewModel.Segments[1].HotelName);
        Assert.Equal(LocalizationResourceManager.Instance["SetupSessionExpired"], f.ViewModel.ErrorMessage);
        Assert.Empty(Shell.Current.Navigations);
    }

    private static BuilderTripSetupDto TwoWeekSetup() => new(true, Guid.NewGuid(), 4, Start, Start.AddDays(13),
        "Japan", "Asia/Tokyo",
        [new("Tokyo", Start, Start.AddDays(4), "Sakura", "Base A"),
         new("Kyoto", Start.AddDays(4), Start.AddDays(9), "Kamo", "Base B"),
         new("Osaka", Start.AddDays(9), Start.AddDays(13), "Namba", "Base C")]);

    private static HttpRequestException Conflict() => new("revision conflict", null, System.Net.HttpStatusCode.Conflict);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Edit_after_two_planner_windows_verifies_revision_even_if_setup_is_cached(bool warm)
    {
        var old = TwoWeekSetup();
        using var f = await Fixture.CreateAsync(old);
        var seeded = warm ? f.Store : f.NewStore();
        await seeded.SaveAsync(old);
        var current = old with { Revision = old.Revision + 2 };
        var reads = 0;
        f.Api.FetchBuilderSetup = () => { reads++; return Task.FromResult<BuilderTripSetupDto?>(current); };
        f.Api.SaveBuilderSetup = request => request.ExpectedRevision == current.Revision
            ? Task.FromResult<BuilderTripSetupDto?>(current with { Revision = current.Revision + 1, Segments = request.Segments })
            : throw Conflict();

        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        Assert.Equal(1, reads);
        f.ViewModel.Segments[1].HotelName = "Kamo II";
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.False(f.ViewModel.HasError, f.ViewModel.ErrorMessage);
        var saved = Assert.Single(f.Api.BuilderSaveRequests);
        Assert.Equal(current.Revision, saved.ExpectedRevision);
        Assert.Equal("Kamo II", saved.Segments[1].HotelName);
        Assert.Equal("Base B", saved.Segments[1].HotelAddress);
        Assert.Equal(old.Segments[2], saved.Segments[2]);
        Assert.Equal("//main/schedule", Assert.Single(Shell.Current.Navigations).Route);
    }

    [Fact]
    public async Task Cold_edit_can_still_read_saved_bases_when_network_is_unavailable()
    {
        var old = TwoWeekSetup();
        using var f = await Fixture.CreateAsync(old);
        await f.NewStore().SaveAsync(old);
        f.Api.FetchBuilderSetup = () => throw new HttpRequestException("offline");
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        Assert.False(f.ViewModel.HasError, f.ViewModel.ErrorMessage);
        Assert.Equal(old.Segments, f.ViewModel.Segments.Select(row => row.ToDto()).ToArray());
    }

    [Fact]
    public async Task Revision_only_conflict_retains_draft_and_retries_only_after_a_successful_read_and_explicit_save()
    {
        var old = TwoWeekSetup();
        using var f = await Fixture.CreateAsync(old);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[1].HotelName = "Kamo II";
        f.Api.SaveBuilderSetup = _ => throw Conflict();
        f.Api.FetchBuilderSetup = () => throw new HttpRequestException("offline");
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.True(f.ViewModel.HasError);
        Assert.Single(f.Api.BuilderSaveRequests);
        f.Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(old with { Revision = 8 });
        await f.ViewModel.RetryCommand.ExecuteAsync(null);
        Assert.Single(f.Api.BuilderSaveRequests);
        Assert.Equal(LocalizationResourceManager.Instance["SetupReviewChanges"], f.ViewModel.ErrorMessage);
        Assert.Equal("Kamo II", f.ViewModel.Segments[1].HotelName);
        f.Api.SaveBuilderSetup = request =>
            Task.FromResult<BuilderTripSetupDto?>(old with { Revision = 9, Segments = request.Segments });
        await f.ViewModel.RetryCommand.ExecuteAsync(null);
        Assert.False(f.ViewModel.HasError, f.ViewModel.ErrorMessage);
        Assert.Equal([4, 8], f.Api.BuilderSaveRequests.Select(request => request.ExpectedRevision).ToArray());
        Assert.Equal("Kamo II", f.Api.BuilderSaveRequests[1].Segments[1].HotelName);
        Assert.Equal("//main/schedule", Assert.Single(Shell.Current.Navigations).Route);
    }

    [Fact]
    public async Task Changed_bases_cannot_be_overwritten_and_discarding_the_draft_requires_confirmation()
    {
        var old = TwoWeekSetup();
        using var f = await Fixture.CreateAsync(old);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[1].HotelName = "My draft";
        f.Api.SaveBuilderSetup = _ => throw Conflict();
        var remote = old with { Revision = 8, Segments = [old.Segments[0],
            old.Segments[1] with { HotelName = "Another base" }, old.Segments[2]] };
        f.Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(remote);
        var prompts = 0;
        Shell.Current.Confirm = () => Task.FromResult(++prompts == 2);
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.Equal(1, prompts);
        Assert.Equal("My draft", f.ViewModel.Segments[1].HotelName);
        Assert.Equal(LocalizationResourceManager.Instance["SetupDraftKept"], f.ViewModel.ErrorMessage);
        await f.ViewModel.RetryCommand.ExecuteAsync(null);
        Assert.Equal(2, prompts);
        Assert.Single(f.Api.BuilderSaveRequests);
        Assert.Equal("Another base", f.ViewModel.Segments[1].HotelName);
        Assert.Empty(Shell.Current.Navigations);
        f.ViewModel.Segments[1].HotelName = "Reviewed";
        f.Api.SaveBuilderSetup = request =>
            Task.FromResult<BuilderTripSetupDto?>(remote with { Revision = 9, Segments = request.Segments });
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.Equal(8, f.Api.BuilderSaveRequests[1].ExpectedRevision);
        Assert.Equal("Reviewed", f.Api.BuilderSaveRequests[1].Segments[1].HotelName);
    }

    [Fact]
    public async Task Conflict_after_switching_account_cannot_replace_the_draft_or_save_under_the_new_session()
    {
        var old = TwoWeekSetup();
        using var f = await Fixture.CreateAsync(old);
        await f.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        f.ViewModel.Segments[1].HotelName = "My draft";
        f.Api.SaveBuilderSetup = _ => throw Conflict();
        var pending = new TaskCompletionSource<BuilderTripSetupDto?>(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Api.FetchBuilderSetup = () => pending.Task;
        var save = f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        await f.Session.SaveAsync(new(Guid.NewGuid(), "b@example.test", "B", false, "second", Guid.NewGuid()));
        pending.SetResult(old with { Revision = 8 });
        await save;
        await f.ViewModel.SaveSetupCommand.ExecuteAsync(null);
        Assert.Single(f.Api.BuilderSaveRequests);
        Assert.Empty(Shell.Current.Navigations);
        Assert.Equal(LocalizationResourceManager.Instance["SetupSessionExpired"], f.ViewModel.ErrorMessage);
    }

    [Fact]
    public void Catalog_retry_survives_restart_and_not_modified_until_content_is_saved()
    {
        var state = new MobileSyncStateDto(new(true, true, false, false, false),
            DateTimeOffset.UtcNow.AddDays(1), Guid.NewGuid(), Guid.NewGuid(), "japon", 12, 3, 5, 6, 8);
        var initial = MobileSyncCacheEntry.Observe(null, state, "first");
        Assert.True(initial.Compare(null).RequiresScopeRecovery);
        var next = state with { CatalogVersion = 13 };
        var pending = MobileSyncCacheEntry.Observe(initial, next, "second");
        Assert.True(pending.Compare(state).CatalogChanged);
        Assert.False(pending.Compare(state).ItineraryChanged);
        var json = System.Text.Json.JsonSerializer.Serialize(pending);
        var restarted = System.Text.Json.JsonSerializer.Deserialize<MobileSyncCacheEntry>(json)!;
        Assert.True(restarted.Compare(next).CatalogChanged);
        var newer = MobileSyncCacheEntry.Observe(restarted, next with { DocumentsVersion = 9 }, "third");
        Assert.True(newer.Compare(next).CatalogChanged);
        var saved = newer with { CatalogRefreshPending = false };
        Assert.False(saved.Compare(saved.State).CatalogChanged);
    }

    [Fact]
    public void Catalog_outage_keeps_cached_places_but_applies_expiry_and_trip_updates()
    {
        var state = new MobileSyncStateDto(new(true, true, true, true, false),
            DateTimeOffset.UtcNow.AddDays(1), Guid.NewGuid(), Guid.NewGuid(), "japon", 12, 3, 5, 6, 8);
        var cached = MobileSyncCacheEntry.Observe(null, state, "first");
        var outage = state with
        {
            CatalogAvailable = false, CatalogVersion = 1, FreeCatalogVersion = 1, ItineraryVersion = 4,
            Capabilities = new(false, false, false, false, false), AccessExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(-1)
        };
        var unavailable = MobileSyncCacheEntry.Observe(cached, outage, "offline");
        var comparison = unavailable.Compare(state);
        Assert.True(comparison.ItineraryChanged);
        Assert.False(comparison.CatalogChanged);
        Assert.False(comparison.FreeCatalogChanged);
        Assert.False(unavailable.State.Capabilities.CanViewFullMap);
        Assert.Equal(outage.AccessExpiresAtUtc, unavailable.State.AccessExpiresAtUtc);
        Assert.Equal(12, unavailable.State.CatalogVersion);
        Assert.Equal(8, unavailable.State.FreeCatalogVersion);
        var recovery = MobileSyncCacheEntry.Observe(unavailable, state with { CatalogVersion = 3, FreeCatalogVersion = 2 }, "recovered");
        Assert.True(recovery.Compare(unavailable.State).CatalogChanged);
        Assert.True(recovery.Compare(unavailable.State).FreeCatalogChanged);
    }

    [Fact]
    public async Task Yuku_hotel_search_uses_downloaded_places_and_tracks_refresh_by_id()
    {
        using var fixture = await Fixture.CreateAsync(EmptySetup());
        await fixture.Session.SaveAsync(new(Guid.NewGuid(), "paid@example.test", "Builder", false, "paid-token",
            AccessMode: Shared.SessionAccessMode.Builder, ExperienceMode: ExperienceMode.SelfServiceBuilder,
            Capabilities: new(true, true, true, false, true)));
        var city = new DestinationSummaryDto(Guid.NewGuid(), "Japan", "japon", "Japan", "", "");
        var hotel = new RecommendationDto(Guid.NewGuid(), city.Id, "Sakura Inn", "Hotel", "Tokyo, Japan",
            "Ryokan", ["hotel"], "medium", 35.68m, 139.76m, 60, null, null, Shared.ContentAccessLevel.Free, [], null);
        fixture.Bootstrap.Value = new(DateTimeOffset.UtcNow, city, new(Guid.NewGuid(), "", "", [], [], [], []),
            [hotel, hotel with { Id = Guid.NewGuid(), Neighborhood = "Kyoto, Japan" },
                hotel with { Id = Guid.NewGuid(), Category = "Food", Tags = ["restaurant"] }], [], null);
        await fixture.ViewModel.LoadSetupCommand.ExecuteAsync(null);
        var segment = Assert.Single(fixture.ViewModel.Segments);
        segment.City = "Tokyo";
        segment.HotelName = "sak";
        await fixture.ViewModel.SearchHotelSuggestionsAsync(segment);
        Assert.Equal(hotel.Id, Assert.Single(segment.HotelSuggestions).RecommendationId);
        fixture.Bootstrap.Value = fixture.Bootstrap.Value with
        {
            Recommendations = [hotel with { Title = "Sakura Ryokan" }]
        };
        await fixture.ViewModel.SearchHotelSuggestionsAsync(segment);
        var updated = Assert.Single(segment.HotelSuggestions);
        Assert.Equal(hotel.Id, updated.RecommendationId);
        Assert.Equal("Sakura Ryokan", updated.Name);
        Assert.Equal(0, fixture.Bootstrap.RefreshRequests);
        Assert.Empty(fixture.Api.HotelSearches);

        segment.HotelName = "Kamo";
        await fixture.ViewModel.SearchHotelSuggestionsAsync(segment);
        var fallback = Assert.Single(fixture.Api.HotelSearches);
        Assert.Equal("Kamo", fallback.Query);
        Assert.Equal("Tokyo", fallback.City);
        Assert.Empty(segment.HotelSuggestions);
    }

    private sealed class Fixture : IDisposable
    {
        public AuthSessionService Session { get; } = new();
        public TravelCompanionApiClient Api { get; } = new();
        public MobileBootstrapStore Bootstrap { get; } = new();
        private readonly OfflineCacheService _cache = new();
        public BuilderTripStore Store { get; private set; } = null!;
        public BuilderTripStore NewStore() => new(Api, Session, _cache, new(), NullLogger<BuilderTripStore>.Instance);
        public BuilderSetupViewModel ViewModel { get; private set; } = null!;
        private Shell PreviousShell { get; } = Shell.Current;

        public static async Task<Fixture> CreateAsync(BuilderTripSetupDto setup)
        {
            var fixture = new Fixture();
            var free = setup.TrialAccess?.IsTrial == true;
            await fixture.Session.SaveAsync(new(Guid.NewGuid(), "setup@example.test", "Traveler", false, "setup-token", setup.TripId,
                AccessMode: free ? SessionAccessMode.FreeMapPreview : SessionAccessMode.Builder,
                ExperienceMode: ExperienceMode.SelfServiceBuilder,
                Capabilities: new(!free, true, setup.TrialAccess?.CanEdit ?? true, false, !setup.TripId.HasValue),
                TrialAccess: setup.TrialAccess));
            fixture.Bootstrap.Value = SetupCatalog(fixture.Session);
            fixture.Api.FetchBuilderSetup = () => Task.FromResult<BuilderTripSetupDto?>(setup);
            fixture.Store = fixture.NewStore();
            fixture.ViewModel = new(fixture.Api, fixture.Session, fixture.Bootstrap, new(), fixture.Store, new());
            Shell.Current = new();
            return fixture;
        }

        public void Dispose()
        {
            BuilderSetupNavigation.OnClose = null;
            ViewModel.CancelLoading();
            ViewModel.CancelHotelSearches();
            Session.Clear();
            Shell.Current = PreviousShell;
        }
    }
}
