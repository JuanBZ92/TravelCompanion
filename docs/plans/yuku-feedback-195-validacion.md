# YUKU · Validación de los 11 lotes

[Plan aprobado](yuku-feedback-195.md) · Base `f1ab8e7` · Rama `codex/yuku-japan-revamp`.

**11 lotes implementados. Validación nativa parcial.** Los dos P0 siguen abiertos para comprobarlos en iPhone. Se corrigieron los flujos de idioma y mapa y se verificaron en Android. Sin informe de cierre ni reproducción en Apple, la causa concreta de ambos reportes de iOS sigue sin confirmar. [Inventario visual por pantalla](yuku-feedback-195-visual.md).

Los 70 criterios se registraron antes de implementar. La columna Código identifica la implementación revisada por archivo o símbolo. Los nombres de pruebas indican clases de xUnit y, tras el punto medio, un prefijo o caso concreto. La prueba cubre la parte indicada de la regla. La navegación y la presentación se acreditan solo donde hay observación nativa. Los nombres de captura llevan extensión `.png` y se separan por binario en el anexo. TalkBack y escala del 150 % excluidos por pedido del usuario.

| Lote | ID | Flujo | Comprobación | Código | Automática | Android | iOS |
| --- | --- | --- | --- | --- | --- | --- | --- |
| L01 | 16.1 | Cuenta · Idioma | Cambiar ES/EN y cancelar sin cerrar la app | AccountPage + AccountViewModel.Preferences, AppShell | AccountPreferencesTests · Language_relabels | f-lang, f-langEn, g-passEs, h-switched, j-english | P0 abierto |
| L01 | 16.2 | Cuenta · Idioma | Persistir idioma y mantener sesión, viaje y día al reanudar | SchedulePage, ScheduleViewModel.Offline, MobileBootstrapStore | TripPreparationViewModelTests · Returning_from_language_change, MobileBootstrapConcurrencyTests | h-beforeSwitch, h-immediate, h-offlineBack, h-resumed. Reinicio en Hoy | P0 abierto |
| L01 | 16.3 | Cuenta · Idioma | Cambiar sin conexión y con o sin viaje en iOS | OfflineCacheService, MobileBootstrapStore.GetCachedTripAsync | OfflineCacheProtectionTests, AccountPreferencesTests · No_trip | Con viaje f-offlineIt, h-offlineBack. Sin viaje j-withoutTrip, j-noTripCancel, j-noTripEs | P0 abierto |
| L02 | 02.1 | Viaje · Mapa | Mostrar mapa y pines con posición válida en iOS | SchedulePage.ShowDayMap, DayMapPanel, Apple/DayMapPinIcons | DayMapTests · Kyoto_day, NearbyNavigationTests | f-mp2late, h-mapLoaded, j-map | P0 abierto |
| L02 | 02.2 | Viaje · Mapa | Resolver día mixto sin perder visitas sin coordenadas | DayMapPanel, DayStop, TripDayOverview | DayMapTests · Missing_or_duplicate_coordinates | Parcial. Datos con y sin posición en días distintos | P0 abierto |
| L02 | 02.3 | Viaje · Mapa | Abrir con solo hotel o sin planes y permitir búsqueda | DayMapPanel, SchedulePage.OpenNearbyAsync | DayMapTests · Empty_map y Fallback, NearbyNavigationTests | f-mp1, h-day3, h-empty, j-newMap | P0 abierto |
| L02 | 02.4 | Viaje · Mapa | Cambiar día y reanudar sin marcadores obsoletos | SchedulePage.OnAppearing, DayMapPanel.Reframe | NearbyNavigationTests · Camera_never_retains | f-mp2resume, h-resumed, h-day3 | P0 abierto |
| L02 | 02.5 | Viaje · Mapa | Gestionar fallo y reintentar sin pantalla vacía | DayMapPanel, DayNearbySheet.LoadAsync | DayMapTests · Fallback. Revisión de reintento | Estado alternativo f-mp1. Sin inducir caída del motor | P0 abierto |
| L03 | 11.1 | Asistente | Control web independiente apagado inicialmente | MobileFeatureSettings, Admin/MobileFeatures, AuthDtos | MobileSyncStateEndpointTests, TripExtrasTests | Configuración por defecto f-menu2. Admin sin prueba web | Pendiente |
| L03 | 11.2 | Asistente | Retirar accesos y rutas del chat incluso por enlaces | AppShell, SchedulePage, MapPage, TravelChatPage, ScheduleItemDetailPage | NearbyNavigationTests · Disabled_assistant, ScheduleShortcutTests | f-menu2, h-menu. Enlaces solo código | Pendiente |
| L03 | 11.3 | Asistente | Mantener planificación independiente y respetar revocación | TripExtras, ScheduleViewModel.Shortcuts, ImproveDayPage | TripExtrasTests · Assistant_and_journal, ScheduleShortcutTests | g-plan, g-proposal con chat apagado | Pendiente |
| L03 | 12.1 | Diario y Gastos | Control independiente del Diario apagado inicialmente | MobileFeatureSettings, Admin/MobileFeatures, TripExtras | MobileSyncStateEndpointTests, TripExtrasTests | Estado inicial f-expensesDay | Pendiente |
| L03 | 12.2 | Diario y Gastos | Abrir Gastos en la tercera pestaña sin Recuerdos | AppShell.ApplyJournalTab, JournalPage, JournalViewModel | TripExtrasTests, ExpenseSummaryTests | f-expensesDay, f-expensesNight, h-expenses | Pendiente |
| L03 | 12.3 | Diario y Gastos | Preservar acceso desde Viaje y Reservas y datos anteriores | JournalScopedPage, TripSearchPage, ScheduleItemDetailPage | ReservationPresentationTests · Stay_without, ExpenseStoreTests | f-expenseFromBooking, f-fromBookingReturn, h-tripSearch y j-freeEdit desde Viaje. Sin ciclo de reactivación | Pendiente |
| L04 | 13.1 | Actividad vinculada | Mostrar pasado, presente y futuro con fecha y título | ExpenseActivitySelection.Sources, ExpenseActivityPicker en ExpenseEditorPage | DayConfirmationAndExpenseSelectionTests · Picker y ActivityPicker | f-links, f-offlineLink, j-linkNight. Pasado cubierto por prueba | Pendiente |
| L04 | 13.2 | Actividad vinculada | Buscar y desvincular sin alterar fecha contable | ExpenseEditorPage, ExpensesPanel | DayConfirmationAndExpenseSelectionTests, ExpenseSummaryTests · Selected_day | f-linkFind, f-linked, f-unlink, f-expensesDay | Pendiente |
| L04 | 13.3 | Actividad vinculada | Aislar por cuenta y viaje al cambiar de contexto | ExpenseActivitySelection, ExpenseStore y ExpenseService | ExpenseStoreTests · SessionChange, ExpenseServiceTests · IsolatesTrips | Cambio Free a Pase h-expenses. Concurrencia solo pruebas | Pendiente |
| L04 | 14.1 | Editor de gasto | Eliminar sin superposición con teclado y al volver | ExpenseEditorPage, EditorialUi.CloseHeader | ExpenseContrastTests y revisión de disposición | j-editNight, j-keyboard, j-cancel, j-deleted | Pendiente |
| L04 | 14.2 | Editor de gasto | Cancelar, confirmar una vez y recuperar de un error | ExpenseEditorPage, ExpenseStore, ExpenseService | ExpenseStoreTests, ExpenseServiceTests · DeletingReservation, PostgresExpenseTests | j-deleteNight, j-cancel y j-deleted. Error de borrado sin inducir en UI | Pendiente |
| L05 | 01.1 | Crear viaje · Destino | Buscar por ciudad, pueblo y distrito sin opciones vacías | BuilderSetupPage, BuilderSetupViewModel.Destinations, CatalogSearch | BuilderSetupViewModelTests · Destinations y Catalog_rechecks, CatalogSearchTests | f-destNight, f-destZero, g-paidDestination | Pendiente |
| L05 | 01.2 | Crear viaje · Destino | En Free exigir una gratuita en la propia localidad o zona | BuilderSetupViewModel.Destinations, BuilderTripService | BuilderSetupViewModelTests · Destinations, FreeBuilderTrialTests | j-freeAllowed y j-excluded excluyen Osaka. Sin coincidencias f-destZero | Pendiente |
| L05 | 01.3 | Crear viaje · Destino | En Pase incluir los destinos con contenido autorizado | BuilderSetupViewModel.Destinations, BuilderTripService | BuilderSetupViewModelTests · Destinations y Catalog_rechecks | g-paidDestination incluye Osaka con Pase | Pendiente |
| L05 | 01.4 | Crear viaje · Destino | Conservar ciudad del catálogo y distrito al reabrir, con alias | ItineraryBuilderDtos, BuilderTripService · BuilderSegmentsJson, CatalogSearch | CatalogSearchTests · City_aliases, BuilderSetupEndpointTests | j-alias y j-browserSetup para Tokio · Ueno, g-kyoto, g-paidTrip | Pendiente |
| L05 | 01.5 | Crear viaje · Destino | Cambiar permisos y gestionar datos en caché, fallo y reintento | BuilderSetupViewModel.Destinations, AuthSessionService | BuilderSetupViewModelTests · Empty_cache y Catalog_rechecks | j-freeBack, j-freeMenu y j-lockAfterPass tras cerrar Pase. Catálogo vacío solo pruebas | Pendiente |
| L05 | 04.1 | Hotel y Reservas | Crear automáticamente una estadía por tramo reservado | BuilderTripService, BuilderSetupStays, DocsPage | BuilderSetupEndpointTests · Builder_stays, FreeBuilderTrialTests | f-hotel, g-paidTrip, j-bookingManual | Pendiente |
| L05 | 04.2 | Hotel y Reservas | Agrupar noches y respetar salida, cambio de base y regreso | BuilderSetupStays, TripDayOverview.HotelBase | BuilderSetupEndpointTests · Builder_stays, TripSearchAndOverviewTests | f-hotel del 24 al 30. Traslados solo pruebas | Pendiente |
| L05 | 04.3 | Hotel y Reservas | Editar y quitar sin duplicar al reintentar ni borrar reservas ajenas | BuilderSetupStays, BuilderTripService | BuilderSetupEndpointTests · Builder_stays, FreeBuilderTrialTests | k-changed, k-booking. Reintento solo pruebas | Pendiente |
| L05 | 04.4 | Hotel y Reservas | Ver fechas en ambos modos de armado | DocsPage, ScheduleItemDetailPage, YukuTripSyncService | ReservationPresentationTests, YukuTripEndpointTests salvo exportación privada | Viaje propio f-reservas, f-hotel. Administrado sin recorrido nativo | Pendiente |
| L05 | 04.5 | Hotel y Reservas | Guardar check-in opcional y distinguir hora real | BuilderSetupPage y ViewModel, BuilderSetupStays, TripWorkbookImportService | BuilderSetupViewModelTests · Hotel_check_in, ReservationReminderEndpointTests | f-hotel, g-editHotel, g-hint, g-clock, g-clockDay | Pendiente |
| L06 | 03.1 | Ir al hotel | Generar ruta con nombre e ID de Google | GoogleMapsLauncher, RouteDirectionsUri.ForHotel, ScheduleItemDetailViewModel | NearbyNavigationTests · Internal_stay, ScheduleItemDetailTests · Booking_directions, DayRouteTests | Entrega externa sintética. ID real sin comprobar | Pendiente |
| L06 | 03.2 | Ir al hotel | Resolver ID interno o usar nombre y dirección | RouteDirectionsUri.HotelDirections, TripDayOverview, BuilderTripStore.MatchingSetup, ScheduleViewModel | NearbyNavigationTests · Missing_or_internal y Internal_stay, TripAppearanceTests, ScheduleItemDetailTests | n-stay, n-mapsDestination. Resolución del ID solo pruebas | Pendiente |
| L06 | 03.3 | Ir al hotel | Volver desde aplicación externa o navegador sin perder contexto | ScheduleViewModel, GoogleMapsLauncher | NearbyNavigationTests · Directions_keep y Late_handoff | n-mapsDestination, n-fromMaps, n-chrome y n-fromChrome. Sin aceptar condiciones de Chrome | Pendiente |
| L06 | 09.1 | Salida a Maps | Medir demora hasta lanzamiento y separar tiempo externo | ScheduleViewModel.OpenDirectionsAsync, GoogleMapsLauncher | Diagnóstico directions_handoff_measured | Comparación en anexo. Ruta final sin medición | Pendiente |
| L06 | 09.2 | Salida a Maps | Comparar con y sin GPS y permiso, en frío y caliente | RouteDirectionsUri, ScheduleViewModel | NearbyNavigationTests · Directions_keep | Mismo AVD, tres condiciones, cuatro ensayos por versión | Pendiente |
| L07 | 07a.1 | Agregar visita | Abrir desde ficha del mapa y sugerir días editables | RecommendationDetailPage, VisitTimeSheet, ItineraryItemEditorViewModel.Guide | VisitTimeEditorTests · City_and_explicit_day | g-paidCard, g-paidDates desde Explorar | Pendiente |
| L07 | 07a.2 | Agregar visita | Elegir franja sugerida o partir de la franja de Viaje | SchedulePage.OpenGapAsync, VisitStep.Period y Time | VisitTimeEditorTests, NearbyNavigationTests · Filled_period | g-paidPeriods, g-fromOsaka, f-slotAdd | Pendiente |
| L07 | 07a.3 | Agregar visita | Sugerir horas compatibles con duración y admitir hora propia | DayAgenda, VisitTimeSheet, ItineraryItemEditorViewModel.Guide | ItineraryEditorTimeTests, VisitTimeEditorTests · Changing_a_day | f-repeat, g-fromOsaka, j-manual y j-choose a las 09:10 | Pendiente |
| L07 | 07a.4 | Agregar visita | Respetar historial, acceso Free y agenda sin huecos | VisitTimeSheet, DayAgenda, TravelerItineraryService | VisitTimeEditorTests · Free_revalidates y Elapsed_free_days, NearbyNavigationTests | f-reelect, f-addAgain. Pasado solo pruebas | Pendiente |
| L07 | 07a.5 | Agregar visita | Volver y editar resumen sin perder elecciones | VisitTimeSheet, ItineraryItemEditorViewModel.Guide | VisitTimeEditorTests · Editing_review y Changing_a_day | f-reelect, f-reviewback | Pendiente |
| L07 | 07a.6 | Agregar visita | Cancelar sin escribir y confirmar una vez ante reintento | VisitStep.Review, RecentItineraryAddition, TravelerItineraryService | VisitTimeEditorTests · Only_confirming, PostgresItineraryIdempotencyTests · Two_devices y Lost_acknowledgement | j-confirmed y consulta SQL tras dos toques, j-undo. Pérdida de respuesta solo pruebas | Pendiente |
| L07 | 07b.1 | Horario y reserva | Exigir hora con reserva incluso tras elegir sin hora | VisitStep.Booking, ItineraryItemEditorViewModel, TravelerItineraryService | VisitTimeEditorTests · Guided_visit, ItineraryBuilderServiceTests | f-booking, f-bookingneeds, f-bookingreview | Pendiente |
| L07 | 07b.2 | Horario y reserva | Sin reserva permitir franja sin hora | VisitStep.Booking, ItineraryTimeValidation | VisitTimeEditorTests, ItineraryBuilderServiceTests | g-fromOsaka, g-paidReservation, g-paidReview, g-paidSaved | Pendiente |
| L07 | 07b.3 | Horario y reserva | Combinar dos visitas flexibles y una exacta conservando Agregar | DayAgenda, ScheduleViewModel.Agenda, ItineraryTimeValidation | DayAgendaTests · Flexible_evening, ItineraryBuilderServiceTests | f-twoFlex, f-offlineAgenda con dos flexibles y una a las 16:30 | Pendiente |
| L07 | 07c.1 | Restaurante | Impedir guardado sin fecha en cliente y servidor | ItineraryItemEditorViewModel.Guide y TravelerItineraryService | VisitTimeEditorTests · A_restaurant, ItineraryBuilderServiceTests · Date por defecto | g-paidDates exige día. Solicitud inválida solo pruebas | Pendiente |
| L08 | 08.1 | Avisos | Programar uno a 90 minutos sin ajustes | ReservationReminderPolicy, Reservation.ReminderAtUtc, ItineraryItemEditorPage | ReservationReminderPolicyTests, ReservationReminderEndpointTests | j-bookToggleB y verificación en BD tras j-confirmed | Pendiente |
| L08 | 08.2 | Avisos | Usar solo 30 si se creó tarde y omitir plazos vencidos | ReservationReminderPolicy, TravelNotificationScheduler | ReservationReminderPolicyTests · Choose_once, NotificationWorkerTests | Solo pruebas | Pendiente |
| L08 | 08.3 | Avisos | Evitar duplicación al sincronizar y editar notas | Reservation, NotificationsController, TravelNotificationScheduler | ReservationReminderEndpointTests · Reopening, PostgresReminderTitleTests | Solo pruebas | Pendiente |
| L08 | 08.4 | Avisos | Reprogramar al cambiar horario y cancelar al quitar | BuilderSetupStays, TravelerItineraryService, TravelNotificationScheduler | ReservationReminderEndpointTests · Hotel_with y Admin_trip, NotificationWorkerTests | g-editHotel y eliminación j-undo verificada en BD | Pendiente |
| L08 | 08.5 | Avisos | Respetar zona, permisos, textos ES/EN y check-in opcional | ReservationReminderService, ReservationNotifications, TripWorkbookImportService | SessionLogoutCoordinatorTests · Permission_revoked, ItineraryEditorTimeTests, TripWorkbookImportServiceTests | j-bookToggleB muestra Tokio y zona del AVD. Sin entrega | Pendiente |
| L08 | 08.6 | Avisos | Coordinar aviso local, API y worker sin alterar cambios de ciudad | ReservationReminderService, NotificationsController, TravelNotificationScheduler | NotificationWorkerTests, ReservationReminderPolicyTests, ReservationReminderEndpointTests | j-reminders confirma simulación | Pendiente |
| L09 | 10.1 | Buscar al agregar | Buscar en todo Japón con prioridad a ciudad del día | DayNearby, DayNearbySheet.Search, CatalogSearch | DayRouteTests · Period_prioritizes, BuilderSetupEndpointTests · National_activity | g-paidSearch, g-kyotoFirst, g-paidElse | Pendiente |
| L09 | 10.2 | Buscar al agregar | Permitir distancia, repetición y duración larga en las cuatro franjas | DayNearby, ScheduleViewModel.Nearby, DayAgenda | DayRouteTests · Period_search, NearbyNavigationTests · A_visit_crossing | Repetición f-twoFlex, mañana y tarde con Pase. Otras combinaciones solo código y pruebas | Pendiente |
| L09 | 10.3 | Buscar al agregar | Conservar fecha, ciudad real y base del día | ItineraryItemEditorViewModel.Place, TravelerItineraryService, GooglePlacesService | VisitTimeEditorTests · Retry_loading, GooglePlacesServiceTests · Activity_details, ItineraryBuilderServiceTests | g-paidSaved, g-paidMap, h-tripSearch, j-editor · Osaka en día de Kioto | Pendiente |
| L09 | 10.4 | Buscar al agregar | Priorizar YUKU y consultar Google solo al pedirlo o sin coincidencias | DayNearbySheet.Search, PlacesController, GooglePlacesService | PlaceAutocompleteTests · Paid_activity, BuilderSetupEndpointTests · National_activity | g-paidElse, g-paidError, g-noMatches. Sin Google real | Pendiente |
| L09 | 10.5 | Buscar al agregar | Preservar selección Free en móvil y API sin afectar hoteles | DayNearbySheet.Search, BuilderSetupViewModel, PlacesController, TravelerItineraryService | PlaceAutocompleteTests · Free_activity, FreeBuilderTrialTests y BuilderSetupEndpointTests · Autocomplete_rejects | j-morning, j-lockAfterPass y g-kyotoHotel. Proveedor simulado | Pendiente |
| L09 | 10.6 | Buscar al agregar | Gestionar caché, error, cancelación y resultados tardíos | DayNearbySheet.Search, ItineraryItemEditorViewModel.Place, MobileBootstrapStore | PlaceAutocompleteTests, VisitTimeEditorTests · Retry_loading, NearbyNavigationTests | g-paidError y g-paidRetry conservan YUKU, g-kyotoFirst tras g-noMatches | Pendiente |
| L10 | 05.1 | Marcadores en ambos mapas | Acercar sin cuadro de selección | DayMapPanel.Nearby, ExploreMapPanel, ExploreMapLayout | ExploreMapLayoutTests y DayMapTests | g-passExplore, g-zoom sin menú, f-overlap | Pendiente |
| L10 | 05.2 | Marcadores en ambos mapas | Recorrer fichas superpuestas al máximo deslizando | MapPlaceCards, ExploreMapPanel, DayMapPanel, DayNearbySheet | ExploreMapLayoutTests · Nearby_taps y Zoom_resolves | f-overlapTap y f-overlapSwipe en Viaje. Pendiente coincidentes en Explorar | Pendiente |
| L10 | 05.3 | Marcadores en ambos mapas | Conservar Pase bloqueado, zoom, filtros y día | MapPage, DayNearbySheet, ExplorePlace, DayMapPanel | FreeMapViewModelTests, NearbyNavigationTests | f-lockedNight, f-mapNight, f-overlapSwipe. Caso mixto al deslizar solo código | Pendiente |
| L10 | 06.1 | Recomendaciones | Retirar ordinales de pines, listas y descripciones | ExploreMapPinIcons y DayMapPinIcons de Android y Apple, ExplorePlace, DayNearbySheet | ExploreMapLayoutTests, revisión de etiquetas | g-passExplore, g-zoom, h-empty. Sin lector | Pendiente |
| L10 | 06.2 | Recomendaciones | Mantener el orden de las paradas del itinerario | DayStop, DayMapPanel, DayAgenda | DayMapTests · Agenda_and_map y Missing_or_duplicate | f-overlapTap, f-overlapSwipe, j-map | Pendiente |
| L11 | 15.1 | Toda la app visible | Conciliar rutas, formularios y hojas con Figma y corregir diferencias | EditorialUi y páginas del inventario L11 | Revisión de código y matriz local. Figma actual pendiente | Muestra por vista en anexo visual | Pendiente |
| L11 | 15.2 | Toda la app visible | Revisar Free y Pase de día y noche y modo automático | TripAppearance, recursos Rev y values-night | TripAppearanceTests, DayStripThemeTests, ExpenseContrastTests | g-auto, f-accountDay, f-accountNight, j-review y j-nightReview. Sin transición solar en vivo | Pendiente |
| L11 | 15.3 | Toda la app visible | Revisar ES/EN, teclado, iconos, textos largos y estados de red | EditorialUi.CloseHeader, AppResources, formularios y hojas | ExpenseContrastTests, revisión de XAML y recursos | j-keyboard, j-link, j-linkNight, g-paidError, h-offlineBack. Parcial | Pendiente |
| L11 | 15.4 | Toda la app visible | Registrar evidencias por vista y plataforma | Inventario y manifiesto de capturas | Comprobación de referencias y hashes | Evidencia identificada por pasada. Parcial | Pendiente |
| L11 | RG.1 | Regresión | Ejecutar pruebas específicas y completas de Mobile, API y Shared | Mobile, Api y Shared | Resultados TRX en anexo | No aplica | No aplica |
| L11 | RG.2 | Regresión | Compilar worker y Android Release | Notifications.Worker y TravelCompanion.Mobile | Compilaciones Release en anexo | AVD x64 | No aplica |
| L11 | RG.3 | Regresión | Compilar iOS y separar hardware de simulador | TravelCompanion.Mobile, perfil TestFlight | Compilación administrada de dos destinos. Sin Xcode | No aplica | Nativo pendiente |
| L11 | RG.4 | Regresión | Probar persistencia en PostgreSQL aislado | Migración 20261224115008, TravelCompanionDbContext | PostgreSQL 17, EF y pruebas de integración | No aplica | No aplica |
| L11 | RG.5 | Regresión | Comparar con plan y vincular fuentes y binarios | Fuentes y casos del plan 16 | Manifiestos, comparación final y límites en anexo | Por artefacto | No aplica |

