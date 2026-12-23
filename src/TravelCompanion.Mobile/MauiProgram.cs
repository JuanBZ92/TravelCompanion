using Microsoft.Extensions.Logging;
#if ANDROID
using AndroidX.RecyclerView.Widget;
using Microsoft.Maui.Controls.Handlers.Items;
#endif
#if !WINDOWS
using Microsoft.Maui.Controls.Maps;
#endif
using Maui.Biometric;
using TravelCompanion.Mobile.Pages;
using TravelCompanion.Mobile.Services;
using TravelCompanion.Mobile.ViewModels;

namespace TravelCompanion.Mobile;

public static class MauiProgram
{
    public static IServiceProvider Services { get; private set; } = null!;

    public static MauiApp CreateMauiApp()
    {
        ClientDiagnostics.Initialize();
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseBiometricAuthentication()
#if !WINDOWS
            .UseMauiMaps()
#endif
            .ConfigureMauiHandlers(handlers =>
            {
#if ANDROID
                CollectionViewHandler.Mapper.AppendToMapping("TravelCompanionListPerformance", (handler, _) =>
                {
                    if (handler.PlatformView is not RecyclerView recyclerView)
                    {
                        return;
                    }

                    recyclerView.SetItemViewCacheSize(16);
                    recyclerView.SetItemAnimator(null);

                    recyclerView.GetRecycledViewPool()?.SetMaxRecycledViews(0, 32);

                    if (recyclerView.GetLayoutManager() is LinearLayoutManager layoutManager)
                    {
                        layoutManager.ItemPrefetchEnabled = true;
                        layoutManager.InitialPrefetchItemCount = 8;
                    }
                });
#endif
            })
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                fonts.AddFont("Outfit-ExtraLight.ttf", "OutfitExtraLight");
                fonts.AddFont("Outfit-Light.ttf", "OutfitLight");
                fonts.AddFont("Outfit-Regular.ttf", "Outfit");
                fonts.AddFont("Outfit-Medium.ttf", "OutfitMedium");
                fonts.AddFont("Newsreader16pt-Light.ttf", "NewsreaderLight");
                fonts.AddFont("Newsreader16pt-Regular.ttf", "Newsreader");
                fonts.AddFont("Newsreader16pt-Medium.ttf", "NewsreaderMedium");
                fonts.AddFont("Newsreader16pt-Italic.ttf", "NewsreaderItalic");
                fonts.AddFont("ShipporiMincho-Regular.ttf", "ShipporiMincho");
            });

#if !WINDOWS
        // Configure the custom pin property after UseMauiMaps has registered the
        // native map handlers so later framework setup cannot replace the mapper.
        MapPinSelectionStyling.Configure();
#if ANDROID
        Platforms.Android.MapUpdateBatching.Configure();
#endif
#endif

        builder.Logging.AddProvider(new MobileDiagnosticsLoggerProvider());
#if DEBUG
        builder.Logging.SetMinimumLevel(LogLevel.Information);
        builder.Logging.AddDebug();
#else
        if (MobileDiagnosticsSettings.IsEnabled)
        {
            builder.Logging.SetMinimumLevel(LogLevel.Information);
        }
#endif

        var apiBaseUri = ApiEndpointResolver.Resolve();
        var apiHandler = new HttpClientHandler();
#if INTERNAL_TESTING
        if (!apiBaseUri.IsLoopback) throw new InvalidOperationException("Internal tests require a loopback API.");
#endif
#if INTERNAL_TESTING || INTERNAL_BETA || TESTFLIGHT_MAIN
        apiHandler.AllowAutoRedirect = false;
        builder.Services.AddSingleton<IStorePurchaseService, InternalTestStore>();
#else
        builder.Services.AddSingleton<IStorePurchaseService, NativeStorePurchaseService>();
