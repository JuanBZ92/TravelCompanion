using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging.Abstractions;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;
using TravelCompanion.Shared;
using TravelCompanion.Shared.Dtos;

namespace TravelCompanion.Mobile.Tests;

[Collection("Free map session")]
public sealed partial class DayPlannerViewModelTests
{
    private static readonly DateOnly Start = new(2026, 10, 20);

    [Fact]
    public async Task Lost_generation_response_replays_same_identity_after_options_revision_changes()
    {
        using var fixture = await Fixture.CreateAsync();
        fixture.Generate = (_, _, _) => throw new OperationCanceledException("Response lost");
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        var original = Assert.Single(fixture.GenerationRequests);
        Assert.Equal(DayPlannerViewModel.Text("PlannerConnectionError"), fixture.ViewModel.ErrorMessage);

        fixture.Revision = 8;
        await fixture.ViewModel.RefreshAsync();
        await fixture.ViewModel.SelectDurationCommand.ExecuteAsync(fixture.ViewModel.Durations.Single(d => d.IsSelected));
        fixture.Generate = (request, _, _) => Task.FromResult(Proposal(request));
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);

        Assert.Equal(2, fixture.GenerationRequests.Count);
        Assert.Equal(original.OperationId, fixture.GenerationRequests[1].OperationId);
        Assert.Equal(original.ExpectedRevision, fixture.GenerationRequests[1].ExpectedRevision);
        Assert.True(fixture.ViewModel.HasProposal);
        Assert.True(fixture.ViewModel.Stale);
        Assert.False(fixture.ViewModel.CanApply);
        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);
        Assert.Empty(fixture.ApplicationRequests);
        Assert.Single(Shell.Current.Navigations);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    [InlineData(7)]
    public async Task Paid_duration_includes_the_last_day_but_never_extends_beyond_the_trip(int count)
    {
        using var fixture = await Fixture.CreateAsync(paid: true);
        var planner = fixture.ViewModel;
        var lastDay = fixture.Options().EndsOn!.Value;
        var firstDay = lastDay.AddDays(1 - count);
        await planner.InitializeAsync(firstDay);
        var choice = planner.Durations.Single(d => d.Count == count);
        Assert.True(choice.Available);
        Assert.All(planner.Durations.Where(d => d.Count > count), d => Assert.False(d.WithinTrip));
        await planner.SelectDurationCommand.ExecuteAsync(choice);
        await planner.GenerateCommand.ExecuteAsync(null);
        var request = Assert.Single(fixture.GenerationRequests);
        Assert.Equal(firstDay, request.StartDate);
        Assert.Equal(count, request.DayCount);
        Assert.Equal(lastDay, request.StartDate.AddDays(request.DayCount - 1));
    }

    [Fact]
    public async Task Late_duration_tap_cannot_reset_a_valid_choice_for_the_last_three_days()
    {
        using var fixture = await Fixture.CreateAsync(paid: true);
        var planner = fixture.ViewModel;
        await planner.InitializeAsync(Start);
        var week = planner.Durations.Single(d => d.Count == 7);
        await planner.SelectDurationCommand.ExecuteAsync(week);
        planner.SelectedDate = planner.MaximumDate.AddDays(-2);
        Assert.Equal(1, planner.Durations.Single(d => d.IsSelected).Count);
        await planner.SelectDurationCommand.ExecuteAsync(planner.Durations.Single(d => d.Count == 3));
        await planner.SelectDurationCommand.ExecuteAsync(week);
        await planner.GenerateCommand.ExecuteAsync(null);
        var request = Assert.Single(fixture.GenerationRequests);
        Assert.Equal(fixture.Options().EndsOn!.Value.AddDays(-2), request.StartDate);
        Assert.Equal(3, request.DayCount);
    }

    [Fact]
    public async Task Restart_restores_settings_without_a_pending_request_and_keeps_them_after_profile_refresh()
    {
        using var fixture = await Fixture.CreateAsync();
        var settings = new DayPlanPreferencesDto("efficient", "high", ["culture", "nature"]);
        await fixture.Store.SaveAsync(fixture.Session.UserId, fixture.Trip,
            new(fixture.Options(), null, null, [], SelectedDate: Start.AddDays(1), DayCount: 3, Preferences: settings));

        await fixture.ViewModel.InitializeAsync(null);

        Assert.Equal(Start.AddDays(1), DateOnly.FromDateTime(fixture.ViewModel.SelectedDate));
        Assert.Equal(2, fixture.ViewModel.PaceIndex);
        Assert.Equal(2, fixture.ViewModel.BudgetIndex);
        Assert.Equal(new[] { "culture", "nature" }, fixture.ViewModel.Interests.Where(item => item.IsSelected).Select(item => item.Key));
        Assert.True(fixture.ViewModel.Durations.Single(item => item.Count == 3).IsSelected);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        var request = Assert.Single(fixture.GenerationRequests);
        Assert.Equal(3, request.DayCount);
        Assert.Equal(settings.TravelPace, request.Preferences!.TravelPace);
        Assert.Equal(settings.Budget, request.Preferences.Budget);
        Assert.Equal(settings.Interests, request.Preferences.Interests);
    }

    [Fact]
    public async Task Preferences_summary_restores_interests_and_updates_when_temporary_choices_change()
    {
        using var fixture = await Fixture.CreateAsync();
        await fixture.Store.SaveAsync(fixture.Session.UserId, fixture.Trip,
            new(fixture.Options(), null, null, [], SelectedDate: Start,
                Preferences: new("efficient", "high", ["culture", "nature"])));
        await fixture.ViewModel.InitializeAsync(null);
        var vm = fixture.ViewModel;
        var culture = vm.Interests.Single(item => item.Key == "culture");
        var nature = vm.Interests.Single(item => item.Key == "nature");
        var food = vm.Interests.Single(item => item.Key == "food");
        var basic = $"{vm.Paces[2]} · {vm.Budgets[2]}";
        Assert.Equal($"{basic} · {culture.Label}, {nature.Label}", vm.PreferencesSummary);
        var changes = new List<string?>();
        vm.PropertyChanged += (_, args) => changes.Add(args.PropertyName);

        nature.IsSelected = false;
        food.IsSelected = true;

        Assert.Contains(nameof(vm.PreferencesSummary), changes);
        Assert.Equal($"{basic} · {food.Label}, {culture.Label}", vm.PreferencesSummary);
        await vm.SaveDraftAsync();
        var restarted = fixture.NewViewModel();
        await restarted.InitializeAsync(null);
        Assert.Equal(vm.PreferencesSummary, restarted.PreferencesSummary);
        food.IsSelected = false;
        culture.IsSelected = false;
        Assert.Equal(basic, vm.PreferencesSummary);
    }

    [Fact]
    public async Task Preferences_summary_remains_compact_with_more_than_three_selected_interests()
    {
        using var fixture = await Fixture.CreateAsync();
        await fixture.ViewModel.InitializeAsync(Start);
        foreach (var item in fixture.ViewModel.Interests) item.IsSelected = true;
        var expected = string.Join(", ", fixture.ViewModel.Interests.Take(3).Select(item => item.Label));
        Assert.EndsWith(expected + "…", fixture.ViewModel.PreferencesSummary);
        Assert.DoesNotContain(fixture.ViewModel.Interests[3].Label, fixture.ViewModel.PreferencesSummary);
    }

    [Fact]
    public async Task Offline_restart_displays_restored_duration_and_range_even_without_options_refresh()
    {
        using var fixture = await Fixture.CreateAsync();
        await fixture.Store.SaveAsync(fixture.Session.UserId, fixture.Trip,
            new(fixture.Options(), null, null, [], SelectedDate: Start, DayCount: 3, Preferences: new("balanced", "medium", [])));
        Connectivity.Current.NetworkAccess = NetworkAccess.None;

        await fixture.ViewModel.InitializeAsync(null);

        Assert.True(fixture.ViewModel.Durations.Single(item => item.Count == 3).IsSelected);
        Assert.Equal($"{Start.ToDateTime(TimeOnly.MinValue):d MMM} — {Start.AddDays(2).ToDateTime(TimeOnly.MinValue):d MMM}", fixture.ViewModel.RangeSummary);
        Assert.Equal(0, fixture.HttpRequests);
    }

    [Fact]
    public async Task Explicit_different_date_starts_a_new_intent_instead_of_replaying_previous_day()
    {
        using var fixture = await Fixture.CreateAsync();
        fixture.Generate = (_, _, _) => throw new OperationCanceledException("Response lost");
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        var original = Assert.Single(fixture.GenerationRequests);
        fixture.Generate = (request, _, _) => Task.FromResult(Proposal(request));
        var restarted = fixture.NewViewModel();

        await restarted.InitializeAsync(Start.AddDays(1));
        await restarted.GenerateCommand.ExecuteAsync(null);

        Assert.Equal(Start.AddDays(1), fixture.GenerationRequests[1].StartDate);
        Assert.NotEqual(original.OperationId, fixture.GenerationRequests[1].OperationId);
    }

    [Fact]
    public async Task Saving_a_proposal_publishes_all_confirmed_days_as_one_schedule_revision()
    {
        using var fixture = await Fixture.CreateAsync();
        fixture.SetSchedule([Item(Start, "Tokyo")]);
        var first = Item(Start, "Tokyo");
        var later = Item(Start.AddDays(2), "Kyoto");
        fixture.Apply = (request, _, _) => Task.FromResult(new DayPlanApplyResponse(
            true, "Saved", request.TripId, 6, [first, later]));
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);

        var receipt = Assert.Single(fixture.Bootstrap.Confirmations);
        Assert.Equal(fixture.Sessions.ContextVersion, receipt.Version);
        Assert.Equal(6, receipt.Revision);
        var delta = Assert.Single(fixture.Bootstrap.Updates);
        Assert.Equal(6, delta.Revision);
        Assert.Equal(new[] { first.Id, later.Id }, delta.Items.Select(item => item.Id));
        Assert.Equal(0, fixture.Bootstrap.InvalidationCount);
        Assert.Equal(1, fixture.Today.Invalidations);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(7)]
    public async Task Replayed_receipt_does_not_replace_a_newer_schedule_or_reduce_its_revision(int cachedRevision)
    {
        using var fixture = await Fixture.CreateAsync();
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        fixture.Apply = (_, _, _) => throw new OperationCanceledException("Response lost");
        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);

        fixture.Revision = cachedRevision;
        fixture.SetSchedule([Item(Start, "Tokyo")]);
        fixture.Revision = 7;
        var restarted = fixture.NewViewModel();
        await restarted.InitializeAsync(null);
        fixture.Apply = (request, _, _) => Task.FromResult(new DayPlanApplyResponse(
            true, "Saved", request.TripId, 6, [Item(Start, "Kyoto")]));
        await restarted.ApplyCommand.ExecuteAsync(null);

        Assert.True(restarted.Stale);
        Assert.Equal(DayPlannerViewModel.Text("PlannerExistingPlan"), restarted.ExistingPlansSummary);
        Assert.Empty(fixture.Bootstrap.Updates);
        Assert.Equal(7, Assert.Single(fixture.Bootstrap.Confirmations).Revision);
        Assert.Equal(1, fixture.Today.Invalidations);
        var draft = await fixture.Store.ReadAsync(fixture.Session.UserId, fixture.Trip);
        Assert.Null(draft!.PendingApplication);
        Assert.Equal(6, draft.AppliedRevision);
        Assert.Equal(7, draft.Options!.Revision);
    }

    [Fact]
    public async Task Late_confirmation_after_sign_out_cannot_update_another_session()
    {
        using var fixture = await Fixture.CreateAsync();
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        fixture.Apply = (request, _, _) =>
        {
            fixture.Sessions.Clear();
            return Task.FromResult(new DayPlanApplyResponse(true, "Saved", request.TripId, 6, [Item(Start, "Tokyo")]));
        };
        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);

        Assert.Empty(fixture.Bootstrap.Confirmations);
        Assert.Empty(fixture.Bootstrap.Updates);
        Assert.Equal(0, fixture.Today.Invalidations);
        Assert.DoesNotContain(fixture.ViewModel.Days.SelectMany(day => day), row => row.IsSaved);
    }

    [Theory]
    [InlineData("expired", "generate")]
    [InlineData("expired", "replace")]
    [InlineData("expired", "apply")]
    [InlineData("read-only", "generate")]
    [InlineData("read-only", "replace")]
    [InlineData("read-only", "apply")]
    [InlineData("capability", "generate")]
    [InlineData("capability", "replace")]
    [InlineData("capability", "apply")]
    public async Task Open_proposal_cannot_send_a_mutation_after_losing_edit_access(string denial, string action)
    {
        using var fixture = await Fixture.CreateAsync(paid: true);
        await GenerateForReplacementAsync(fixture);
        var planner = fixture.ViewModel;
        var row = planner.Days[0][0];
        Assert.True(planner.CanGenerate);
        Assert.True(planner.CanApply);
        Assert.True(row.CanReplaceRow);
        var sent = fixture.HttpRequests;

        fixture.WithdrawEditing(denial);
        // Exercise the command even if the UI has already disabled its button.
        await (action switch
        {
            "generate" => planner.GenerateCommand.ExecuteAsync(null),
            "replace" => planner.ReplaceStopCommand.ExecuteAsync(row),
            "apply" => planner.ApplyCommand.ExecuteAsync(null),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        });

        Assert.Equal(sent, fixture.HttpRequests);
        Assert.False(planner.CanGenerate);
        Assert.False(planner.CanApply);
        Assert.DoesNotContain(planner.Days.SelectMany(day => day), stop => stop.CanReplaceRow || stop.IsSaved);
        var draft = await fixture.Store.ReadAsync(fixture.Session.UserId, fixture.Trip);
        Assert.Null(draft?.PendingApplication);
        Assert.Null(draft?.PendingReplacement);
    }

    [Fact]
    public async Task Permission_change_refreshes_an_open_proposal_without_waiting_for_a_tap()
    {
        using var fixture = await Fixture.CreateAsync();
        await GenerateForReplacementAsync(fixture);
        var planner = fixture.ViewModel;
        var sent = fixture.HttpRequests;
        fixture.WithdrawEditing("capability");
        planner.NotifyAccessState();

        Assert.False(planner.CanGenerate);
        Assert.False(planner.CanApply);
        Assert.False(planner.CanSelect);
        Assert.True(planner.HasApplyBlockedReason);
        Assert.All(planner.Days.SelectMany(day => day), row =>
        {
            Assert.False(row.CanReplaceRow);
            Assert.False(row.CanSelectRow);
        });
        Assert.Equal(sent, fixture.HttpRequests);

        // A new permission alone must not resurrect stale options.
        fixture.Sessions.ApplyCapabilities(fixture.Session.Capabilities!);
        planner.NotifyAccessState();
        Assert.False(planner.CanApply);
        await planner.RefreshAsync();
        Assert.True(planner.CanApply);
        Assert.True(planner.CanGenerate);
    }

    [Fact]
    public async Task Reopening_a_draft_does_not_authorize_edits_if_options_cannot_be_checked()
    {
        using var fixture = await Fixture.CreateAsync();
        await GenerateForReplacementAsync(fixture);
        fixture.WithdrawEditing("capability");
        fixture.ViewModel.NotifyAccessState();
        await fixture.ViewModel.SaveDraftAsync();
        fixture.Sessions.ApplyCapabilities(fixture.Session.Capabilities!);
        fixture.OptionsUnavailable = true;

        var reopened = fixture.NewViewModel();
        await reopened.InitializeAsync(null);
        Assert.True(reopened.HasProposal);
        Assert.True(reopened.ShowRetry);
        Assert.False(reopened.CanApply);
        Assert.False(reopened.CanGenerate);
        await reopened.ApplyCommand.ExecuteAsync(null);
        Assert.Empty(fixture.ApplicationRequests);

        fixture.OptionsUnavailable = false;
        await reopened.RefreshAsync();
        Assert.True(reopened.CanApply);
        await reopened.ApplyCommand.ExecuteAsync(null);
        Assert.Single(fixture.ApplicationRequests);
    }

    [Fact]
    public async Task Bare_unauthorized_response_expires_the_current_session_and_stops_repeated_sends()
    {
        using var fixture = await Fixture.CreateAsync();
        await GenerateForReplacementAsync(fixture);
        fixture.RejectApply = HttpStatusCode.Unauthorized;
        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);
        Assert.False(fixture.Sessions.HasKnownValidAccess);
        Assert.Equal(DayPlannerViewModel.Text("SetupSessionExpired"), fixture.ViewModel.ErrorMessage);
        Assert.False(fixture.ViewModel.CanApply);
        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);
        Assert.Single(fixture.ApplicationRequests);
        Assert.Empty(fixture.Bootstrap.Confirmations);
    }

    [Fact]
    public async Task Late_unauthorized_response_cannot_expire_the_next_session()
    {
        using var fixture = await Fixture.CreateAsync();
        await GenerateForReplacementAsync(fixture);
        var next = fixture.Session with { UserId = Guid.NewGuid(), TripId = Guid.NewGuid() };
        fixture.Apply = async (_, _, _) =>
        {
            await fixture.Sessions.SaveAsync(next);
            throw new DayPlanApiException(HttpStatusCode.Unauthorized, "unavailable", null);
        };
        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);
        Assert.Single(fixture.ApplicationRequests);
        Assert.Equal(next.UserId, fixture.Sessions.CurrentUserId);
        Assert.True(fixture.Sessions.CanEditItinerary);
        Assert.False(fixture.ViewModel.CanApply);
        Assert.Empty(fixture.Bootstrap.Confirmations);
    }

    [Theory]
    [InlineData(true, "upgrade")]
    [InlineData(true, null)]
    [InlineData(false, "upgrade")]
    public async Task Forbidden_save_stops_resends_until_new_options_allow_editing(bool paid, string? code)
    {
        using var fixture = await Fixture.CreateAsync(paid: paid);
        await GenerateForReplacementAsync(fixture);
        var planner = fixture.ViewModel;
        planner.Days[0][1].IsSelected = false;
        fixture.RejectApply = HttpStatusCode.Forbidden;
        fixture.ApplyErrorCode = code;
        await planner.ApplyCommand.ExecuteAsync(null);
        var first = Assert.Single(fixture.ApplicationRequests);
        Assert.Equal(planner.Days[0][0].Value.Id, Assert.Single(first.SelectedStopIds));

        // Returning from the pass screen only refreshes local state.
        planner.NotifyAccessState();
        planner.NotifyNetworkState();
        Assert.False(planner.CanApply);
        Assert.True(planner.ShowRetry);
        Assert.True(fixture.Sessions.HasKnownValidAccess);
        await planner.ApplyCommand.ExecuteAsync(null);
        Assert.Single(fixture.ApplicationRequests);
        Assert.Equal(code == "upgrade" ? 1 : 0, Shell.Current.Navigations.Count(n => n.Route == "pass"));

        fixture.OptionsUnavailable = true;
        var reopened = fixture.NewViewModel();
        await reopened.InitializeAsync(null);
        Assert.True(reopened.HasProposal);
        Assert.False(reopened.CanApply);
        await reopened.ApplyCommand.ExecuteAsync(null);
        Assert.Single(fixture.ApplicationRequests);

        fixture.OptionsUnavailable = false;
        fixture.OptionsEnabled = false;
        await reopened.RefreshAsync();
        Assert.False(reopened.CanApply);
        Assert.True(reopened.ShowRetry);
        Assert.NotEqual(reopened.SelectionNotice, reopened.StatusMessage);
        await reopened.ApplyCommand.ExecuteAsync(null);
        Assert.Single(fixture.ApplicationRequests);
        Assert.Empty(fixture.Bootstrap.Confirmations);

        fixture.OptionsEnabled = true;
        fixture.RejectApply = null;
        await reopened.RefreshAsync();
        Assert.True(reopened.CanApply);
        Assert.NotEqual(reopened.SelectionNotice, reopened.StatusMessage);
        await reopened.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(2, fixture.ApplicationRequests.Count);
        Assert.Equal(first.MutationId, fixture.ApplicationRequests[1].MutationId);
        Assert.Equal(first.SelectedStopIds, fixture.ApplicationRequests[1].SelectedStopIds);
        Assert.Single(fixture.Bootstrap.Confirmations);
    }

    [Fact]
    public async Task Upgrade_after_lost_ack_keeps_the_same_mutation_for_authorized_replay()
    {
        using var fixture = await Fixture.CreateAsync(paid: true);
        await GenerateForReplacementAsync(fixture);
        fixture.Apply = (_, _, _) => throw new HttpRequestException("Acknowledgement lost");
        var planner = fixture.ViewModel;
        await planner.ApplyCommand.ExecuteAsync(null);
        var first = Assert.Single(fixture.ApplicationRequests);
        fixture.RejectApply = HttpStatusCode.Forbidden;
        fixture.ApplyErrorCode = "upgrade";
        await planner.ApplyCommand.ExecuteAsync(null);
        await planner.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(2, fixture.ApplicationRequests.Count);
        Assert.Single(Shell.Current.Navigations, n => n.Route == "pass");

        fixture.Revision = 6;
        fixture.RejectApply = null;
        fixture.Apply = (request, _, _) => Task.FromResult(new DayPlanApplyResponse(true, "Saved", request.TripId, 6, []));
        await planner.RefreshAsync();
        await planner.ApplyCommand.ExecuteAsync(null);

        Assert.Equal(3, fixture.ApplicationRequests.Count);
        Assert.All(fixture.ApplicationRequests, request =>
        {
            Assert.Equal(first.MutationId, request.MutationId);
            Assert.Equal(first.ExpectedRevision, request.ExpectedRevision);
            Assert.Equal(first.SelectedStopIds, request.SelectedStopIds);
        });
        Assert.Equal(6, Assert.Single(fixture.Bootstrap.Confirmations).Revision);
    }

    [Fact]
    public async Task Stale_replacement_cannot_publish_new_cards_when_fresh_options_disable_editing()
    {
        using var fixture = await Fixture.CreateAsync();
        var original = await GenerateForReplacementAsync(fixture);
        var row = fixture.ViewModel.Days[0][0];
        var changed = Replacement(original, row.Value.Id).Proposal;
        fixture.Replace = (_, _, _) => throw new DayPlanApiException(HttpStatusCode.Conflict, "stale", "Conflict");
        fixture.Generate = (_, _, _) => Task.FromResult(changed);
        fixture.OptionsEnabled = false;
        await fixture.ViewModel.ReplaceStopCommand.ExecuteAsync(row);
        Assert.Equal(2, fixture.GenerationRequests.Count);
        Assert.Same(row, fixture.ViewModel.Days[0][0]);
        Assert.False(fixture.ViewModel.CanApply);
        Assert.False(fixture.ViewModel.CanGenerate);
        Assert.Equal(row.Value.Id, (await fixture.Store.ReadAsync(fixture.Session.UserId, fixture.Trip))!
            .Proposal!.Days[0].Stops[0].Id);
    }

    [Fact]
    public async Task Paid_trip_reuses_the_original_mutation_only_after_editing_is_authorized_again()
    {
        using var fixture = await Fixture.CreateAsync(paid: true);
        await GenerateForReplacementAsync(fixture);
        fixture.Apply = (_, _, _) => throw new HttpRequestException("Acknowledgement lost");
        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);
        var first = Assert.Single(fixture.ApplicationRequests);
        fixture.WithdrawEditing("read-only");
        var reopened = fixture.NewViewModel();
        await reopened.InitializeAsync(null);
        await reopened.ApplyCommand.ExecuteAsync(null);
        Assert.Single(fixture.ApplicationRequests);
        Assert.Empty(fixture.Bootstrap.Confirmations);

        fixture.Sessions.ApplySyncState(new(fixture.Session.Capabilities!, DateTimeOffset.UtcNow.AddDays(1),
            fixture.Trip, null, null, 1, 6, 1, 1, 1, AccessMode: SessionAccessMode.Builder));
        fixture.Revision = 6;
        await reopened.RefreshAsync();
        fixture.Apply = (request, _, _) => Task.FromResult(new DayPlanApplyResponse(true, "Saved", request.TripId, 6, []));
        await reopened.ApplyCommand.ExecuteAsync(null);

        Assert.Equal(2, fixture.ApplicationRequests.Count);
        Assert.Equal(first.MutationId, fixture.ApplicationRequests[1].MutationId);
        Assert.Equal(first.SelectedStopIds, fixture.ApplicationRequests[1].SelectedStopIds);
        Assert.Equal(6, Assert.Single(fixture.Bootstrap.Confirmations).Revision);
        Assert.Null((await fixture.Store.ReadAsync(fixture.Session.UserId, fixture.Trip))!.PendingApplication);
    }

    [Fact]
    public async Task Late_generation_after_expiry_cannot_publish_or_cache_a_proposal()
    {
        using var fixture = await Fixture.CreateAsync();
        await fixture.ViewModel.InitializeAsync(Start);
        fixture.Generate = (request, _, _) =>
        {
            fixture.WithdrawEditing("expired");
            return Task.FromResult(Proposal(request));
        };
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);

        Assert.Single(fixture.GenerationRequests);
        Assert.False(fixture.ViewModel.HasProposal);
        Assert.False(fixture.ViewModel.CanGenerate);
        Assert.False(fixture.ViewModel.CanApply);
        Assert.Null((await fixture.Store.ReadAsync(fixture.Session.UserId, fixture.Trip))?.Proposal);
    }

    [Fact]
    public async Task Late_replacement_after_capability_loss_cannot_replace_the_original_idea()
    {
        using var fixture = await Fixture.CreateAsync();
        var original = await GenerateForReplacementAsync(fixture);
        var row = fixture.ViewModel.Days[0][0];
        var replacement = Replacement(original, row.Value.Id);
        fixture.Replace = (_, _, _) =>
        {
            fixture.WithdrawEditing("capability");
            return Task.FromResult(replacement);
        };
        await fixture.ViewModel.ReplaceStopCommand.ExecuteAsync(row);

        Assert.Single(fixture.ReplacementRequests);
        var replacementId = replacement.Proposal.Days[0].Stops[0].Id;
        Assert.DoesNotContain(fixture.ViewModel.Days.SelectMany(day => day), stop => stop.Value.Id == replacementId);
        Assert.False(fixture.ViewModel.CanApply);
        var draft = await fixture.Store.ReadAsync(fixture.Session.UserId, fixture.Trip);
        Assert.NotEqual(replacementId, draft?.Proposal?.Days[0].Stops[0].Id);
    }

    [Fact]
    public async Task Late_confirmation_after_read_only_switch_cannot_publish_a_schedule_update()
    {
        using var fixture = await Fixture.CreateAsync();
        await GenerateForReplacementAsync(fixture);
        fixture.Apply = (request, _, _) =>
        {
            fixture.WithdrawEditing("read-only");
            return Task.FromResult(new DayPlanApplyResponse(true, "Saved", request.TripId, 6, [Item(Start, "Tokyo")]));
        };
        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);

        Assert.Single(fixture.ApplicationRequests);
        Assert.Empty(fixture.Bootstrap.Confirmations);
        Assert.Empty(fixture.Bootstrap.Updates);
        Assert.Equal(0, fixture.Today.Invalidations);
        Assert.DoesNotContain(fixture.ViewModel.Days.SelectMany(day => day), row => row.IsSaved);
        Assert.False(fixture.ViewModel.CanGenerate);
        Assert.False(fixture.ViewModel.CanApply);
    }

    [Fact]
    public async Task Paid_proposal_updates_the_action_for_zero_one_and_multiple_selected_ideas()
    {
        using var fixture = await Fixture.CreateAsync(paid: true);
        var planner = fixture.ViewModel;
        await planner.InitializeAsync(Start);
        await planner.GenerateCommand.ExecuteAsync(null);
        var day = Assert.Single(planner.Days);
        Assert.Equal(2, planner.SelectedCount);
        Assert.Equal(string.Format(DayPlannerViewModel.Text("PlannerAddIdeas"), 2), planner.ApplyLabel);
        var changed = new List<string?>();
        planner.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        planner.SelectDayCommand.Execute(day);
        Assert.Contains(nameof(planner.SelectedCount), changed);
        Assert.Contains(nameof(planner.ApplyLabel), changed);
        Assert.Equal(0, planner.SelectedCount);
        Assert.False(planner.CanApply);
        await planner.ApplyCommand.ExecuteAsync(null);
        Assert.Empty(fixture.ApplicationRequests);

        day[1].IsSelected = true;
        Assert.Equal(1, planner.SelectedCount);
        Assert.Equal(DayPlannerViewModel.Text("PlannerAddOneIdea"), planner.ApplyLabel);
        Assert.True(planner.CanApply);
        await planner.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(day[1].Value.Id, Assert.Single(Assert.Single(fixture.ApplicationRequests).SelectedStopIds));
        Assert.False(day[0].IsSaved);
        Assert.True(day[1].IsSaved);
    }

    [Fact]
    public async Task Lost_paid_receipt_after_commit_reconciles_the_same_idea_without_duplicating_plans()
    {
        using var fixture = await Fixture.CreateAsync(paid: true);
        var booking = Item(Start, "Kyoto") with
        {
            Title = "Lunch", StartsAt = new(12, 30), PlanningKind = ScheduleItemKind.ConfirmedReservation
        };
        var transfer = Item(Start, "Kyoto") with
        {
            Title = "Train", StartsAt = new(17, 0), TransferDestinationCity = "Osaka"
        };
        fixture.SetSchedule([transfer, booking, booking]);
        var planner = fixture.ViewModel;
        await planner.InitializeAsync(Start);
        await planner.GenerateCommand.ExecuteAsync(null);
        var day = Assert.Single(planner.Days);
        Assert.Collection(day.ExistingPlans.Split('\n'),
            line => { Assert.Contains("12:30", line); Assert.Contains(booking.Title, line); },
            line => Assert.Contains(transfer.Title, line));
        day[1].IsSelected = false;
        var saved = Item(Start, "Kyoto") with
        {
            RecommendationId = day[0].Value.RecommendationId, Title = day[0].Title,
            PlanningKind = ScheduleItemKind.Recommendation, TimePrecision = ItineraryTimePrecision.PeriodOnly
        };
        fixture.Apply = (_, _, _) =>
        {
            // The refreshed schedule already includes the committed mutation.
            fixture.Revision++;
            fixture.SetSchedule([booking, transfer, saved]);
            throw new HttpRequestException("Acknowledgement lost");
        };
        await planner.ApplyCommand.ExecuteAsync(null);
        var first = Assert.Single(fixture.ApplicationRequests);
        Assert.Equal(day[0].Value.Id, Assert.Single(first.SelectedStopIds));
        Assert.Empty(fixture.Bootstrap.Confirmations);
        await planner.RefreshAsync();
        Assert.False(planner.CanSelect);
        Assert.True(planner.CanApply);
        fixture.Apply = (request, _, _) => Task.FromResult(
            new DayPlanApplyResponse(true, "Saved", request.TripId, fixture.Revision, [saved]));
        await planner.ApplyCommand.ExecuteAsync(null);
        await planner.RefreshAsync();

        Assert.Equal(2, fixture.ApplicationRequests.Count);
        var retry = fixture.ApplicationRequests[1];
        Assert.Equal(first.MutationId, retry.MutationId);
        Assert.Equal(first.ExpectedRevision, retry.ExpectedRevision);
        Assert.Equal(first.SelectedStopIds, retry.SelectedStopIds);
        Assert.Equal(saved.Id, Assert.Single(Assert.Single(fixture.Bootstrap.Updates).Items).Id);
        Assert.Equal(fixture.Revision, Assert.Single(fixture.Bootstrap.Confirmations).Revision);
        Assert.True(day[0].IsSaved);
        Assert.False(day[1].IsSaved);
        Assert.Equal(string.Format(DayPlannerViewModel.Text("PlannerExistingPlans"), 3), planner.ExistingPlansSummary);
        Assert.Collection(day.ExistingPlans.Split('\n'),
            line => Assert.Contains(saved.Title, line),
            line => Assert.Contains(booking.Title, line),
            line => Assert.Contains(transfer.Title, line));
    }

    [Fact]
    public async Task Partial_application_advances_revision_for_remaining_selection_and_next_generation()
    {
        using var fixture = await Fixture.CreateAsync();
        fixture.Apply = (request, _, _) => Task.FromResult(new DayPlanApplyResponse(true, "Saved", request.TripId,
            request.ExpectedRevision + 1, []));
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        var rows = fixture.ViewModel.Days.SelectMany(day => day).ToArray();
        rows[1].IsSelected = false;
        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);

        Assert.Equal(5, Assert.Single(fixture.ApplicationRequests).ExpectedRevision);
        Assert.True(rows[0].IsSaved);
        Assert.False(rows[0].CanSelectRow);
        Assert.False(rows[1].IsSaved);
        rows[1].IsSelected = true;
        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(6, fixture.ApplicationRequests[1].ExpectedRevision);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        Assert.Equal(7, fixture.GenerationRequests[1].ExpectedRevision);
        Assert.NotEqual(fixture.GenerationRequests[0].OperationId, fixture.GenerationRequests[1].OperationId);
        Assert.Equal(2, fixture.Bootstrap.InvalidationCount);
        Assert.Equal(2, fixture.Today.Invalidations);
    }

    [Fact]
    public async Task Applying_all_selected_ideas_offers_open_trip_on_the_proposal_first_day()
    {
        using var fixture = await Fixture.CreateAsync();
        await fixture.ViewModel.InitializeAsync(Start.AddDays(1));
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        Assert.False(fixture.ViewModel.ShowOpenTrip);
        Assert.True(fixture.ViewModel.ShowApply);

        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);

        Assert.Equal(0, fixture.ViewModel.SelectedCount);
        Assert.All(fixture.ViewModel.Days.SelectMany(day => day), row => Assert.True(row.IsSaved));
        Assert.True(fixture.ViewModel.ShowOpenTrip);
        Assert.False(fixture.ViewModel.ShowApply);
        await fixture.ViewModel.ViewTripCommand.ExecuteAsync(null);
        var navigation = Shell.Current.Navigations.Last();
        Assert.Equal("//main/schedule", navigation.Route);
        Assert.Equal(Start.AddDays(1), navigation.Parameters["InitialDate"]);
    }

    [Fact]
    public async Task Lost_application_response_survives_refresh_and_restart_then_replays_same_mutation()
    {
        using var fixture = await Fixture.CreateAsync();
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        fixture.Apply = (_, _, _) => throw new OperationCanceledException("Response lost");
        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);
        var original = Assert.Single(fixture.ApplicationRequests);
        Assert.Empty(fixture.Bootstrap.Confirmations);
        fixture.Revision = 6;
        await fixture.ViewModel.RefreshAsync();
        Assert.False(fixture.ViewModel.Stale);
        Assert.False(fixture.ViewModel.CanGenerate);
        Assert.All(fixture.ViewModel.Days.SelectMany(day => day), row => Assert.False(row.CanSelectRow));

        var restarted = fixture.NewViewModel();
        await restarted.InitializeAsync(null);
        fixture.Apply = (request, _, _) => Task.FromResult(new DayPlanApplyResponse(true, "Saved", request.TripId, 6, []));
        await restarted.ApplyCommand.ExecuteAsync(null);

        Assert.Equal(original.MutationId, fixture.ApplicationRequests[1].MutationId);
        Assert.Equal(original.ExpectedRevision, fixture.ApplicationRequests[1].ExpectedRevision);
        Assert.Equal(original.SelectedStopIds, fixture.ApplicationRequests[1].SelectedStopIds);
        Assert.All(restarted.Days.SelectMany(day => day), row => Assert.True(row.IsSaved));
        var draft = await fixture.Store.ReadAsync(fixture.Session.UserId, fixture.Trip);
        Assert.Null(draft!.PendingApplication);
        Assert.Equal(6, draft.AppliedRevision);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Proposal_heading_uses_the_actual_day_and_city_only_when_unambiguous(bool singleCity)
    {
        using var fixture = await Fixture.CreateAsync();
        fixture.Generate = (request, _, _) =>
        {
            var proposal = Proposal(request);
            if (!singleCity) proposal = proposal with { Days = [proposal.Days[0] with { Cities = ["Tokyo", "Osaka"] }] };
            return Task.FromResult(proposal);
        };
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        var expected = singleCity
            ? string.Format(DayPlannerViewModel.Text("KyotoProposalDay"), Start.ToString("dddd"), "Tokyo")
            : DayPlannerViewModel.Text("PlannerResult");
        Assert.Equal(expected, fixture.ViewModel.ResultTitle);
        Assert.Equal(!singleCity, Assert.Single(fixture.ViewModel.Days).ShowDate);
        Assert.False(fixture.ViewModel.ShowEmptyProposal);
        Assert.False(fixture.ViewModel.ShowSelectionNotice);
        Assert.Equal(string.Format(DayPlannerViewModel.Text("KyotoProposalMany"),
            Start.ToString(DayPlannerViewModel.Text("KyotoProposalDate")), 2), fixture.ViewModel.ResultSummary);
    }

    [Fact]
    public async Task Cancelled_generation_cannot_navigate_when_the_server_ignores_cancellation()
    {
        using var fixture = await Fixture.CreateAsync();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var generate = fixture.Generate;
        fixture.Generate = async (request, index, _) =>
        {
            started.SetResult();
            await resume.Task;
            return await generate(request, index, CancellationToken.None);
        };
        await fixture.ViewModel.InitializeAsync(Start);
        var pending = fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        fixture.ViewModel.CancelCommand.Execute(null);
        resume.SetResult();
        await pending;
        Assert.False(fixture.ViewModel.CanCancelOperation);
        Assert.False(fixture.ViewModel.HasProposal);
        Assert.Empty(Shell.Current.Navigations);
    }

    [Fact]
    public async Task Explicit_cancellation_preserves_request_and_reports_cancelled_instead_of_connection_failure()
    {
        using var fixture = await Fixture.CreateAsync();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Generate = async (_, _, ct) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            throw new InvalidOperationException("Unreachable");
        };
        await fixture.ViewModel.InitializeAsync(Start);
        var pending = fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(fixture.ViewModel.IsBusy);
        Assert.True(fixture.ViewModel.CanCancelOperation);
        Assert.NotEmpty(fixture.ViewModel.BusyHeading);
        fixture.ViewModel.CancelCommand.Execute(null);
        await pending;

        Assert.False(fixture.ViewModel.IsBusy);
        Assert.Null(fixture.ViewModel.ErrorMessage);
        Assert.Equal(DayPlannerViewModel.Text("PlannerCancelled"), fixture.ViewModel.StatusMessage);
        Assert.NotNull((await fixture.Store.ReadAsync(fixture.Session.UserId, fixture.Trip))!.Request);
    }

    [Fact]
    public async Task Saved_rows_remain_disabled_after_restart_and_remaining_rows_can_be_selected()
    {
        using var fixture = await Fixture.CreateAsync();
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        fixture.ViewModel.Days[0][1].IsSelected = false;
        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);
        fixture.Revision = 6;
        var restarted = fixture.NewViewModel();
        await restarted.InitializeAsync(null);
        Assert.False(restarted.Stale);
        Assert.False(restarted.Days[0][0].CanSelectRow);
        Assert.True(restarted.Days[0][1].CanSelectRow);
        restarted.SelectDayCommand.Execute(restarted.Days[0]);
        Assert.Equal(1, restarted.SelectedCount);
        Assert.Equal(DayPlannerViewModel.Text("PlannerAddOneIdea"), restarted.ApplyLabel);
        Assert.False(restarted.Days[0][0].IsSelected);
        await restarted.SaveDraftAsync();
    }

    [Fact]
    public async Task Returning_response_is_discarded_when_context_changes_even_if_user_and_trip_are_the_same()
    {
        using var fixture = await Fixture.CreateAsync();
        fixture.Generate = async (request, _, _) =>
        {
            await fixture.Sessions.SaveAsync(fixture.Session);
            return Proposal(request);
        };
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        Assert.False(fixture.ViewModel.HasProposal);
        Assert.Empty(Shell.Current.Navigations);
        Assert.False(fixture.ViewModel.IsBusy);
    }

    [Fact]
    public async Task Partial_proposal_shows_only_dates_with_ideas_or_commitments_and_keeps_the_review_range()
    {
        using var fixture = await Fixture.CreateAsync();
        fixture.SetSchedule([Item(Start.AddDays(3), "Tokyo")]);
        fixture.Generate = (request, _, _) => Task.FromResult(Proposal(request) with
        {
            Days = [new(request.StartDate, ["Tokyo"], [], ["morning"]),
                new(request.StartDate.AddDays(1), ["Tokyo"], Proposal(request).Days[0].Stops, ["night"]),
                new(request.StartDate.AddDays(2), ["Tokyo"], [], ["morning"])]
        });
        await fixture.ViewModel.InitializeAsync(Start.AddDays(1));
        await fixture.ViewModel.SelectDurationCommand.ExecuteAsync(fixture.ViewModel.Durations.Single(item => item.Count == 3));
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        Assert.Collection(fixture.ViewModel.Days,
            day => Assert.False(day.HasContent),
            day => { Assert.True(day.HasContent); Assert.Equal(2, day.Count); },
            day => { Assert.True(day.HasContent); Assert.True(day.IsEmpty); Assert.True(day.HasExistingPlans); });
        Assert.Empty(fixture.ViewModel.EmptyProposalMessage);
        Assert.False(fixture.ViewModel.ShowNewProposal);
        Assert.Equal(2, fixture.ViewModel.SelectedCount);
        Assert.True(fixture.ViewModel.CanApply);
        await fixture.ViewModel.ReviewCommand.ExecuteAsync(null);
        var query = Shell.Current.Navigations.Last().Parameters;
        Assert.Equal(Start.AddDays(1), query["ReviewStartDate"]);
        Assert.Equal(Start.AddDays(3), query["ReviewEndDate"]);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task No_ideas_shows_one_empty_state_and_no_zero_count_action(int count)
    {
        using var fixture = await Fixture.CreateAsync();
        const string message = "Try different interests or dates.";
        fixture.Generate = (request, _, _) => Task.FromResult(Proposal(request) with
        {
            Message = message,
            Days = Enumerable.Range(0, count)
                .Select(index => new DayPlanDayDto(request.StartDate.AddDays(index), ["Tokyo"], [], ["morning"])).ToArray()
        });
        var planner = fixture.ViewModel;
        await planner.InitializeAsync(Start);
        await planner.SelectDurationCommand.ExecuteAsync(planner.Durations.Single(item => item.Count == count));
        await planner.GenerateCommand.ExecuteAsync(null);

        Assert.True(planner.ShowEmptyProposal);
        Assert.Equal(message, planner.EmptyProposalMessage);
        Assert.All(planner.Days, day => Assert.False(day.HasContent));
        Assert.True(planner.ShowNewProposal);
        Assert.False(planner.HasApplyBlockedReason);
        Assert.False(planner.ShowApply);
        Assert.False(planner.CanApply);
        await planner.ApplyCommand.ExecuteAsync(null);
        Assert.Empty(fixture.ApplicationRequests);

        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        planner.NotifyNetworkState();
        Assert.False(planner.ShowNewProposal);
        Assert.Equal(DayPlannerViewModel.Text("PlannerOffline"), planner.ApplyBlockedReason);
    }

    [Fact]
    public async Task Internal_loopback_requires_a_successful_options_read_and_can_retry_with_no_public_network()
    {
        using var fixture = await Fixture.CreateAsync(internalTesting: true, loopback: true);
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        var planner = fixture.ViewModel;
        await planner.InitializeAsync(Start);
        Assert.Equal(1, fixture.HttpRequests);
        Assert.True(planner.CanGenerate);
        await planner.GenerateCommand.ExecuteAsync(null);
        Assert.True(planner.CanApply);

        fixture.OptionsUnavailable = true;
        var restarted = fixture.NewViewModel();
        await restarted.InitializeAsync(null);
        Assert.True(restarted.HasProposal);
        Assert.True(restarted.ShowRetry);
        Assert.False(restarted.CanGenerate);
        Assert.False(restarted.CanApply);
        Assert.Equal(DayPlannerViewModel.Text("PlannerConnectionError"), restarted.ErrorMessage);
        fixture.OptionsUnavailable = false;
        await restarted.RefreshOptionsCommand.ExecuteAsync(null);
        Assert.False(restarted.ShowRetry);
        Assert.True(restarted.CanApply);

        fixture.Apply = (_, _, _) => throw new HttpRequestException("Review API disconnected");
        await restarted.ApplyCommand.ExecuteAsync(null);
        Assert.False(restarted.CanApply);
        Assert.False(restarted.CanDiscard);
        Assert.True(restarted.ShowRetry);
        await restarted.RefreshOptionsCommand.ExecuteAsync(null);
        fixture.Apply = (request, _, _) => Task.FromResult(new DayPlanApplyResponse(true, "Saved", request.TripId, 6, []));
        await restarted.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(2, fixture.ApplicationRequests.Count);
        Assert.Equal(fixture.ApplicationRequests[0].MutationId, fixture.ApplicationRequests[1].MutationId);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Offline_options_probe_requires_both_internal_testing_and_loopback(bool internalTesting, bool loopback)
    {
        using var fixture = await Fixture.CreateAsync(internalTesting, loopback);
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        await fixture.ViewModel.InitializeAsync(Start);
        Assert.Equal(0, fixture.HttpRequests);
        Assert.False(fixture.ViewModel.CanGenerate);
    }

    [Fact]
    public async Task Discard_removes_the_local_proposal_and_keeps_the_range_without_applying_anything()
    {
        using var fixture = await Fixture.CreateAsync();
        var planner = fixture.ViewModel;
        await planner.InitializeAsync(Start);
        await planner.SelectDurationCommand.ExecuteAsync(planner.Durations.Single(d => d.Count == 7));
        await planner.GenerateCommand.ExecuteAsync(null);
        Assert.True(planner.CanDiscard);
        int requests = fixture.HttpRequests;
        await planner.DiscardCommand.ExecuteAsync(null);
        Assert.False(planner.HasProposal);
        Assert.Empty(planner.Days);
        Assert.Equal(requests, fixture.HttpRequests);
        Assert.Empty(fixture.ApplicationRequests);
        var restarted = fixture.NewViewModel();
        await restarted.InitializeAsync(null);
        Assert.False(restarted.HasProposal);
        Assert.False(restarted.CanApply);
        Assert.True(restarted.Durations.Single(d => d.Count == 7).IsSelected);
    }

    [Fact]
    public async Task Offline_restart_retains_cached_proposal_without_network_calls_or_enabling_writes()
    {
        using var fixture = await Fixture.CreateAsync();
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        var requestCount = fixture.HttpRequests;
        Connectivity.Current.NetworkAccess = NetworkAccess.None;
        var restarted = fixture.NewViewModel();
        await restarted.InitializeAsync(null);
        Assert.True(restarted.HasProposal);
        Assert.False(restarted.CanGenerate);
        Assert.False(restarted.CanApply);
        Assert.Equal(requestCount, fixture.HttpRequests);
        await restarted.ContinueProposalCommand.ExecuteAsync(null);
        Assert.Equal(2, Shell.Current.Navigations.Count);
    }

    [Fact]
    public async Task Free_preview_limits_date_window_and_shows_paid_duration_without_sending_generation()
    {
        using var fixture = await Fixture.CreateAsync();
        fixture.TrialAccess = new(true, TrialAccessState.Editing, DateTimeOffset.UtcNow.AddDays(1), null,
            3, 10, "USD", null) { DayImprovementsRemaining = 3 };
        await fixture.ViewModel.InitializeAsync(Start);
        Assert.Equal(Start.AddDays(2), DateOnly.FromDateTime(fixture.ViewModel.MaximumDate));
        Assert.True(fixture.ViewModel.HasQuota);
        Assert.Equal(string.Format(DayPlannerViewModel.Text("PlannerFreeUses"), 3), fixture.ViewModel.Quota);
        Assert.True(fixture.ViewModel.Durations.Single(item => item.Count == 3).Available);
        Assert.False(fixture.ViewModel.Durations.Single(item => item.Count == 5).Available);
        await fixture.ViewModel.SelectDurationCommand.ExecuteAsync(fixture.ViewModel.Durations.Single(item => item.Count == 5));
        Assert.Equal("pass", Assert.Single(Shell.Current.Navigations).Route);
        Assert.Empty(fixture.GenerationRequests);

        fixture.ViewModel.SelectedDate = Start.AddDays(1).ToDateTime(TimeOnly.MinValue);
        Assert.False(fixture.ViewModel.Durations.Single(item => item.Count == 3).Available);
        Assert.True(fixture.ViewModel.Durations.Single(item => item.Count == 1).IsSelected);
    }

    [Theory]
    [InlineData("io")]
    [InlineData("permission")]
    [InlineData("encryption")]
    public async Task Local_save_failure_preserves_preview_and_selection_and_does_not_escape_page_exit(string failure)
    {
        using var fixture = await Fixture.CreateAsync();
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        var selected = fixture.ViewModel.Days.SelectMany(day => day).Where(row => row.IsSelected).Select(row => row.Value.Id).ToArray();
        fixture.Cache.BeforeSave = () => throw failure switch
        {
            "io" => new IOException("Synthetic storage failure"),
            "permission" => new UnauthorizedAccessException("Synthetic storage failure"),
            _ => new System.Security.Cryptography.CryptographicException("Synthetic storage failure")
        };

        await fixture.ViewModel.SaveDraftAsync();

        Assert.Equal(DayPlannerViewModel.Text("PlannerLocalSaveFailed"), fixture.ViewModel.ErrorMessage);
        Assert.True(fixture.ViewModel.HasProposal);
        Assert.Equal(selected, fixture.ViewModel.Days.SelectMany(day => day).Where(row => row.IsSelected).Select(row => row.Value.Id));
        fixture.Cache.BeforeSave = null;
        await fixture.ViewModel.SaveDraftAsync();
        Assert.Equal(selected, (await fixture.Store.ReadAsync(fixture.Session.UserId, fixture.Trip))!.SelectedStopIds);
    }

    [Theory]
    [InlineData("io", false)]
    [InlineData("permission", false)]
    [InlineData("encryption", false)]
    [InlineData("io", true)]
    [InlineData("permission", true)]
    [InlineData("encryption", true)]
    public async Task A_local_failure_after_the_server_response_reports_storage_and_retains_the_operation(string failure, bool applying)
    {
        using var fixture = await Fixture.CreateAsync();
        await fixture.ViewModel.InitializeAsync(Start);
        if (applying) await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        var writes = 0;
        fixture.Cache.BeforeSave = () =>
        {
            if (++writes == 2) throw failure switch
            {
                "io" => new IOException("Synthetic storage failure"),
                "permission" => new UnauthorizedAccessException("Synthetic storage failure"),
                _ => new System.Security.Cryptography.CryptographicException("Synthetic storage failure")
            };
            return Task.CompletedTask;
        };

        if (applying) await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);
        else await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);

        Assert.Equal(DayPlannerViewModel.Text("PlannerLocalSaveFailed"), fixture.ViewModel.ErrorMessage);
        Assert.True(fixture.ViewModel.HasProposal);
        Assert.False(fixture.ViewModel.IsBusy);
        var persisted = await fixture.Store.ReadAsync(fixture.Session.UserId, fixture.Trip);
        Assert.NotNull(persisted!.Request);
        if (applying)
        {
            Assert.All(fixture.ViewModel.Days.SelectMany(day => day), row => Assert.True(row.IsSaved));
            Assert.NotNull(persisted.PendingApplication);
            fixture.Cache.BeforeSave = null;
            fixture.Revision = 6;
            var restarted = fixture.NewViewModel();
            await restarted.InitializeAsync(null);
            await restarted.ApplyCommand.ExecuteAsync(null);
            Assert.Equal(fixture.ApplicationRequests[0].MutationId, fixture.ApplicationRequests[1].MutationId);
            Assert.All(restarted.Days.SelectMany(day => day), row => Assert.True(row.IsSaved));
        }
        else
        {
            Assert.All(fixture.ViewModel.Days.SelectMany(day => day), row => Assert.True(row.IsSelected));
            fixture.Cache.BeforeSave = null;
            await fixture.ViewModel.SaveDraftAsync();
            var restarted = fixture.NewViewModel();
            await restarted.InitializeAsync(null);
            Assert.True(restarted.HasProposal);
            Assert.Equal(fixture.ViewModel.SelectedCount, restarted.SelectedCount);
        }
    }

    [Theory]
    [InlineData("access", HttpStatusCode.Forbidden)]
    [InlineData("stale", HttpStatusCode.Conflict)]
    public async Task Access_and_revision_failures_preserve_the_proposal_and_selected_ids(string code, HttpStatusCode status)
    {
        using var fixture = await Fixture.CreateAsync();
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        fixture.ViewModel.Days[0][1].IsSelected = false;
        var selected = fixture.ViewModel.Days.SelectMany(day => day).Where(row => row.IsSelected).Select(row => row.Value.Id).ToArray();
        fixture.Apply = (_, _, _) => throw new DayPlanApiException(status, code, "Synthetic access or revision conflict");

        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);

        Assert.True(fixture.ViewModel.HasProposal);
        Assert.False(fixture.ViewModel.CanApply);
        Assert.Equal(selected, fixture.ViewModel.Days.SelectMany(day => day).Where(row => row.IsSelected).Select(row => row.Value.Id));
        Assert.All(fixture.ViewModel.Days.SelectMany(day => day), row => Assert.False(row.IsSaved));
        Assert.Equal(selected, (await fixture.Store.ReadAsync(fixture.Session.UserId, fixture.Trip))!.SelectedStopIds);
        Assert.Equal("Synthetic access or revision conflict", fixture.ViewModel.ErrorMessage);
    }

    [Fact]
    public async Task Cancelling_a_save_preserves_its_mutation_and_replays_it_without_changing_selection()
    {
        using var fixture = await Fixture.CreateAsync();
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Apply = async (_, _, ct) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
            throw new InvalidOperationException("Unreachable");
        };
        var pending = fixture.ViewModel.ApplyCommand.ExecuteAsync(null);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(fixture.ViewModel.CanCancelOperation);
        fixture.ViewModel.CancelCommand.Execute(null);
        await pending;

        Assert.Equal(DayPlannerViewModel.Text("PlannerCancelled"), fixture.ViewModel.StatusMessage);
        Assert.Null(fixture.ViewModel.ErrorMessage);
        Assert.False(fixture.ViewModel.CanSelect);
        var original = Assert.Single(fixture.ApplicationRequests);
        fixture.Apply = (request, _, _) => Task.FromResult(new DayPlanApplyResponse(true, "Saved", request.TripId, 6, []));
        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(original.MutationId, fixture.ApplicationRequests[1].MutationId);
        Assert.Equal(original.SelectedStopIds, fixture.ApplicationRequests[1].SelectedStopIds);
        Assert.All(fixture.ViewModel.Days.SelectMany(day => day), row => Assert.True(row.IsSaved));
    }

    [Fact]
    public async Task Configured_range_shows_cities_from_city_days_even_without_saved_plans()
    {
        using var fixture = await Fixture.CreateAsync();
        fixture.CityDays = [new(Start, [" Tokyo "]), new(Start.AddDays(1), ["Tokyo", "Kyoto"]),
            new(Start.AddDays(2), ["kyoto"]), new(Start.AddDays(3), ["Osaka"])];
        fixture.SetSchedule([]);
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.SelectDurationCommand.ExecuteAsync(fixture.ViewModel.Durations.Single(item => item.Count == 3));

        Assert.Equal("Tokyo · Kyoto", fixture.ViewModel.RangeCities);
        Assert.True(fixture.ViewModel.HasRangeCities);
        Assert.False(fixture.ViewModel.HasExistingPlansSummary);
        Assert.Empty(fixture.ViewModel.ExistingPlansSummary);
        fixture.ViewModel.SelectedDate = Start.AddDays(3).ToDateTime(TimeOnly.MinValue);
        Assert.Equal("Osaka", fixture.ViewModel.RangeCities);
    }

    [Fact]
    public async Task Range_context_counts_each_saved_event_once_and_includes_lodging_that_overlaps_it()
    {
        using var fixture = await Fixture.CreateAsync();
        var lodging = Item(Start.AddDays(-1), " Tokyo ", Start.AddDays(1), ReservationType.Lodging);
        var eventItem = Item(Start.AddDays(2), "Kyoto");
        fixture.SetSchedule([lodging, eventItem, eventItem, Item(Start.AddDays(3), "Osaka")]);
        fixture.Generate = (request, _, _) => Task.FromResult(Proposal(request) with
        {
            Days = Enumerable.Range(0, request.DayCount)
                .Select(day => Proposal(request with { StartDate = request.StartDate.AddDays(day) }).Days[0]).ToArray()
        });
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.SelectDurationCommand.ExecuteAsync(fixture.ViewModel.Durations.Single(item => item.Count == 3));
        Assert.Equal("Tokyo · Kyoto", fixture.ViewModel.RangeCities);
        Assert.Equal(string.Format(DayPlannerViewModel.Text("PlannerExistingPlans"), 2), fixture.ViewModel.ExistingPlansSummary);

        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        fixture.ViewModel.SelectedDate = Start.AddDays(3).ToDateTime(TimeOnly.MinValue);
        Assert.Equal(DayPlannerViewModel.Text("PlannerExistingPlan"), fixture.ViewModel.ExistingPlansSummary);
        Assert.Collection(fixture.ViewModel.Days,
            day => Assert.Contains(lodging.Title, day.ExistingPlans),
            day => Assert.Contains(lodging.Title, day.ExistingPlans),
            day => Assert.Single(day.ExistingPlans.Split('\n')));
    }

    [Fact]
    public async Task Unknown_or_other_trip_snapshot_does_not_claim_zero_plans_or_expose_its_cities()
    {
        using var fixture = await Fixture.CreateAsync();
        fixture.SetSchedule([Item(Start, "Private city")], Guid.NewGuid());
        await fixture.ViewModel.InitializeAsync(Start);
        Assert.False(fixture.ViewModel.HasExistingPlansSummary);
        Assert.False(fixture.ViewModel.HasRangeCities);
        Assert.Empty(fixture.ViewModel.ExistingPlansSummary);
        Assert.Empty(fixture.ViewModel.Destination);
    }

    [Fact]
    public async Task Saving_updates_range_context_and_an_older_bootstrap_does_not_undo_the_confirmed_count()
    {
        using var fixture = await Fixture.CreateAsync();
        fixture.SetSchedule([]);
        await fixture.ViewModel.InitializeAsync(Start);
        await fixture.ViewModel.GenerateCommand.ExecuteAsync(null);
        fixture.Apply = (request, _, _) => Task.FromResult(new DayPlanApplyResponse(true, "Saved", request.TripId, 6, [Item(Start, "Tokyo")]));
        await fixture.ViewModel.ApplyCommand.ExecuteAsync(null);
        Assert.Equal(DayPlannerViewModel.Text("PlannerExistingPlan"), fixture.ViewModel.ExistingPlansSummary);
        fixture.Revision = 6;
        await fixture.ViewModel.RefreshAsync();
        Assert.Equal(DayPlannerViewModel.Text("PlannerExistingPlan"), fixture.ViewModel.ExistingPlansSummary);
    }

    [Fact]
    public void Idea_row_exposes_its_place_and_hides_a_missing_place()
    {
        var response = Proposal(new(Guid.NewGuid(), 0, Start, 1, Guid.NewGuid()));
        var original = response.Days[0].Stops[0];
        var stop = original with { Place = "Tokyo · 1 Chiyoda", Card = original.Card with { Subtitle = "Morning visit" } };
        var row = new PlannerStopRow(stop, true, () => { });
        Assert.Equal("Tokyo · 1 Chiyoda", row.Place);
        Assert.True(row.HasPlace);
        var missing = new PlannerStopRow(stop with { Place = null }, true, () => { });
        Assert.Empty(missing.Place);
        Assert.False(missing.HasPlace);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void Legacy_idea_without_a_place_uses_day_cities_instead_of_the_temporal_subtitle(string? place)
    {
        var response = Proposal(new(Guid.NewGuid(), 0, Start, 1, Guid.NewGuid()));
        var original = response.Days[0].Stops[0];
        var stop = original with { Place = place, Card = original.Card with { Subtitle = "Morning visit" } };
        var group = new PlannerDayGroup(new(Start, ["Tokyo", "Kyoto"], [stop], []), [stop.Id], () => { });
        var row = Assert.Single(group);
        Assert.Equal("Tokyo · Kyoto", row.Place);
        Assert.True(row.HasPlace);
        Assert.True(row.IsSelected);
    }

    private static ScheduleItemDto Item(DateOnly date, string city, DateOnly? endsOn = null, ReservationType type = ReservationType.Event) =>
        new(Guid.NewGuid(), null, type, date, new(10, 0), endsOn, null, "Saved plan", city,
            "Place", "", "", "", null, null, null, null, null, null);

    private static DayPlanResponse Proposal(DayPlanRequest request)
    {
        DayPlanStopDto Stop(string period, string title) => new(Guid.NewGuid(), Guid.NewGuid(), period,
            new TravelCardDto("recommendation", title, "Tokyo", null, null, null, null, null, null,
                [], [], null, null) { IsPeriodOnly = true, PeriodKey = period });
        return new(request.OperationId, request.TripId, request.ExpectedRevision,
            [new(request.StartDate, ["Tokyo"], [Stop("morning", "Garden"), Stop("afternoon", "Museum")], [])], "Ideas");
    }

    private sealed class Fixture : IDisposable
    {
        private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
        { Converters = { new JsonStringEnumConverter() } };
        public AuthSessionService Sessions { get; } = new();
        public AuthSessionDto Session { get; private set; } = new(Guid.NewGuid(), "planner@example.test", "Planner", false,
            "token", Guid.NewGuid(), AccessMode: SessionAccessMode.FreeMapPreview, ExperienceMode: ExperienceMode.SelfServiceBuilder,
            Capabilities: new(false, false, true, false, false));
        public void WithdrawEditing(string denial)
        {
            var version = Sessions.ContextVersion;
            Assert.True(Sessions.CanEditItinerary);
            if (denial == "expired")
                Sessions.ExpireIfCurrent(version);
            else
                Sessions.ApplySyncState(new(Session.Capabilities! with { CanEditItinerary = denial == "read-only" },
                    DateTimeOffset.UtcNow.AddDays(1), Trip, null, null, 1, Revision, 1, 1, 1,
                    AccessMode: denial == "read-only" ? SessionAccessMode.BuilderReadOnly : Session.AccessMode));
            Assert.Equal(version, Sessions.ContextVersion);
            Assert.Equal(Session.UserId, Sessions.CurrentUserId);
            Assert.Equal(Trip, Sessions.CurrentTripId);
            Assert.False(Sessions.CanEditItinerary);
        }
        public Guid Trip => Session.TripId!.Value;
        public int Revision { get; set; } = 5;
        public TrialAccessStatusDto? TrialAccess { get; set; }
        public IReadOnlyList<DayPlanCityDayDto> CityDays { get; set; } = [];
        public int HttpRequests { get; private set; }
        public List<DayPlanRequest> GenerationRequests { get; } = [];
        public List<DayPlanApplyRequest> ApplicationRequests { get; } = [];
        public List<DayPlanReplaceRequest> ReplacementRequests { get; } = [];
        public Func<DayPlanReplaceRequest, int, CancellationToken, Task<DayPlanReplaceResponse>> Replace { get; set; }
            = (_, _, _) => throw new HttpRequestException("No synthetic replacement configured.");
        public Func<DayPlanRequest, int, CancellationToken, Task<DayPlanResponse>> Generate { get; set; } = (request, _, _) => Task.FromResult(Proposal(request));
        public Func<DayPlanApplyRequest, int, CancellationToken, Task<DayPlanApplyResponse>> Apply { get; set; } = (request, _, _) =>
            Task.FromResult(new DayPlanApplyResponse(true, "Saved", request.TripId, request.ExpectedRevision + 1, []));
        public MobileBootstrapStore Bootstrap { get; } = new();
        public MobileTodayStore Today { get; } = new();
        public OfflineCacheService Cache { get; } = new();
        public DayPlannerStore Store { get; }
        public DayPlannerViewModel ViewModel { get; private set; } = null!;
        private readonly DayPlanClient client;
        private readonly TravelCompanionApiClient api = new();
        public bool OptionsUnavailable { get; set; }
        public bool OptionsEnabled { get; set; } = true;
        public HttpStatusCode? RejectApply { get; set; }
        public string? ApplyErrorCode { get; set; }
        private Fixture(bool internalTesting, bool loopback)
        {
            Store = new(Cache, Sessions);
            client = new(new HttpClient(new Handler(SendAsync))
            {
                BaseAddress = new(loopback ? "http://127.0.0.1:5289/" : "https://example.invalid/")
            }, internalTesting);
        }
        public static async Task<Fixture> CreateAsync(bool internalTesting = false, bool loopback = false, bool paid = false)
        {
            Connectivity.Current.NetworkAccess = NetworkAccess.Internet;
            Shell.Current = new();
            var fixture = new Fixture(internalTesting, loopback);
            if (paid) fixture.Session = fixture.Session with
            {
                AccessMode = SessionAccessMode.Builder,
                Capabilities = fixture.Session.Capabilities! with { CanViewFullMap = true }
            };
            await fixture.Sessions.SaveAsync(fixture.Session);
            fixture.ViewModel = fixture.NewViewModel();
            return fixture;
        }
        public DayPlannerViewModel NewViewModel() => new(Sessions, client, Store, Bootstrap, api, Today,
            new BuilderTripStore(api, Sessions, Cache, new(), NullLogger<BuilderTripStore>.Instance),
            NullLogger<DayPlannerViewModel>.Instance);
        public DayPlanOptionsDto Options() => new(true, Trip, Revision, Start, Start.AddDays(9), [1, 3, 5, 7],
            new(Session.UserId, [], [], "medium", "balanced", ["food"], [], false, 30, true, [], null), TrialAccess) { CityDays = CityDays };
        public void SetSchedule(IReadOnlyList<ScheduleItemDto> items, Guid? trip = null) => Bootstrap.Value = new(DateTimeOffset.UtcNow,
            new(Guid.NewGuid(), "Japan", "japan", "Japan", "", ""),
            new(Session.UserId, Session.Email, Session.DisplayName, [], [], [], []), [], [],
            new(trip ?? Trip, "Planner", "Japan", Start, Start.AddDays(9), items, Revision));
        private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken ct)
        {
            HttpRequests++;
            object result;
            if (message.Method == HttpMethod.Get)
            {
                Assert.Equal("/api/ai/day-plans/options", message.RequestUri!.AbsolutePath);
                if (OptionsUnavailable) throw new HttpRequestException("Review API disconnected");
                result = Options() with { Enabled = OptionsEnabled };
            }
            else if (message.RequestUri!.AbsolutePath.EndsWith("/apply", StringComparison.Ordinal))
            {
                var request = (await message.Content!.ReadFromJsonAsync<DayPlanApplyRequest>(Json, ct))!;
                ApplicationRequests.Add(request);
                if (RejectApply is { } status)
                {
                    var denial = new HttpResponseMessage(status);
                    if (ApplyErrorCode is { } code)
                        denial.Content = JsonContent.Create(new DayPlanErrorDto(code, "Activate your pass"));
                    return denial;
                }
                result = await Apply(request, ApplicationRequests.Count, ct);
            }
            else if (message.RequestUri!.AbsolutePath.EndsWith("/replace", StringComparison.Ordinal))
            {
                var request = (await message.Content!.ReadFromJsonAsync<DayPlanReplaceRequest>(Json, ct))!;
                ReplacementRequests.Add(request);
                result = await Replace(request, ReplacementRequests.Count, ct);
            }
            else
            {
                var request = (await message.Content!.ReadFromJsonAsync<DayPlanRequest>(Json, ct))!;
                GenerationRequests.Add(request);
                result = await Generate(request, GenerationRequests.Count, ct);
            }
            return new(HttpStatusCode.OK) { Content = JsonContent.Create(result, result.GetType(), options: Json) };
        }
        public void Dispose()
        {
            client.Dispose(); Sessions.Clear(); Connectivity.Current.NetworkAccess = NetworkAccess.Internet; Shell.Current = new();
        }
        private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request, ct);
        }
    }
}