## Resultado de la regresión · 24 de diciembre de 2026

**2.683 aprobadas, 0 fallidas, 1 omitida.** Los totales corresponden a una sola pasada completa por proyecto. No se suman los filtros ni las repeticiones.

| Proyecto | Resultado | Evidencia local |
|---|---|---|
| Mobile, incluidos SyncHarness y LogoutHarness como dependencias | 1.662 de 1.662 | `results/browserMobile.trx` |
| Shared | 138 de 138 | `results/reviewShared.trx` |
| API, incluidos PostgreSQL y el worker | 883 de 884 | `results/reviewApi.trx` |
| Android Release interno 196 · compilación limpia | x64 y ARM64 con 0 errores y 255 avisos XC0025 por arquitectura. Se probó x64 | `android-clean.log`, `arm-clean.log` |
| Worker Release | 0 errores y 0 advertencias | `reviewWorker.log` |
| iOS Release con perfil TestFlight, dispositivo y simulador | Las dos compilaciones administradas terminaron sin errores ni advertencias | `iostf-hotel.log`, `sim-hotel.log` |
| Perfil de TestFlight | Evaluación MSBuild correcta | `testProfileRepeat.log` |
| iOS Release ordinario | Bloqueado por ausencia de `StoreKitBridge.xcframework` en Windows | `iosrelease-standard.log` |