#endif
        builder.Services.AddSingleton(new HttpClient(new DiagnosticHttpHandler(new MobileRetryHandler(apiHandler)))
        {
            BaseAddress = apiBaseUri,
            Timeout = TimeSpan.FromSeconds(20)
        });
        builder.Services.AddSingleton<TravelCompanionApiClient>();
        builder.Services.AddSingleton<DayPlanClient>();
        builder.Services.AddSingleton<DayPlannerStore>();
        builder.Services.AddTransient<DayPlannerViewModel>();
        builder.Services.AddTransient<DayPlanProposalPage>();
        builder.Services.AddSingleton<AuthSessionService>();
        builder.Services.AddSingleton<BiometricUnlockService>();
        builder.Services.AddSingleton<OfflineCacheService>();
        builder.Services.AddSingleton<TripDocumentStore>();
        builder.Services.AddSingleton<TripPreparationOrganizerStore>();
        builder.Services.AddSingleton<ITripDocumentPicker, MauiTripDocumentPicker>();
        builder.Services.AddSingleton<TripDocumentAttachmentService>();
        builder.Services.AddSingleton<JournalStore>();
        builder.Services.AddSingleton<ExpenseStore>();
        builder.Services.AddSingleton<PendingExpenseAction>();
        builder.Services.AddSingleton<ReservationDocumentLinkStore>();
        builder.Services.AddSingleton<OfflineTripPreparationService>();
        builder.Services.AddTransient<TripReviewViewModel>();
        builder.Services.AddTransient<TripReviewPage>();
        builder.Services.AddTransient<TripPreparationViewModel>();
        builder.Services.AddTransient<TripPreparationPage>();
        builder.Services.AddSingleton<FreeMapStore>();
        builder.Services.AddSingleton<MobileBootstrapStore>();
        builder.Services.AddSingleton<MobileDiscoverStore>();
        builder.Services.AddSingleton<MobileTodayStore>();
        builder.Services.AddSingleton<MobileSyncStateStore>();
        builder.Services.AddSingleton<BuilderTripStore>();
        builder.Services.AddSingleton<OfflineMutationQueueService>();
        builder.Services.AddSingleton<ProductAnalyticsQueueService>();
        builder.Services.AddSingleton<PendingStorePurchaseStore>();
        builder.Services.AddSingleton<StorePurchaseRecoveryService>();
        builder.Services.AddSingleton<AnalyticsConsentService>();
        builder.Services.AddSingleton<ProductAnalyticsTracker>();
        builder.Services.AddSingleton<OfflineSyncCoordinator>();
        builder.Services.AddSingleton<FavoritesService>();
        builder.Services.AddSingleton<PendingItineraryActionStore>();
        builder.Services.AddSingleton<SessionLogoutService>();
        builder.Services.AddSingleton<ILocationService, LocationService>();
        builder.Services.AddSingleton(LocalizationResourceManager.Instance);

        builder.Services.AddTransient<LoginViewModel>();
        builder.Services.AddTransient<BiometricUnlockViewModel>();
        builder.Services.AddTransient<ChangePasswordViewModel>();
        builder.Services.AddSingleton<MapViewModel>();
        builder.Services.AddSingleton<ISessionStateResettable>(sp => sp.GetRequiredService<MapViewModel>());
        builder.Services.AddSingleton<FreeMapViewModel>();
        builder.Services.AddSingleton<ISessionStateResettable>(sp => sp.GetRequiredService<FreeMapViewModel>());
        builder.Services.AddSingleton<ScheduleViewModel>();
        builder.Services.AddSingleton<ISessionStateResettable>(sp => sp.GetRequiredService<ScheduleViewModel>());
        builder.Services.AddSingleton<TravelChatViewModel>();
        builder.Services.AddSingleton<ISessionStateResettable>(sp => sp.GetRequiredService<TravelChatViewModel>());
        builder.Services.AddTransient<ScheduleItemDetailViewModel>();
        builder.Services.AddTransient<RecommendationDetailViewModel>();
        builder.Services.AddTransient<BuilderSetupViewModel>();
        builder.Services.AddTransient<ItineraryItemEditorViewModel>();
        builder.Services.AddTransient<PaywallViewModel>();
        builder.Services.AddTransient<AccountViewModel>();
        builder.Services.AddSingleton<DocsViewModel>();
        builder.Services.AddSingleton<JournalViewModel>();
        builder.Services.AddSingleton<ISessionStateResettable>(sp => sp.GetRequiredService<JournalViewModel>());
        builder.Services.AddSingleton<ISessionStateResettable>(sp => sp.GetRequiredService<DocsViewModel>());

        builder.Services.AddTransient<LoginPage>();
        builder.Services.AddTransient<BiometricUnlockPage>();
        builder.Services.AddTransient<ChangePasswordPage>();
        builder.Services.AddSingleton<MapPage>();
        builder.Services.AddSingleton<ExploreViewModel>();
        builder.Services.AddSingleton<ISessionStateResettable>(sp => sp.GetRequiredService<ExploreViewModel>());
        builder.Services.AddSingleton<ReservationReminderService>();
#if INTERNAL_BETA || INTERNAL_TESTING || TESTFLIGHT_MAIN
        builder.Services.AddSingleton<ILocalReservationNotifications, UnsupportedReservationNotifications>();
#elif ANDROID
        builder.Services.AddSingleton<ILocalReservationNotifications, Platforms.Android.ReservationNotifications>();
#elif IOS
        builder.Services.AddSingleton<ILocalReservationNotifications, Platforms.iOS.ReservationNotifications>();
#else
        builder.Services.AddSingleton<ILocalReservationNotifications, UnsupportedReservationNotifications>();
#endif
        builder.Services.AddSingleton<SchedulePage>();
        builder.Services.AddTransient<TravelChatPage>();
        builder.Services.AddTransient<ScheduleItemDetailPage>();
        builder.Services.AddTransient<DocsPage>();
        builder.Services.AddTransient<LogoutPage>();
        builder.Services.AddTransient<RecommendationDetailPage>();
        builder.Services.AddTransient<BuilderSetupPage>();
        builder.Services.AddTransient<ItineraryItemEditorPage>();
        builder.Services.AddTransient<PaywallPage>();
        builder.Services.AddTransient<AccountPage>();

        var app = builder.Build();
        Services = app.Services;

        return app;
    }
}