La única omisión es `YukuTripEndpointTests.Local_November_export_preserves_all_visits_and_updates_one_dinner_in_memory`. Requiere una exportación privada ausente. Se ejercitaron importaciones sintéticas. La primera corrida de API falló por seis archivos de referencia fuera de la ruta de artefactos y una expectativa antigua de seis interruptores. Se copiaron los seis JSON originales sin regenerarlos y se actualizó la prueba para incluir Asistente y Diario. La corrida final usa los ocho interruptores. En la primera compilación Android se especificó un único RID para corregir la resolución de artefactos.

**Entorno.** Windows, .NET SDK 10.0.401, paquetes locales, AVD desechable `Yuku_Revamp`, Android 16 API 36 x86_64, 1080 × 2400. Pruebas sobre API de desarrollo con datos sintéticos, PostgreSQL 17.10 local y canal ADB desde el puerto 5289 del AVD al 5294 del host. Sin enviar mensajes, publicar, modificar Figma ni usar el teléfono personal. Se habilitó el PIN local de prueba. Google Maps recibió destinos ficticios. El corte de red de las pruebas desconectó el enlace con la API local, sin desactivar las teselas de Google ni la conexión del sistema.

### Reproducción de la regresión

Comandos de referencia desde la raíz. `$q` apunta al [directorio local de evidencias](G:/YukuRevamp/feedback195). Se omiten las variables privadas de la API. Para las pruebas de PostgreSQL, `TRAVELCOMPANION_TEST_POSTGRES` se definió solo para el clúster descartable de loopback en el puerto 55849. El archivo de configuración de xUnit móvil limita a un hilo y desactiva el paralelismo entre colecciones.

```powershell
$q = 'G:/YukuRevamp/feedback195'
$m = 'src/TravelCompanion.Mobile/TravelCompanion.Mobile.csproj'
$opts = @('--verbosity','minimal','--disable-build-servers','-m:1','-p:BuildInParallel=false',
          '-p:UseSharedCompilation=false',"-p:RestoreSources=$HOME/.nuget/packages")
$trx = @('--results-directory',"$q/results")
$settings = 'G:/YukuRevamp/Temp/r10-regression/sequential.runsettings'
dotnet test tests/TravelCompanion.Mobile.Tests/TravelCompanion.Mobile.Tests.csproj -c Release --artifacts-path "$q/root-Mobile" @opts @trx --settings $settings --logger 'trx;LogFileName=browserMobile.trx'
dotnet test tests/TravelCompanion.Shared.Tests/TravelCompanion.Shared.Tests.csproj -c Release --artifacts-path "$q/root-Shared" @opts @trx --logger 'trx;LogFileName=reviewShared.trx'
$snap = "$q/review-Api/bin/TravelCompanion.Api.Tests/release/Snapshots"
New-Item $snap -ItemType Directory -Force | Out-Null
Copy-Item 'tests/TravelCompanion.Api.Tests/Snapshots/*.json' -Destination $snap
dotnet test tests/TravelCompanion.Api.Tests/TravelCompanion.Api.Tests.csproj -c Release --artifacts-path "$q/review-Api" @opts @trx --logger 'trx;LogFileName=reviewApi.trx'
dotnet build src/TravelCompanion.Notifications.Worker/TravelCompanion.Notifications.Worker.csproj -c Release --artifacts-path "$q/worker" @opts
dotnet build $m -c Release -f net10.0-android -r android-x64 -p:ApplicationVersion=196 -p:TravelCompanionInternalTesting=true -p:TravelCompanionDiagnosticsEnabled=true -p:AndroidPackageFormats=apk --artifacts-path "$q/releaseX64" @opts
dotnet build $m -c Release -f net10.0-android -r android-arm64 -p:ApplicationVersion=196 -p:TravelCompanionInternalTesting=true -p:AndroidPackageFormats=apk --artifacts-path "$q/releaseArm64" @opts
pwsh -NoProfile -File ./scripts/Test-TestFlightProfile.ps1
foreach ($rid in 'ios-arm64','iossimulator-x64') {
    $out = if ($rid -eq 'ios-arm64') { "$q/iostf" } else { "$q/iossim" }
    $ios = @('--artifacts-path',$out,'-p:Configuration=Release','-p:NuGetAudit=false',
             '-p:TravelCompanionTestFlightBuild=70',"-p:RestoreSources=$HOME/.nuget/packages",
             '--disable-build-servers','--verbosity','minimal')
    dotnet restore $m --no-dependencies -p:TargetFramework=net10.0-ios -r $rid @ios
    dotnet restore src/TravelCompanion.Shared/TravelCompanion.Shared.csproj @ios
    dotnet build $m -c Release -f net10.0-ios --no-restore -t:Compile -p:RuntimeIdentifier=$rid @ios
}
```

Para el perfil iOS ordinario se repitió el comando de dispositivo sin la propiedad de TestFlight, con `-p:_TestFlightFile=$q/not-testflight.user` para excluir la configuración local de pruebas. No se sustituyó el framework de Apple por una biblioteca ficticia. Ningún comando archivó, firmó o subió una IPA.

Pruebas dirigidas con `dotnet test` y `--filter` antes de cada ampliación. Incluyen 73 casos con `FullyQualifiedName~TripPreparationViewModelTests|FullyQualifiedName~AccountPreferencesTests`, 57 con `FullyQualifiedName~TripAppearanceTests|FullyQualifiedName~ScheduleItemDetailTests|FullyQualifiedName~NearbyNavigationTests` y 37 de API sobre avisos y zona del viaje. Ver `langCheck.log`, `refineHotel.log`, `reservas/zone2.log`, `map/map-final.log` y `map/review-final.log`. Las pasadas completas sustituyen a las parciales como evidencia de regresión.

### Qué se verificó en el recorrido real

- **Idioma y mapa.** El selector de Cuenta aplica un cambio por elección. Se quitaron el refresco redundante y la presentación de una segunda hoja para elegir idioma. Ante un cambio de idioma sin API se recupera solo la agenda del mismo usuario y viaje, sin importar permisos ni catálogo del otro idioma. Se preservó el día seleccionado al regresar a Viaje. Tras terminar el proceso se recuperaron idioma, sesión Free y viaje. El inicio en frío abrió Hoy y el día anterior de la prueba se volvió a seleccionar. El mapa espera medidas útiles para encuadrar, conserva la lista y puede recurrir al hotel o al centro de la ciudad. El día sin visitas pasó a recomendaciones con dos opciones Free y 65 en el ejemplo de Kioto con Pase.
- **Destinos y permisos.** Free en una instalación limpia, sin viaje y sin API durante el cambio de idioma, pasó de EN a ES tras cancelar una primera vez. Al reconectar, «Tokyo» encontró Tokio, Marunouchi y Ueno. Osaka, con cero recomendaciones gratuitas en estos datos, quedó fuera tanto del listado como de la búsqueda. Explorar conservó sus candados. Con Pase aparecieron Osaka, Namba y Umeda. Los nombres de distrito dependen de la localidad y el barrio identificables en el catálogo, con prefectura cuando está disponible. Un lugar sin barrio reconocido no habilita por sí solo un distrito. Al volver del Pase a la prueba Free expirada se recuperó la agenda de Tokio sin permiso de edición ni detalle de los lugares bloqueados.
- **Alta y confirmación.** En Free, después de elegir las 09:10 manualmente y marcar reserva, dos toques sobre «Confirmar» dejaron una visita. En la base de prueba se contó una fila de precisión exacta con inicio el 25/12 a las 09:10 y `ReminderAtUtc` convertido a las 07:40 de Tokio. «Deshacer» dejó cero filas para esa fecha y hora y volvió «Mañana libre». Otra agenda conservó dos actividades flexibles de tarde y la reserva de las 16:30 con aviso a las 15:00. Los horarios de ordenación de las flexibles quedaron sin aviso.
- **Búsqueda nacional.** En el viaje de Pase de siete días con base Kioto · Gion, la búsqueda común «Galeria» ordenó primero Kioto. Al buscar «Namba» aparecieron opciones de Osaka y el botón de Google. Al provocar la indisponibilidad del proveedor se mantuvo el catálogo y se pudo reintentar. Sin coincidencias se ofreció reintento sin pulsar el botón del proveedor. La visita guardada quedó en Osaka el 25/12, por la mañana, con hotel y base en Kioto. El mapa se centró en Osaka y la búsqueda del viaje conservó la ciudad de la visita. La búsqueda real de Google Places con credenciales no se ejercitó. Se probaron cliente y API con dobles de prueba.
- **Gastos.** Alta vinculada desde Reservas y desde la pestaña, búsqueda, desvinculación y regreso. En la repetición con Pase el alta del 24/12 vinculó una visita del 25/12, mantuvo la fecha contable y sumó 234 JPY en el desglose. Con el teclado visible se pudo editar. Para guardar se cerró el teclado. Cancelar conservó el gasto. Confirmar retiró la fila y dejó el total en cero.
- **Hoteles.** La ficha con nombre y sin dirección no permitía abrir Maps y el itinerario podía retener la base anterior al editar. Se unificó la construcción de la ruta y se aplica la configuración guardada únicamente si coinciden revisión, sesión y viaje. El cambio de nombre actualizó el acceso «Volver al hotel» y la fila de Reservas al volver. El check-in opcional conserva fechas. Sin hora real no hay aviso. Las entradas a las 15:00 del día ya transcurrido tampoco generaron avisos tardíos.
- **Presentación.** El inventario cubre las familias visibles y los controles de tema del revamp. Durante las pasadas se corrigieron el contraste del reloj, la indicación para elegir el check-in, un aviso en el idioma anterior mientras recargaba la agenda y la cabecera oscura al revisar el viaje de día. La muestra y sus límites se detallan en el [anexo visual](yuku-feedback-195-visual.md). La cuota del conector de Figma impidió renovar capturas de la fuente. Queda pendiente su comparación visual directa.

### Base de datos y avisos

Migración `20261224115008_ReservationReminderScheduleAndSections` con dos interruptores apagados inicialmente y el instante de aviso opcional. En la base aislada se verificaron `dotnet ef migrations has-pending-model-changes`, `dotnet ef database update`, repetición sobre la última versión, retorno a `20261223163055_AddReservationCreationRevision` y reaplicación. El primer acceso al historial de la base vacía registró un error de consulta. La migración terminó correctamente y se verificó la secuencia completa en `reservas/migration*.log`. El retroceso se probó solo en la base descartable. El esquema resultante no tiene diferencias pendientes frente al modelo.

Los límites incluyen 90 y 30 minutos exactos. Por debajo de 30 se guarda sin aviso. Un cambio de horario o de zona heredada recalcula el instante. Editar notas o sincronizar preserva la decisión. Un aviso ya pasado no se sustituye por otro. La política no garantiza puntualidad si el plazo vence antes de sincronizar. El worker consulta cada 60 segundos por defecto y cada 30 en desarrollo. Los cambios de ciudad mantienen su regla independiente. En perfiles internos y de TestFlight se previsualizan avisos. El emisor disponible del worker escribe en el registro. No se verificó recepción local o push remota real ni se enviaron avisos a viajeros.

### Google Maps · 03 y 09

En el emulador, Maps abrió indicaciones con el hotel sintético como destino. La primera prueba de navegador sin Maps falló. Tras declarar la consulta acotada a enlaces HTTPS en el manifiesto Android, la repetición abrió Chrome. Se verificó la vuelta a la ficha sin aceptar condiciones del navegador ni iniciar sesión. Se restauró Maps al estado habilitado y ambas autorizaciones de ubicación al estado denegado. No se verificó un establecimiento real de Google ni la duración hasta la ruta dibujada. Maps pidió elegir el origen.

El ensayo comparó la base del repositorio con el binario x64 limpio en el mismo emulador. Cada celda contiene cuatro tiempos en milisegundos en orden frío, caliente, frío, caliente. Frío indica proceso de Maps detenido. No implica borrar la caché ni reiniciar YUKU.

| Condición | Base f1ab8e7 | Final n |
|---|---|---|
| Sin permiso de ubicación | 67, 43, 47, 33 | 93, 28, 30, 33 |
| Permiso concedido, sin inyectar una posición nueva | 4180, 40, 46, 35 | 51, 33, 45, 44 |
| GPS sintético de Tokio | 36, 28, 53, 42 | 43, 26, 30, 30 |

`perf.ps1` midió desde una marca ADB justo antes del toque hasta el evento de inicio de la actividad de Maps. Incluye la inyección del toque. No se controló la antigüedad de cada posición ni se usó el mismo hotel en ambas pasadas. La espera de una nueva lectura de GPS se retiró al delegar el origen actual a Maps. El valor atípico de la base no se repitió. Las demás muestras no permiten atribuir una mejora general de latencia. En el registro interno de la pasada final, las 12 entregas al sistema tuvieron éxito y duraron entre 7 y 23 ms. Evidencia en `base-times.txt`, `release-times.txt`, `release-intents.txt`, `n-mapsDestination` y `n-fromMaps`.

### Fuentes, comprobantes y binarios

Base `f1ab8e75980e762f0c36bec6c279138296ebfcfe`, rama `codex/yuku-japan-revamp`. Se preservaron el cambio local previo de versión iOS de 67 a 70 en el proyecto móvil y la carpeta de adjuntos. `main` se mantuvo en `e79a95ad12eb25f8dcf81184ad40712220180c83`. Sin commits, push, despliegue ni publicación de binarios.

La huella de las fuentes finales es el SHA-256 de `sources.sha256`, con 1.155 entradas de código, pruebas y configuración, incluidos los archivos nuevos de esas rutas. Se enumeraron mediante `git ls-files -co --exclude-standard -- src tests Directory.Build.props global.json scripts/Test-TestFlightProfile.ps1`, orden único con distinción de mayúsculas, una línea UTF-8 sin BOM por archivo existente, hash hexadecimal en minúsculas, dos espacios, ruta y LF. Se excluyeron los informes para que el registro de resultados no altere la huella.

La comprobación final verificó 70 IDs únicos, 41 clases de pruebas presentes en los TRX y 168 capturas citadas. El [manifiesto de capturas](G:/YukuRevamp/feedback195/screens.sha256) tiene SHA-256 `CD9D185F3976B154928D8B9B7A35073DD820AB8E631C86F67EE2073B56133716`. La comparación de `sources.sha256` con `after.sha256` confirmó que no cambió ninguna fuente al registrar los resultados.

Las capturas de [la carpeta local](G:/YukuRevamp/feedback195/screens) se identifican por prefijo. Todas las APK de esta tabla son internas para pruebas contra localhost. Se conservan las huellas de pasadas intermedias aunque sus binarios fueran reemplazados en la carpeta de compilación. No se deben instalar ni distribuir APK incrementales anteriores.

| Serie | Manifiesto de fuentes | SHA-256 del APK x64 | Comprobación |
|---|---|---|---|
| base- | Git f1ab8e7 | `668C7C3F45EB96DD2AFCD6E5FD8B2B71FB3D0F94B9073AF2DF63797CC49046A6` | Referencia de tiempos |
| f- y final-trip-es | before-picker.sha256 | `FEB60F605E2366BAFC94EDF0CCA12CDA43590679477C6A2549F58B3BA3159933` | Free, gastos, franjas, idioma y superposición de pines |
| g- | picker-sources.sha256 | `6AEAA58DA807E3CF8BB744D79832DCCC557E55CC4C85FD897AEFF4C405251B94` | Reloj, entrada al hotel, Pase y búsqueda |
| h- | lang-sources.sha256 | `8C195EA551E3F90494F47FB0C117EA52A52C105345A99E9846D8F76C263DC11B` | Idioma del aviso del itinerario, suspensión y vistas secundarias |
| j- | review-sources.sha256 | `6C1437195D286EC172A414F32335168B6087D71447FA0B743502B95DB725052D` | Cabecera compartida, gastos, permisos, PIN, edición y doble toque |
| k- | hotel-sources.sha256 | `945CAB3A9071513C2B67978B3B2E3D23A42ED7857EE87B0620A677154766773A` | Actualización del hotel y fallo inicial del navegador |
| n- y release- | sources.sha256 | `AE32625683B08B26CF8FDB5394EF009449BEFC8FA545CFF1D968AFB506BCF885` | Compilación limpia, hotel, Chrome, Maps, 12 aperturas, reinicio, idioma y mapa del día |

El primer empaquetado incremental después del ajuste de manifiesto devolvió éxito de compilación pero la APK x64 falló en el arranque en `MauiApplication.n_onCreate` con `UnsatisfiedLinkError`. Se descartó esa pasada como evidencia de funcionamiento. Se recompilaron ambas arquitecturas en directorios nuevos, se verificó el manifiesto combinado y se comprobó que la huella del paquete instalado coincidía con la de la APK limpia. El emulador abrió de nuevo tras detener el proceso. Se conservó la sesión y se pudo cambiar el idioma en el día 2 y volver al mapa. Evidencias `n-stable`, `n-relaunch`, `n-day`, `n-map` e `installed.sha256`. El origen exacto del problema de empaquetado incremental no se aisló. Los 255 avisos XC0025 de la compilación limpia corresponden a enlaces con Source explícito.

| Artefacto | SHA-256 |
|---|---|
| Fuentes finales | `1A06968AC2C55A47B05C21C60ABC1A50539DF75AB8A44E7BD01189DBDB565C78` |
| Android ARM64 interno 196, compilado sin instalar en equipo físico | `D2628DC2CCE884049292AB1C974090B73903718E50B5CA6407A0FAAEE0D4F5AE` |
| DLL administrada ios-arm64 | `96F5642B624BFF48D63E78A71ED14794A6206542297E3733E5D0B9D53351EE9C` |
| DLL administrada iossimulator-x64 | `26EA0D1D85D929231E89DFFDCFD1E861F728C7B6BF630D851DE40FD69AE2EC0E` |
| API del entorno de prueba | `A63DFA63A6FDB042C4D7C18C26CABC1EEE3977B4DC1E69F92E971014A1E08520` |
| Worker compilado | `D31A21443C11FAEFA6C03CBE2D2D1E48EC7B29DDF1F4A10425F8A0A8D4C4539C` |

Los cambios posteriores a la regresión de API, Shared y worker afectaron exclusivamente a Mobile y sus pruebas. Entre la compilación administrada de iOS de la pasada k y la pasada final cambió únicamente el manifiesto Android. Se repitieron la suite móvil y las dos compilaciones Android. Las capturas anteriores documentan la revisión en su binario respectivo. La pasada final fue dirigida a lo que cambió. No equivale a repetir cada pantalla en cada configuración.

### Comprobaciones externas abiertas

1. **P0 16 y 02.** En un Mac con Xcode, generar Release identificada y ejecutar en simulador y en iPhone. Registrar modelo y versión del sistema. Para idioma, repetir ES ↔ EN, cancelar, suspender y reabrir, con y sin viaje y sin conexión. Para MapKit, comprobar día con pines, mixto, hotel solo y día vacío, reanudación, cambio de fecha, búsqueda, retorno y error. Si está disponible, asociar el cierre original a su compilación, informe `.ips` y símbolos `.dSYM`. No se recibió esa evidencia. La compilación administrada no acredita ejecución de MapKit.
2. **L11.** Repetir el contraste directo con Figma cuando haya cuota. Completar combinaciones nativas pendientes del anexo, incluidos formularios condicionales y pines exactamente coincidentes en Explorar. No se certifica el diseño completo en dispositivos físicos.
3. **Integraciones.** Comprobar la experiencia con un Place ID real y Google Places habilitado en un entorno autorizado. La confirmación de entrega de avisos requiere una configuración que los permita. El Diario sigue apagado. Carga de fotos y rediseño quedan para su reactivación.

El servidor local, el AVD y PostgreSQL se detuvieron al finalizar. Los puertos de prueba quedaron libres. Los archivos con PIN y las trazas de servicio se mantienen fuera del repositorio y no se adjuntan.
