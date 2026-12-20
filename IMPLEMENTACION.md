# Implementación de las mejoras de TravelCompanion

## Alcance y punto de partida

- Entradas únicas en la raíz, [PLAN_MEJORAS.md](PLAN_MEJORAS.md) y [AUDITORIA.md](AUDITORIA.md). SHA-256 respectivos `E34ED979EBCC35C8C6386549A51AB4A42F1A397D4D504CA7589F76680CE9B3B6` y `A49A7BA0526DBF4D0FA31ED13EB4370E5CF445E85F1881A4E5BF4376F2505FD8`. Sin registro previo. Instrucciones de raíz, API y Mobile.
- Selección efectiva del Goal 3, L-01 a L-19 en ese orden, exclusivamente LISTO. Las dependencias se comprueban antes de cada lote. El resto queda fuera incluso cuando tenga prioridad P0. Ninguna autorización para operar sobre credenciales, historial, producción, compras o migraciones de datos.
- HEAD inicial en `main` el 17 de diciembre de 2026, `ae7f96e71d93812bd15879f568bc8aa825e14914`. Huella del plan confirmada sobre 1.035 rutas sin informes, `455F032F67B226BFFAFE185C12C9F08796A11032F7BFA2910712B31B4A232214`. Mismo algoritmo y abreviaturas de rutas que el plan. Se guardó además un inventario en memoria de huellas por archivo para separar el trabajo previo.
- `rtk git status --short`, `rtk git diff --stat`, `git status --short -uall`, `git diff --cached --stat` y diffs dirigidos. Inicialmente `AM docs/plans/figma-premium-pilot.md` con 28 líneas preparadas. Sin preparar, 10 archivos con 131 inserciones y 12 bajas. Además del documento, `M/Localization/AppResources.es.resx`, `M/Localization/AppResources.resx`, `M/Pages/FreeMapPage.xaml` y su code-behind, `M/Services/MapPinSelectionStyling.cs`, `M/TravelCompanion.Mobile.csproj`, `M/ViewModels/FreeMapViewModel.cs`, `TM/FreeMapViewModelTests.cs` y `TM/TravelCompanion.Mobile.Tests.csproj`.
- Sin seguimiento al iniciar, ambos informes, `docs/plans/free-map-pins.md`, guía PDF de Figma en outputs, `M/Platforms/Android/FreeMapPinIcons.cs`, `M/Platforms/Apple/FreeMapPinIcons.cs`, cuatro SVG pin_free, pin_pass y variantes seleccionadas, y `M/Services/FreeMapPinStyle.cs`. Los cambios de leyenda, recursos, selección y estilos de pines son previos. Conservar su código y sus pruebas.

## Entorno y reproducción

Windows y PowerShell 7, .NET SDK 10.0.401. Ejecución local en Testing con proxy de salida dirigido a loopback sin servicio, excepción local, telemetría CLI apagada, sin aceptar snapshots ni cargar exportaciones opcionales. Se usaron proyectos explícitos, caché NuGet local y analizadores de Release. Los logs extensos quedan en la salida ignorada de trabajo. Se conservó el código de salida de dotnet directamente. Serena no disponible, navegación con rg y lecturas acotadas.

Los símbolos A, M y S de las órdenes indican los proyectos de pruebas TA, TM y TS del plan. W es Notifications.Worker y T es DayPlanPerformance. Para reproducir, usar las variables y rutas de la guía de pruebas de PLAN_MEJORAS.md. Cada filtro nombrado equivale a `FullyQualifiedName~Nombre`, unido por `|` cuando hay varios. P indica PostgreSQL 17 nuevo en directorio temporal, puerto libre solo en 127.0.0.1, SCRAM y clave efímera por canal restringido al usuario. Solo ese proceso recibe TRAVELCOMPANION_TEST_POSTGRES. Detención en finally con `pg_ctl -D $pg -m fast -w stop`. No usar la conexión de la aplicación.

```powershell
$local = @("-p:RestoreSources=$HOME/.nuget/packages","-p:NuGetAudit=false")
$flags = @("--artifacts-path",$out,"-c","Release","--verbosity","minimal","-p:RunAnalyzers=true","-p:EnableNETAnalyzers=true")
dotnet build $proyecto @flags @local
dotnet test $proyecto @flags @local --filter $filtro
dotnet test $proyecto @flags @local
```

### Línea de base antes de editar

| Comprobación inicial | Resultado |
|---|---|
| A, M, S con `dotnet test`, API con P y `--no-build --no-restore` después de compilar | API 607 aprobadas y 1 omitida por exportación privada. Mobile 740 y Shared 109 aprobadas. Total 1.456, cero fallos. El caso del libro opcional en BilingualCatalogTests puede retornar sin abrirlo. |
| W y A con `dotnet build` | Correcto, sin advertencias. |
| T con `dotnet build` | Fallo previo CS0246 en DayPlanTestWorld.cs:99 por SyntheticPlaces. El proceso agrupado devolvió 1 por T. El servidor temporal se detuvo con código 0. |
| `dotnet test $A --list-tests --filter "FullyQualifiedName~Postgres"` con los mismos flags y sin recompilar | 38 casos seleccionados, falta el de catálogo separado. |
| N con restore por destino, Shared separado, Release `--no-restore`, endpoint `https://127.0.0.1:1` y analizadores como en el plan | Android 206 advertencias XC0025. Windows 244 advertencias. iOS y Mac Catalyst, NU1101 en las referencias net10.0_26.0 y sin Mac con Xcode. `dotnet workload list` no enumera cargas instaladas. |
| `adb devices` y `emulator -list-avds` | Cero equipos y cero AVD disponibles. Sin cambios del sistema, biometría ni TalkBack. |

Huella SHA-256 de las DLL de prueba iniciales en orden A, M, S.

```text
E81A56C692E0F508E55185A65A5CDE6BEE6FE6996763E4377185C2458520958A
696FAB3A926D2E0F9154D71846CB236C50BBA237FC58E35E9D9E57FB72EAF41E
5A67B9E44025D4DB467944FC7B54A9E96DFEFA98C6D5B763329369D3C9F55E73
```

## Estado por lote

| Lote | ID | Estado en el plan | Requiere | Ejecución | Alcance o motivo |
|---|---|---|---|---|---|
| L-01 | PRE-01 | LISTO | — | Verificado localmente | Patrones revisados con nombres ficticios. |
| L-02 | PRE-02 | LISTO | — | Verificado localmente | Importación sin el identificador en vista ni logs. |
| L-03 | SEC-03 | LISTO | L-02 | Verificado localmente | Marcadores ausentes en las trazas comprobadas. |
| L-04 | CI-01 | LISTO | — | Verificado localmente | Filtro de CI comprobado en PostgreSQL. |
| L-05 | CTA-01 | LISTO | L-04 | Verificado localmente | Alta, recuperación y consentimiento persistidos. |
| L-06 | ITI-01 | LISTO | L-04 | Verificado localmente | Ambos alias, viaje activo y repetición comprobados. |
| L-07 | CTA-03 | LISTO | — | Verificado localmente | Salida y revocación verificadas con dobles y HTTP. N pendiente. |
| L-08 | ADM-01 | LISTO | — | Verificado localmente | Emisión y edición comprobadas mediante Razor. |
| L-09 | AVI-01 | LISTO | — | Verificado localmente | Lote y despacho aislados en PostgreSQL. Emisor simulado. |
| L-10 | SYN-03 | LISTO | — | Verificado localmente | Catálogo pendiente y recuperación comprobados en lógica. Interfaz nativa pendiente. |
| L-11 | SYN-02 | LISTO | — | Verificado localmente | ETag por usuario y DTO, compatibilidad y coste medidos. |
| L-12 | SYN-01 | LISTO | L-11 | Verificado localmente | Dos copias verificadas y recuperación tras 304. Sin ensayo en almacenamiento de dispositivo. |
| L-13 | MAP-01 | LISTO | — | Verificado localmente | Reintento tras vacío, reapertura y cancelación comprobados en el ViewModel. |
| L-14 | NET-01 | LISTO | — | Verificado localmente | Cancelación y retirada comprobadas con transporte bloqueado. |
| L-15 | UI-01 | LISTO | — | Verificado localmente | Tarjetas recolectables, selección y notificación únicas. Hilo nativo pendiente. |
| L-16 | TOOL-01 | LISTO | — | Verificado localmente | Banco recuperado, 90 muestras válidas. La fuente real tiene 120 lugares. |
| L-17 | M-05 | LISTO | L-08 | Verificado localmente | Tres SELECT en el alta frente a cuatro, colisiones intactas. |
| L-18 | M-01 | LISTO | L-06 | Verificado localmente | Proyección y destino reutilizados con los mismos permisos y SELECT. |
| L-19 | M-02 | LISTO | — | Verificado localmente | Mismas puntuaciones y elecciones en español e inglés. |
| L-20 | SEC-01 | DECIDIR | — | Fuera de alcance | Decisión sin autorización. Contener exposición histórica de estados |
| L-21 | SEC-02 | DECIDIR | L-02 | Fuera de alcance | Decisión sin autorización. Separar identidad del viaje y PIN en todo el ciclo de importación |
| L-22 | H-01 | VALIDAR | L-07 | Fuera de alcance | Falta evidencia. Intentar reproducir reapertura tras salir |
| L-23 | H-02 | VALIDAR | L-06 | Fuera de alcance | Falta evidencia. Resolver si dos altas distintas pierden una revisión |
| L-24 | H-03 | VALIDAR | — | Fuera de alcance | Falta evidencia. Validar vencimiento de paquete con login vigente |
| L-25 | H-04 | VALIDAR | L-18 | Fuera de alcance | Falta evidencia. Comprobar alcance de Paid sin paquetes |
| L-26 | H-05 | VALIDAR | L-07 | Fuera de alcance | Falta evidencia. Demorar la publicación de agenda en la UI |
| L-27 | DAT-01 | DECIDIR | — | Fuera de alcance | Decisión sin autorización. Proteger los originales ante lectura inválida |
| L-28 | CTA-02 | DECIDIR | L-05 | Fuera de alcance | Decisión sin autorización. Definir precedencia del consentimiento y cola |
| L-29 | ACC-01 | DECIDIR | L-04 | Fuera de alcance | Decisión sin autorización. Definir qué sincroniza cada modalidad gratuita |
| L-30 | ACC-02 | DECIDIR | L-07, L-22, L-27 | Fuera de alcance | Decisión sin autorización. Distinguir sesión inválida y denegación de capacidad |
| L-31 | ITI-02 | DECIDIR | L-27 | Fuera de alcance | Decisión sin autorización. Identificar un alta manual a través de reintentos |
| L-32 | COM-01 | DECIDIR | L-04 | Fuera de alcance | Decisión sin autorización. Unificar devoluciones en vivo y reproceso |
| L-33 | COM-02 | DIFERIDO | L-32 | Fuera de alcance | Pospuesto por el plan. Guardar acuses e intentos fuera del seguimiento limpiado |
| L-34 | COM-03 | DECIDIR | — | Fuera de alcance | Decisión sin autorización. Resolver compras interrumpidas sin adivinar la cuenta |
| L-35 | DAT-02 | DECIDIR | L-27 | Fuera de alcance | Decisión sin autorización. Unificar enlaces personales sin resucitar eliminaciones |
| L-36 | H-06 | DECIDIR | — | Fuera de alcance | Decisión sin autorización. Decidir conservación de versiones tras la baja |
| L-37 | M-03 | DECIDIR | — | Fuera de alcance | Decisión sin autorización. Definir la franja inferida cuando falta clave |
| L-38 | EXT-01 | DECIDIR | L-06 | Fuera de alcance | Decisión sin autorización. Eliminar la dependencia de texto para conflictos |
| L-39 | M-07 | VALIDAR | L-09 | Fuera de alcance | Falta evidencia. Medir consultas en el ciclo de avisos |
| L-40 | M-08 | VALIDAR | — | Fuera de alcance | Falta evidencia. Cuantificar el coste de catálogo y mapa |
| L-41 | M-09 | VALIDAR | — | Fuera de alcance | Falta evidencia. Medir la espera bajo bloqueo al recalcular gastos |
| L-42 | M-10 | VALIDAR | — | Fuera de alcance | Falta evidencia. Medir duplicación de miniaturas en el diario |
| L-43 | M-11 | VALIDAR | L-27 | Fuera de alcance | Falta evidencia. Evitar lecturas reiteradas en Mañana si son relevantes |
| L-44 | EXT-04 | VALIDAR | — | Fuera de alcance | Falta evidencia. Comprobar el ciclo de vida del CSV compartido |
| L-45 | EXT-05 | VALIDAR | — | Fuera de alcance | Falta evidencia. Verificar desplazamientos de página extremos |
| L-46 | EXT-06 | VALIDAR | L-03 | Fuera de alcance | Falta evidencia. Distinguir cancelación del solicitante de indisponibilidad de IA |
| L-47 | EXT-07 | VALIDAR | L-07 | Fuera de alcance | Falta evidencia. Comprobar la cola heredada durante un relevo de sesión |
| L-48 | M-04 | DIFERIDO | — | Fuera de alcance | Pospuesto por el plan. Conservar las variantes de distancia hasta que haya un cambio común |
| L-49 | M-06 | DIFERIDO | — | Fuera de alcance | Pospuesto por el plan. Comprobar el uso real de la línea temporal secundaria |
| L-50 | EXT-02 | DIFERIDO | — | Fuera de alcance | Pospuesto por el plan. Mantener separados los almacenes de caché |
| L-51 | EXT-03 | DIFERIDO | — | Fuera de alcance | Pospuesto por el plan. Conservar paridad entre fichas de paquetes |

## Lista de aceptación preparada antes de la implementación

La marca indica evidencia local del resultado descrito. El detalle por lote identifica la prueba y su límite. Una casilla abierta conserva el requisito pendiente. La cobertura de dispositivo, controles V-01 a V-12 y verificación integrada se registran aparte.

### L-01 · PRE-01 · Prevenir nuevas copias accidentales

infra/terraform/.gitignore:1-8, .dockerignore:5-14, Dockerfile:11, regla de inclusión de COPY. **Pruebas G** según el plan.

- [x] **PRE-01.a** Plan ficticio con sufijo ignorado en Git.
- [x] **PRE-01.b** tfvars y tfvars.json privados excluidos de Docker, ejemplos visibles.
- [x] **PRE-01.c** cuatro planes seguidos sin modificar.

### L-02 · PRE-02 · Suprimir el identificador de importación en log y resumen

A/Services/TripWorkbookImportService.cs:261-271 ImportAsync, A/Pages/Admin/TripImport.cshtml:78-91 y su modelo OnPostImportAsync. **Pruebas A** según el plan.

- [x] **PRE-02.a** Resumen de vista previa y confirmación sin identificador.
- [x] **PRE-02.b** evento y propiedades sin identificador.
- [x] **PRE-02.c** reimportación sin duplicar, libro y contadores compatibles.

### L-03 · SEC-03 · Minimizar trazas en API y worker

A/Services/TravelChatService.cs:1471-1536 LogIntentClassification y resultado, A/Services/UserInvitationSender.cs:10-18, A/Middleware/RequestObservabilityMiddleware.cs:27-45, W/Services/LoggingNotificationSender.cs:12-21 SendAsync. **Pruebas A W** según el plan.

- [x] **SEC-03.a** Intención y recomendación sin palabras ni títulos.
- [x] **SEC-03.b** invitación sin correo.
- [x] **SEC-03.c** worker sin usuario, título ni enlace.
- [x] **SEC-03.d** ruta variable y fallo sin datos sensibles, correlación útil.
- [x] **SEC-03.e** código de verificación fuera de logs de producción.

### L-04 · CI-01 · Incluir la prueba relacional del catálogo separado

TA/FreeBuilderTrialTests.Places.cs:15-36 Separate_places_database_changes_are_visible_without_sync_and_saved_travel_survives_withdrawal, TA/PostgresItineraryIdempotencyTests.cs:314-323 PostgresFact, azure-pipelines.yml:92 y 152-163. **Pruebas A P C** según el plan.

- [x] **CI-01.a** Detección única del método de catálogo bajo el filtro.
- [x] **CI-01.b** TRX aprobado y conservación de casos anteriores.
- [x] **CI-01.c** retiro del lugar y conservación del viaje guardado.

### L-05 · CTA-01 · Persistir cuenta y consentimiento con seguimiento

A/Services/UserSessionService.cs:81-89 GetSessionContextAsync, A/Services/EmailAccountService.cs:114-124 y 182-204 VerifyCodeAsync, 226-233 UpdateAnalyticsConsentAsync, A/Controllers/AccountController.cs:24-45, M/ViewModels/AccountViewModel.cs:149-175. **Pruebas A P** según el plan.

- [x] **CTA-01.a** Correo nuevo persistido y recuperable tras perder acuse.
- [x] **CTA-01.b** existente, ajeno, desafío único y revocación.
- [x] **CTA-01.c** consentimiento persistido al aceptar.
- [x] **CTA-01.d** retirada persistida e ingesta rechazada.
- [x] **CTA-01.e** HTTP con sesión y sin ella.

### L-06 · ITI-01 · Restringir el alta del asistente al viaje resuelto

A/Controllers/AiController.cs:167-203 SaveItineraryItem, A/Services/ItineraryService.cs:45-87 y 183-209 SaveItineraryItemAsync, S/Dtos/TravelChatDtos.cs:152-169, M/ViewModels/TravelChatViewModel.cs:1255-1268. **Pruebas A P S** según el plan.

- [x] **ITI-01.a** Ambos alias y DTO anterior fijan el viaje correcto.
- [x] **ITI-01.b** rechazo de viaje inactivo, archivado, ajeno, ausente y esperado distinto.
- [x] **ITI-01.c** repetición solo en ámbito autorizado, una reserva, señal y revisión.
- [x] **ITI-01.d** restricciones de modalidad conservadas.

### L-07 · CTA-03 · Cerrar localmente y revocar la credencial saliente

M/Services/SessionLogoutService.cs:22-50 LogoutAsync, M/Services/AuthSessionService.cs:281-301 y 386-426 BeginLogout y Clear, M/AppShell.xaml.cs:149-165, A/Controllers/AuthController.cs:243-248 y A/Services/UserSessionService.cs:159-181. **Pruebas M A N** según el plan.

- [x] **CTA-03.a** Bloqueo local inmediato y salida doble serializada.
- [x] **CTA-03.b** lectura demorada revoca una única vez la credencial saliente.
- [x] **CTA-03.c** fallo, demora HTTP o lectura y reinicio sin bloqueo.
- [x] **CTA-03.d** cuenta siguiente intacta.
- [x] **CTA-03.e** servidor rechaza el token revocado.

### L-08 · ADM-01 · Alinear el PIN de nueva emisión en Razor

A/Pages/Admin/Reservations.cshtml.cs:114-130 OnPostSaveTripAsync, 884-885 TripForm.AccessPin y 903-915 ApplyTo, A/Pages/Admin/Reservations.cshtml:56-59, A/Services/AccessPinAvailability.cs:10-23. **Pruebas A** según el plan.

- [x] **ADM-01.a** POST Razor real con antifalsificación y rol.
- [x] **ADM-01.b** alta de seis, normalización, rechazo de cuatro y texto.
- [x] **ADM-01.c** rechazo de PIN reservado, usado o pendiente.
- [x] **ADM-01.d** edición vacía conserva hash.
- [x] **ADM-01.e** login anterior de cuatro y seis.

### L-09 · AVI-01 · Acotar títulos y aislar el despacho de avisos

S/Dtos/ItineraryBuilderDtos.cs:39-60, S/ReservationReminderPolicy.cs:7-13, A/Data/TravelCompanionDbContext.cs:297 y 508-514, W/Services/TravelNotificationScheduler.cs:41-90 y 259-264 CreateTitle, W/NotificationWorker.cs:33-54 RunOnceAsync. **Pruebas A W P S** según el plan.

- [x] **AVI-01.a** Ambos prefijos y grafemas dentro del límite, original íntegro.
- [x] **AVI-01.b** lote válido en PostgreSQL y repetición sin duplicar.
- [x] **AVI-01.c** despacho de pendientes independiente del fallo de encolado.
- [x] **AVI-01.d** cancelación respetada.

### L-10 · SYN-03 · Distinguir catálogo pendiente de vacío válido

A/Controllers/MobileController.cs:270-280 y 313-320, M/Services/MobileBootstrapStore.cs:144-152, M/Services/OfflineTripPreparationService.cs:38-46 y 72-77, M/Services/TripPreparationProgress.cs:9-21, TripPreparationViewModel y ScheduleViewModel. **Pruebas M A N** según el plan.

- [x] **SYN-03.a** Manifiesto y progreso pendientes ante caída.
- [x] **SYN-03.b** copia anterior solo del contexto correcto.
- [x] **SYN-03.c** vacío válido completo y recuperación.
- [x] **SYN-03.d** cancelación, reinicio, evento y reflejo en Hoy y Carpeta.

### L-11 · SYN-02 · Cubrir el estado representado con el ETag

A/Controllers/MobileController.cs:95-118 GetSyncState, A/Services/FreeTrialAccessService.cs:37-65, M/Services/MobileSyncStateStore.cs:161-177 y TravelCompanionApiClient.GetMobileSyncStateAsync. **Pruebas A M** según el plan.

- [x] **SYN-02.a** 200 con etiqueta distinta por precio, moneda, cuota o política.
- [x] **SYN-02.b** 200 por modo, destino o catálogo.
- [x] **SYN-02.c** 304 estable, compatibilidad con etiqueta anterior e identidad.
- [x] **SYN-02.d** coste de serialización medido.

### L-12 · SYN-01 · Acusar agenda solo después de aplicarla

M/Services/MobileSyncCacheEntry.cs:5-30 Observe y Compare, M/Services/MobileSyncStateStore.cs:69-87 y 161-185, M/Services/OfflineSyncCoordinator.cs:79-152 SynchronizeVersionsAsync, M/Services/MobileBootstrapStore.cs:246-256 y 288-300. **Pruebas M A N** según el plan.

- [x] **SYN-01.a** 200 y fallo de agenda reintentan tras reinicio y 304.
- [x] **SYN-01.b** reemplazo rechazado o escritura parcial sin acuse prematuro.
- [x] **SYN-01.c** éxito sin descarga redundante y edición local conservada.
- [x] **SYN-01.d** cambio de cuenta, viaje o prueba sin acuse cruzado.
- [x] **SYN-01.e** Free usa bootstrap permitido.

### L-13 · MAP-01 · Recuperar el mapa sin ciudades

M/ViewModels/FreeMapViewModel.cs:137-141, 259-290 LoadInitialAsync y 300-339 LoadSelectedCityAsync, M/Services/FreeMapStore.cs:35-56 y 93-113, M/Pages/FreeMapPage.xaml:202-206. **Pruebas M N** según el plan.

- [x] **MAP-01.a** Dos vacíos y ciudad recuperable sin cerrar.
- [x] **MAP-01.b** reapertura con lista vacía y cancelación.
- [x] **MAP-01.c** cambio de sesión invalida respuesta.
- [x] **MAP-01.d** ciudad válida sin marcadores, pines y selección ES/EN conservados.

### L-14 · NET-01 · Separar cancelación individual y vida de la petición compartida

A/Services/GoogleRoutesService.cs:28-60 EstimateAsync, A/Services/GooglePlacesService.cs:33-45, 76-88, 141-162 y 222-240 AwaitSharedAsync, A/Program.cs:166-169. **Pruebas A** según el plan.

- [x] **NET-01.a** Una llamada con dos consumidores y cancelación independiente.
- [x] **NET-01.b** cancelación de último interesado de Places.
- [x] **NET-01.c** retirada por instancia ante ausencia de esperas, error o timeout.
- [x] **NET-01.d** reemplazo de clave y memoria con N y 2N.

### L-15 · UI-01 · Liberar tarjetas del asistente

M/Services/LocalizationResourceManager.cs:10-24, M/ViewModels/TravelChatCardViewModel.cs:19-36 y 244-266, M/ViewModels/TravelChatViewModel.cs:415-456 y 1600-1638 OnCultureChanged, parciales DayPlanning y FreeTime.Options. **Pruebas M N** según el plan.

- [x] **UI-01.a** Tarjetas sustituidas o cerradas recolectables.
- [x] **UI-01.b** una actualización por referencia activa en todas las colecciones.
- [x] **UI-01.c** período, selección e idioma ES/EN en hilo UI.
- [x] **UI-01.d** sin datos de la cuenta previa.

### L-16 · TOOL-01 · Recuperar la compilación del banco diario

tools/DayPlanPerformance/DayPlanPerformance.csproj:8-12 y tools/DayPlanPerformance/Program.cs:11-23, TA/DayPlanTestWorld.cs:99 Source y TA/SyntheticPlaces.cs:5. **Pruebas T P** según el plan.

- [x] **TOOL-01.a** Compilación Release desde salida limpia.
- [x] **TOOL-01.b** ejecución en PostgreSQL efímero con escenarios y contadores válidos.

### L-17 · M-05 · Eliminar lectura redundante al generar PIN

A/Pages/Admin/BuilderAccess.cshtml.cs:100-108 GenerateUniquePinAsync y A/Services/AccessPinAvailability.cs:10-23. **Pruebas A P** según el plan.

- [x] **M-05.a** Un SELECT menos en primer intento válido.
- [x] **M-05.b** mismos rechazos y tiempos de verificación con N y 2N.

### L-18 · M-01 · Reutilizar la proyección de permisos sin cambiar decisiones

A/Services/UserEntitlementProjection.cs:8-35 Map, A/Controllers/PlacesController.cs:50-63 y 77-110, A/Services/ItineraryService.cs:225-263 y A/Services/TravelAssistantFeedbackService.cs:95-136 CanAccessRecommendation. **Pruebas A P** según el plan.

- [x] **M-01.a** Paridad de JSON y decisiones en tres consumidores.
- [x] **M-01.b** vigencia, nulos, duplicados y orden.
- [x] **M-01.c** consulta de destino común con paridad y sin SQL adicional.

### L-19 · M-02 · Compartir el cálculo de apertura

A/Services/DeterministicRecommendationRanker.cs:218-225 y 309-347, A/Services/TravelRecommendationPlanningService.cs:466-470 y 786-829 IsOpenDuring. **Pruebas A** según el plan.

- [x] **M-02.a** Puntuación y selección conservadas.
- [x] **M-02.b** ausencia e inválidos mantienen política por consumidor.
- [x] **M-02.c** turnos, límites y medianoche en ambas culturas.

## Bitácora por lote

### L-01 · PRE-01 · Verificado localmente

Sin dependencias. En `infra/terraform/.gitignore` amplié tfplan a tfplan*. En `.dockerignore` añadí *.tfvars y *.tfvars.json limitados al directorio de Terraform por el COPY de la raíz. `git check-ignore -v --no-index infra/terraform/tfplan-ejemplo` pasó de salida 1 a 0. Comparé los patrones simples con `-clike` sobre siete nombres ficticios de planes, variables, estado y dos ejemplos. Los cinco privados quedaron excluidos y los dos ejemplos visibles. Prueba de reglas estática, sin demonio Docker local ni envío de contexto. `git ls-files 'infra/terraform/tfplan*'` conserva los cuatro nombres. Diff revisado, `git diff --check` limpio. SEC-01 operativo sigue pendiente. El registro usa `git add --intent-to-add` exclusivamente para hacer visible la lista en el diff sin preparar su contenido.

### L-02 · PRE-02 · Verificado localmente

Independiente. `A/Services/TripWorkbookImportService.cs`, ImportAsync, conserva el GUID interno y los contadores sin la propiedad ExternalId. `A/Pages/Admin/TripImport.cshtml`, resumen de resultado, mantiene el nombre por separado. Sin cambios de persistencia o de credencial. La carga Base64 y los históricos siguen sujetos a SEC-02.

En TA, `CapturedLog.cs` recoge texto, propiedades, excepciones y ámbitos. `TripWorkbookImportServiceTests.cs` amplía la reimportación idempotente. `AdminPageFactory.cs` y `AdminWorkbookImportPageTests.cs` usan cookie, antifalsificación, plantilla y confirmación reales en un host de prueba con InMemory. Antes fallaron por separado Import_creates_trip_user_pin_lodging en el filtro WorkbookImport y Trip_preview_and_confirmation en la vista. Después A con `AdminWorkbookImportPageTests|Import_creates_trip_user_pin_lodging` pasó 3/3. Diff y espacios comprobados.

Fuentes (1037 rutas) `A7D156BA34D28EC18DDB0F7FD729B9154442426FB9D9D9A14CD234A0B1EA9C99`. Api.Tests `679399DDB4D9F0BF6DE6B950C7830FAC4DA3038DD2CB3F60F738BE772EF64137`.

### L-03 · SEC-03 · Verificado localmente

L-02 verificado. En `A/Services/TravelChatService.cs`, LogIntentClassification y el resultado registran recuentos sin muestra ni título. `A/Services/UserInvitationSender.cs`, SendTemporaryPasswordAsync, conserva el aviso sin correo. `W/Services/LoggingNotificationSender.cs`, SendAsync, conserva clase, identificador de notificación y número de dispositivos. `A/Middleware/RequestObservabilityMiddleware.cs`, InvokeAsync, guarda plantilla o categoría cerrada y tipo de excepción. Conserva respuesta y propagación del error, usa identificador del servidor si el aportado no es GUID. El cambio no cubre trazas de otros proveedores.

En TA, `TravelCompanion.Api.Tests.csproj` enlaza emisor e interfaz reales. `LogPrivacyTests.cs` y `TravelChatServiceTests.cs` ejercitan el capturador de L-02. Antes, A `LogPrivacyTests|CreatePlanAsync_logs_` falló 8/9. El caso de correo deshabilitado ya protegía el código fuera de desarrollo y pruebas. Después A `LogPrivacyTests|TravelChatServiceTests` pasó 125/125 y W compiló sin advertencias. Diff revisado y sin errores de espacios. Se valida el emisor directamente, el recorrido de despacho se cubre en L-09.

Fuentes (1038 rutas) `AF62F354005BA789862E3936C3CF8DFB56AD4A1834C3396CFF16F24C52A24860`. Api.Tests `0BED876C820E1BAF30AB3279029AD18C8AAD4209ADDFDEC6E0BF9D03A865F274`.

### L-04 · CI-01 · Verificado localmente

Independiente. Solo `TA/FreeBuilderTrialTests.Places.cs`, cambio de nombre a `Postgres_Separate_places_database_changes_are_visible_without_sync_and_saved_travel_survives_withdrawal`. A con P, `--list-tests --filter "FullyQualifiedName~Postgres"` y luego `--no-build --no-restore --filter "FullyQualifiedName~Postgres" --logger "trx;LogFileName=postgres-tests.trx" --results-directory $out`. Comparé listas con Compare-Object. De 38 a 39 con una sola alta. Verifiqué en el XML del TRX 39 Passed, método nuevo exactamente una vez. Comprueba catálogo separado, cambio de visibilidad y retirada, viaje guardado y acceso por usuario. Sin ejecución remota de Azure. Diff de una línea sin errores.

Fuentes (1038 rutas) `CD32D0B34EDAFF3D716943CD938615AD7143A041276EB9632986D3009B6F58C7`. Api.Tests `764622B870D180B79F31A1EC905DC42B5F6758F246D9C2A5AAB6F0C74F9E02D1`.

### L-05 · CTA-01 · Verificado localmente

L-04 verde. En `A/Services/EmailAccountService.cs`, VerifyCodeAsync y UpdateAnalyticsConsentAsync reutilizan GetAccountForUpdateAsync para consultar por ID al titular activo con seguimiento. La sesión continúa sin seguimiento. Se conserva la transacción, el consumo del desafío y la invalidación de caché.

En `TA/CommercePlanningTests.cs`, A `New_email_survives|Consent_is_persisted` falló en los tres casos antes del cambio. Se descarta el acuse, se comprueban correo, OTP consumido, rechazo de correo distinto y de reuso, revocación y recuperación con desafío nuevo. También se prueba la fusión existente. `TA/FreeBuilderTrialTests.Account.cs` usa HTTP con correo simulado, 401 sin sesión, relectura y verificación de eventos con consentimiento retirado. Después A con P `Postgres_account_|CommercePlanningTests` pasó 37/37. Diff limpio. CTA-02, precedencia y cola local, permanece fuera.

Fuentes (1039 rutas) `5203ABA43DE0447F509E5902BF212F6F723542FB7911C4A678396FA21B49C689`. Api.Tests `3C9098D0A0F1BCAF12AD3AE0BFB1C6836EC5F4D133880DFCE1154F7DB10D7ECE`.

### L-06 · ITI-01 · Verificado localmente

L-04 verde. `A/Controllers/AiController.cs`, SaveItineraryItem, valida el ID opcional y fija el de la sesión en una copia interna. `A/Services/ItineraryService.cs`, SaveItineraryItemAsync, limita consulta y recuperación tras carrera a ese viaje, titular, publicación, vigencia de archivo, fecha y destino. Se conserva el control de modalidad en la entrada, los DTO y la deduplicación. Los llamadores directos de pruebas aportan el contexto que el servidor añade a clientes antiguos.

En TA, antes fallaron 3/5 casos de `TravelChatServiceTests.SaveItineraryItem_rechecks` al repetir sin contexto, con otro ID o tras archivar. `TravelChatEndpointTests.cs` cubre los dos alias, cuerpo sin ExpectedTripId, 401, 403, viaje equivocado, solo lectura y reintento sin consumir el primer acuse. `PostgresItineraryIdempotencyTests.cs` comprueba una revisión, reserva y señal. Después A con P `TravelChatEndpointTests|PostgresItineraryIdempotencyTests|TravelChatServiceTests|TodayRecommendationEndpointTests|FreeBuilderTrialTests.Postgres_Separate|FreeBuilderTrialTests.Free_trial` pasó 162/162. Se resolvieron dos avisos de nulabilidad del test antes de esta ejecución. S 109/109. Diff y espacios revisados. Cliente histórico simulado mediante JSON. H-02 y cambios de contrato excluidos.

Fuentes (1039 rutas) `C113564065768B397B808EF6A0C2426BE52143C61E86C8F92386DA10A4760507`. Api.Tests `E052AA1600B5424C3E54AA22ECACD07830A39933475040797C06E07A26D5C64A`. Shared.Tests `5A67B9E44025D4DB467944FC7B54A9E96DFEFA98C6D5B763329369D3C9F55E73`.

### L-07 · CTA-03 · Verificado localmente

Independiente. `M/Services/SessionLogoutService.cs` delega la coordinación real en `AuthSessionService.cs`, LogoutAsync y TryRevokeAsync. Se captura el puntero bajo el bloqueo y se invalida la sesión antes de la navegación. La lectura exclusiva para revocación y el POST tienen un segundo de espera cada uno. ClearCore borra en finally. SaveCoreAsync espera la limpieza anterior y se comprueba la versión previa a la espera de salida. No cambia GetTokenAsync, ni se almacena otra credencial.

Para reproducir el defecto extraje primero la secuencia previa sin corregir su lectura. M `Logout_reads_only|Logout_bounds|Logout_cleanup_does` falló en 5 de 7 casos. En TM, `PreferencesStub.cs` permite pausar antes de leer. `AuthSessionAtomicTests.cs` y `AuthSessionLogoutTests.cs` prueban clave anterior y actual, cierre doble, lectura y red demoradas o fallidas, navegación fallida, reinicio simulado y cuenta siguiente. M `AuthSession|Logout|LocalUnlock` pasó 60/60. En `TA/FreeBuilderTrialTests.Account.cs`, A `Logout_revokes_the_presented_token` pasó 1/1 con 204 dos veces, 401 para A y B vigente. Android Release `-t:Compile` correcto. Diff limpio. Sin SecureStorage nativo ni suspensión de proceso real. Una lectura o red sin respuesta permite cerrar localmente, sin garantía de revocación en servidor.

Fuentes (1039 rutas) `AB8103D504927396C0DC1F180600E2A19AFB0FD52D907907A779610A1F5512E6`. Mobile.Tests `18F528E37E0D04CF552378C29677A3D60294B84F763923C72011135E77F9BD99`. Api.Tests `DA176F0FCAAB269D8F4F35FFB9AFFC65638B66D233E57FD211E1623C8837E47E`.

### L-08 · ADM-01 · Verificado localmente

Independiente. En `A/Pages/Admin/Reservations.cshtml.cs`, OnPostSaveTripAsync exige seis dígitos en la validación del PIN normalizado. A `Save_trip_checks` falló inicialmente en 3/8 casos. Aunque el manejador corregido pasó, el POST real devolvió 200 con errores de título y ciudad del formulario de reserva ausente. Por ello fijé en Input el prefijo que ya utiliza el HTML, para que RemoveModelStateForPrefix pueda separar los dos formularios. Se conservan validaciones de ambos. El manejador recorta espacios. El formulario mantiene su longitud declarada.

En TA, `AdminPinEndpointTests.cs` valida inicio de sesión, antifalsificación, rol no permitido, alta, edición vacía sin rotar hash ni fecha, y rechazo de reserva incompleta. `AdminReservationsPageTests.cs` cubre colisiones con viaje, borrador y concesión, reservado y normalización. `PinLoginEndpointTests.cs` cubre las dos longitudes existentes. A `AdminReservationsPageTests|PinLoginEndpointTests|Four_digit_paid_pin|AdminPinEndpointTests` pasó 25/25. Diff revisado sin errores. Sin credenciales o datos migrados.

Fuentes (1040 rutas) `F2B2C723656DEBC6C5C7A239BA69F46D20F21B9D7146CFD190C7E24B0A608EF7`. Api.Tests `21340BA1FF63A3F6CBB1255D43580CEE1AEDD9202D3926495AB2F097908A28AF`.

### L-09 · AVI-01 · Verificado localmente

Independiente. `W/Services/TravelNotificationScheduler.cs` limita CreateTitle a 160 unidades UTF-16 por frontera de grafema sin tocar la reserva. DispatchDueNotificationsAsync respeta cancelación y registra el tipo del error, sin texto ni usuario. `W/NotificationWorker.cs`, RunOnceAsync interno, crea un ámbito por paso y evita el despacho si se canceló. `TA/TravelCompanion.Api.Tests.csproj` enlaza opciones, worker y scheduler.

Antes A con P `NotificationWorkerTests|PostgresReminderTitleTests` falló 3/3, incluido SQLSTATE 22001 al encolar, una sola resolución de ámbito tras fallo y ejecución estando cancelado. Después, añadiendo `ReservationReminderEndpointTests|LogPrivacyTests` y cancelación entre pasos, 14/14. En TA, `PostgresReminderTitleTests.cs` valida ocho avisos, dos prefijos, emoji, acento, originales y reintento. `NotificationWorkerTests.cs` comprueba que un pendiente se despacha pese al fallo del primer ámbito. W compiló sin advertencias, DLL `23693B3B721619D2D52C6DC4DDFDEF96DE1E8D762CAA07000439CF62F759535C`. S 109/109. Diff y espacios correctos. Sin push real ni ensayo multirréplica.

Fuentes (1042 rutas) `B5FDCD065DC5735F937E576E357F226DF54D28D1900BF78D54DF99E57002F573`. Api.Tests `C23AAF26A4ABB003A2A0C2FDBDA3DE295546D78699FA94EBEC08ABE797558CC9`. Shared.Tests `5A67B9E44025D4DB467944FC7B54A9E96DFEFA98C6D5B763329369D3C9F55E73`.

### L-10 · SYN-03 · Verificado localmente

Sin dependencia. `M/Services/OfflineTripPreparationService.cs`, PrepareAsync, usa CatalogAvailable, conserva el itinerario y omite la versión no verificada. Revalida el ámbito y la cancelación. `M/ViewModels/ScheduleViewModel.cs`, UpdateOfflineStatusAsync, traduce el título pendiente con OfflinePlaces de ambos AppResources, sin alterar los textos previos de pines. Hoy consulta IsComplete y Carpeta usa TripPreparationProgress.Create. En MobileBootstrapStore.RefreshCoreAsync se confirmó por lectura la clave usuario, viaje, acceso e idioma, y la igualdad Destination.Id antes de recuperar recomendaciones. Conserva CatalogAvailable falso incluso con copia. El doble de bootstrap no comprueba por sí solo esa selección.

`TM/TravelCompanion.Mobile.Tests.csproj` enlaza el servicio. TM OfflinePreparationTests, TripPreparationViewModelTests, FreeMapStoreTestDependencies y PreparationViewModelTestDependencies usan el servicio real, caché simulada, CheckAsync y eventos observables. Antes, M `OfflinePreparationTests|TripPreparationViewModelTests` falló 2/13. Después, añadiendo `TripPreparationProgress|Localization`, 34/34. Caída con y sin copia, reapertura del servicio, manifiesto, progreso, eventos, cancelación y recuperación vacía pasan. A con P `Postgres_Separate_places_database_changes|Paid_catalog_includes_locked_places` 2/2. Compile Android y diff correctos. Pendiente N para ver ambas pantallas tras cierre real y comprobar el texto en ES/EN.

Fuentes (1042 rutas) `B0A67F6373CC96870C47C6324D86B1527ED065E74123D23F46590094206C3628`. Mobile.Tests `0F11D46FBE3DB66E461699CE7AAA10448C7A4DFADFDF4F817990F7443E8AE981`. Api.Tests `C23AAF26A4ABB003A2A0C2FDBDA3DE295546D78699FA94EBEC08ABE797558CC9`.

### L-11 · SYN-02 · Verificado localmente

Sin dependencia. `A/Controllers/MobileController.cs`, GetSyncState y CreateSyncETag, calcula SHA-256 del ID autorizado y el DTO serializado de forma determinista. m3 obliga a renovar m2 una vez. No cambian los campos, el control de acceso ni la lectura opaca en TravelCompanionApiClient.GetMobileSyncStateAsync.

TA MobileSyncStateEndpointTests falló antes 6/8 con 304 en vez de 200. MobileSyncETagTests también detectó el precio omitido, tras extraer el generador antiguo sin modificar su fórmula. Después, A `MobileSyncETagTests|MobileSyncStateEndpointTests` 10/10. HTTP contrasta solo un cambio de slug, versión de catálogo, política, precio, moneda o cuota, cuerpo incondicional, 304 sin cuerpo y m2. El generador cubre además propietario, modo y variaciones independientes del DTO. M `BuilderSetupViewModelTests|OfflinePreparationTests` 14/14. Diff revisado.

Con `--logger "console;verbosity=detailed"`, Repeated_sync_validation_is_deterministic, 100 calentamientos y una tanda de 10.000 validaciones locales del mismo DTO sintético con prueba, sin red ni SQL. Antes 10,244 ms y 5.360.000 bytes asignados en el hilo. Después 58,903 ms y 16.240.000 bytes. El aumento corresponde al cálculo completo de la etiqueta, se acepta para corregir falsos 304. Una tanda no permite extrapolar percentiles HTTP.

Fuentes (1043 rutas) `DA67E0ED8F7923FFCDCD4C835A2B27D4E9BA8C674E7C94BCF579D78C40DDA15C`. Api.Tests `E83AA36B2390AB2181C41448CDABCC134A9E65027C45B50565C483A9F50772E1`. Mobile.Tests `0F11D46FBE3DB66E461699CE7AAA10448C7A4DFADFDF4F817990F7443E8AE981`.

### L-12 · SYN-01 · Verificado localmente

L-11 verde. En M/Services, `OfflineSyncCoordinator.SynchronizeVersionsAsync` comprueba la revisión efectiva aun con 304 o caché reciente. Tras aplicar trial permite el incremento de contexto solo con identidad, viaje y token vigentes. `MobileBootstrapStore.NeedsItineraryAsync` y `RefreshItineraryAsync` usan las dos claves del ámbito, calientan la copia al reabrir y usan bootstrap en Free. `MobileBootstrapCopies.cs` lee las revisiones persistidas y escribe ambas con comprobación de contexto. `SaveCurrentAsync` serializa las escrituras y solo después publica memoria y evento, también en edición y revinculación. Se mantiene el acuse local y el formato de MobileSyncCacheEntry. Coste adicional de hasta dos lecturas del bootstrap en cada comprobación con viaje, a medir en equipo real.

TM enlaza MobileBootstrapCopies desde su csproj. `MobileItinerarySyncTests` reprodujo cinco fallos al decidir con Compare tras serializar y reabrir. M `MobileItinerarySyncTests|BuilderSetupViewModelTests|OfflinePreparationTests|AuthSession|InFlightRefresh` 65/65 con la decisión basada en disco. A `MobileSyncStateEndpointTests|MobileSyncETagTests` 10/10. Compile Android y diff correctos.

Sonda local adicional fuera de Git en `$out/sync-probe/SyncProbe.csproj` para evitar colisión con los dobles de TM. Ejecutar `dotnet test "$out/sync-probe/SyncProbe.csproj" --artifacts-path "$out/12-probe-verified-bin" -c Release --verbosity minimal @local` con analizadores. Se descartó la primera invocación por no descubrir pruebas al solaparse la salida. Antes, contra los tres servicios originales copiados en sync-probe-before, fallaron 7/10. Después 14/14 con los servicios de producción enlazados, sesión y API simuladas y reinicio sobre JSON. Cubre agenda nula, reemplazo rechazado por cambio de acceso, escritura parcial, cambio de cuenta, viaje o generación, 200 y 304 consecutivos, reconexión antes de caducar, edición local, instalación limpia, Free con y sin cambio de trial y recuperación de catálogo del mismo destino o distinto de L-10. DLL `5E248E2E6704D6B2AEF7537C66A90B099E4BD14AE61614F2CFE60D973DDAF37A`. N pendiente para cifrado, cierre de proceso, reconexión y latencia reales.

Fuentes (1045 rutas) `68CDEDFF496FE140AC494F8DEEE27DDED48F1C2E4083C3A8F0CAA85291B8D895`. Mobile.Tests `FB0D0A8A375952251750EA9A0F3879204DD10EA6B4D72DCF4DA1BA22C0A9EE3A`. Api.Tests `E83AA36B2390AB2181C41448CDABCC134A9E65027C45B50565C483A9F50772E1`.

### L-13 · MAP-01 · Verificado localmente

Independiente. En `M/ViewModels/FreeMapViewModel.cs`, LoadInitialAsync usa UsableCities para omitir listas vacías o sin slug, mantiene MapNoCities y permite LoadCommand. RefreshAsync evita una segunda descarga al recuperar la selección. LoadSelectedCityAsync e inicio pierden dos capturas inalcanzables. Se conserva la recuperación desde caché al refrescar una selección existente. `M/Pages/FreeMapPage.xaml` sigue enlazando HasError y LoadCommand.

TM FreeMapViewModelTests, antes 5 fallos de 17. Después M `FreeMap|MapPin|Localization`, 43/43 y 44/44 al añadir el slug inválido y refresco manual. Dos vacíos, reapertura y ciudad sin marcadores, tres consultas de ciudades y una de detalle. Cancelación con otro consumidor, cambio de cuenta o viaje y selección ES/EN cubiertos. Compile Android correcto. Comparación exacta del ViewModel con el archivo inicial más tres bloques del lote y conservación de las pruebas previas. Ningún cambio propio en iconos o pines. Pendiente N para tocar el botón y verificar el mapa real.

Fuentes (1045 rutas) `6267AE55E3AC306AD6A03ADA299C025AF14807EF042BA81B9DD66B37A827180B`. Mobile.Tests `24C7CA3CA30FD4EC66429E565C59E56834B691E57E3B4444A6775010A4F3CE0E`.

### Verificación adicional de L-12 · SYN-01

Tras L-13 amplié la sonda de L-12 y encontré cinco fallos en 19. MobileBootstrapStore fuerza bootstrap ante cambio de slug y rechaza cuenta o viaje ajenos antes de persistir. OfflineSyncCoordinator comprueba el token vigente también al reanudar. MobileBootstrapCopies reconoce dos copias idénticas si su revisión ya supera el último estado observado, sin aceptar copias divergentes. TM MobileItinerarySyncTests cubre esas dos variantes. Después, sonda 19/19 en `$out/12-extra-bin`, DLL `954603AAA31B875386FE040BB974EA1105C8CAC08B6F3D36E52879E0962D9455`, M con los dos filtros de L-12 y L-13 combinados 109/109 y Compile Android correcto. Diff revisado.

Fuentes (1045 rutas) `71B6C81EC9428870E4F520597AA6FE8A2C34EDABD33EF7DE171C357593FA9EB0`. Mobile.Tests `75A661FB7B054A2C84622EFC8DA07A927D3C0008309682E51A3740042FBD5EB9`.

### L-14 · NET-01 · Verificado localmente

Independiente. `A/Services/GoogleRoutesService.cs`, EstimateAsync, retira por clave e instancia al completar la tarea, incluso sin esperas. Mantiene semáforo de tres y límite propio de 12 s. `A/Services/GooglePlacesService.cs`, AwaitSharedAsync y PendingRequest, registra consumidores bajo bloqueo corto por diccionario, arranca fuera del bloqueo y separa el último interesado antes de cancelar el transporte. Se conservan límites de 5 s y backoff. Las políticas de abandono son distintas.

TA GoogleRoutesServiceTests y GooglePlacesServiceTests, A `GooglePlacesServiceTests|GoogleRoutesServiceTests`. Antes 6 fallos de 23. Después 23/23, incluidos cancelación inicial, última, todos, timeout simulado, error tardío y reemplazo de clave. Revisión de diff y espacios correcta. Sin Google real.

Sonda temporal `$out/net-probe/NetProbe.csproj` con referencia a API, compilada con las banderas comunes y salida net-results. `dotnet "$out/net-results/bin/NetProbe/release/NetProbe.dll"`. Calentamiento de 5 claves, luego N=64 y 2N=128 claves sintéticas distintas por proveedor, dos consumidores por clave, ambos cancelados antes de soltar el handler. Una tanda por tamaño, espera final de 250 ms y GC. En ambos cortes y proveedores hubo 64/128 llamadas. Routes dejó terminar el transporte, Places canceló 64/128. Claves residuales en Routes 64/128 antes y 0/0 después, en Places 0/0 en ambos. Bytes asignados en el proceso según GetTotalAllocatedBytes, Routes 631.472/1.213.528 antes y 638.328/1.223.960 después, Places 791.320/1.581.608 antes y 771.488/1.541.784 después. Variación del heap vivo tras GC, Routes +61.648/+50.952 y luego +13.760/−1.592 bytes. Places −1.544/−1.544 y luego −656/−632. El ruido impide atribuir ahorro de memoria por objeto. La evidencia de corrección es la retirada de claves.

Fuentes (1045 rutas) `5CF35D58E3F6E242DC688D5B9193E1907E163A74176CD36F3E2A05C5971248E1`. Api.Tests `04225D454DED7DC8735356485CB484ED58A32871FF2D6D64B903234AF60AAF6B`.

### L-15 · UI-01 · Verificado localmente

Independiente. M/ViewModels `TravelChatCardViewModel.cs` elimina la suscripción global y refresca período, índice y etiquetas en RefreshLocalizedLabels. En `TravelChatViewModel.cs` el único OnCultureChanged despacha al hilo principal desde la suscripción del propietario. El parcial `TravelChatViewModel.CardLocalization.cs` toma por referencia las tarjetas de mensajes, propuestas, filas y detalle, incluidas las alternativas de FreeTime.Options. `TravelChatViewModel.DayPlanning.cs` quita las descartadas de los conjuntos de adaptación y personalización. Sin cambio en el tiempo de vida del propietario.

TM `TravelChatCardLocalizationTests.cs`, enlace del parcial en el csproj y montaje de colecciones en AssistantFreeTimeViewModelTestDependencies. Antes fallaron 2/2. Delegados globales al inicio, reemplazo y GC 0/64/64 y 64 de 64 tarjetas vivas. Después, M `TravelChat|AssistantFreeTime|AssistantDayProposal|Localization`, 64/64. Cero de 64 vivas manteniendo al padre y cero incremento de delegados. ES/EN, una notificación por propiedad y referencia, selección conservada y sin avisos a la cuenta anterior al vaciar colecciones. El ensayo simula la limpieza y llama al recorrido real en el hilo de prueba. Se revisó ResetForNewSession y el enlace del Picker. Compile Android y diff correctos. Pendiente N para comprobar dispatcher, navegación, cambio de cuenta y memoria en la interfaz real.

Fuentes (1047 rutas) `B5B9E0AE3123CE07D0DDF90F877FE5AF1D4575F07BC4575FF44398F18038C2A8`. Mobile.Tests `E1B6C75E07B59145B03825E5263B0D3257EF18A5E7ADDD92A1F9AE74BEA3F71D`.

### L-16 · TOOL-01 · Verificado localmente

Sin dependencia. Único cambio en `tools/DayPlanPerformance/DayPlanPerformance.csproj`, Compile Link a `TA/SyntheticPlaces.cs`. Antes CS0246 en DayPlanTestWorld.Source. Después `dotnet build $T` con las opciones comunes y salida nueva `$out/16-bank`, sin advertencias. P con `dotnet "$out/16-bank/bin/DayPlanPerformance/release/DayPlanPerformance.dll" "$out/16-performance.json"`, salida 0. Se validaron 1, 3 y 7 días, primera llamada, cinco calentamientos y 30 repeticiones por escenario. Ideas 4, 12 y 28. Medianas de 28 comandos y 3.056.320, 4.304.768 y 6.707.024 bytes respectivamente. p50/p95 locales en ms 33,10/55,75, 36,85/65,00 y 25,62/33,95. Cero lecturas SQL de Recommendations es coherente con la fuente sintética.

Limitación detectada en Program.cs y DayPlanTestWorld.Source, el JSON declara 1.000 recomendaciones pero el proveedor relacional usa 60 por ciudad en dos ciudades. Los tiempos solo describen esos 120 lugares y 100 planes previos. Corregir el rótulo o redimensionar el escenario queda fuera del único enlace autorizado. Diff y espacios revisados.

Fuentes (1047 rutas) `7721085C02B5F38C7F85D6D8A6217952F543D7635F21D42897A2CC58A801E5BB`. DLL `A44256B69BC7F76A3E59BDDF173459782D47FC783C9B655AFE158473DF4A3E10`. JSON `0139F015555E0D06FD85D492E01689D53A50B2C61F65CC985E945457D20792C0`.

### L-17 · M-05 · Verificado localmente

L-08 verde. Eliminada solo la materialización de active en `A/Pages/Admin/BuilderAccess.cshtml.cs`, GenerateUniquePinAsync. Sin tocar AccessPinAvailability, generación, comparadores, intentos ni criptografía. En `TA/PostgresPinGenerationTests.cs`, P e interceptor desde OnPostCreateAsync, con destino y sin PIN ocupados. Antes se contaron cuatro SELECT en vez de tres, con fallo 1/1. Después A con P `PostgresPinGenerationTests|AdminReservationsPageTests|PinLoginEndpointTests|Four_digit_paid_pin|AdminPinEndpointTests` 26/26. Una lectura de destino y dos de disponibilidad. Las pruebas de ADM-01 conservan el rechazo de reservado, activo, pendiente y concesión. Diff revisado.

Sonda temporal `$out/pin-probe/HashProbe.csproj` en Release, salida pin-results y ejecución de `bin/HashProbe/release/HashProbe.dll`. Cinco tandas de calentamiento de dos verificaciones y cinco muestras por tamaño, mitad Trip y mitad BuilderAccessGrant, valores sintéticos sin coincidencias, sin SQL ni generación cronometrada. Medianas para 8 y 16 verificaciones, 340,70 y 595,33 ms antes, 304,05 y 590,25 ms después. La comparación de hashes sigue siendo lineal. La mejora demostrada es una consulta menos.

Fuentes (1048 rutas) `C90DEA7E57352DE88E0BC7035BD50B890F0342AD80A00475BDE2F823873496DC`. Api.Tests `198EB178D11DEADF9DF800E814B1AAB3AEEB846FDA9D17560B50134CA8597B02`.

### L-18 · M-01 · Verificado localmente

L-06 verde. En TA, `EntitlementMappingCharacterizationTests.cs` amplía la comparación de JSON y orden, y caracteriza por HTTP búsqueda, guardado y feedback con permisos vacíos, vencidos, duplicados y múltiples. Comprueba DTO de resultados, decisiones y filas. `PostgresPlacesDestinationTests.cs` prueba Search y Details con viaje propio o concesión válida más reciente, excluyendo revocada, caducada, pendiente y ajena, con Google simulado. Antes 10/10 y P 1/1.

Primero `A/Controllers/PlacesController.cs`, Search y `A/Services/ItineraryService.cs` y `TravelAssistantFeedbackService.cs`, CanAccessRecommendation, pasan a UserEntitlementProjection.Map con instante único y orden original. Caracterización intermedia 10/10. Después Search y Details comparten GetDestinationIdAsync privado. A con P `PostgresPlacesDestinationTests|EntitlementMappingCharacterizationTests|TravelChatEndpointTests|Postgres_Separate_places_database` 43/43. Con logger detallado, SELECT de búsqueda y detalle antes y después 3 y 2 para viaje, 4 y 3 para Builder. Se conserva H-04, posibilidad de listar un lugar Paid sin paquete con suscripción de destino y rechazo en guardado y feedback. Diff y espacios correctos.

Fuentes (1049 rutas) `7B8D9158E2A70B4EE9A8FD6BCD910ABA8ECEE57F5D4BD8F11B2557DCF9B0B50A`. Api.Tests `AC642A7DC26E3D448F35A8607EECFA205D0DDFEF6484DE0CA100AC4E49D2D2A2`.

### L-19 · M-02 · Verificado localmente

Independiente. El cuerpo de las dos funciones era idéntico. `A/Services/RecommendationOpeningHours.cs` contiene IsOpenDuring interno y puro con el mismo parseo y límites. DeterministicRecommendationRanker.ApplyOpeningHoursScore conserva la guarda de ventana u horario ausente. TravelRecommendationPlanningService.IsOpenDuring conserva su retorno falso si faltan horarios. Se elimina una lista intermedia sin cambiar la política nocturna.

En TA, `DeterministicRecommendationRankerTests.cs` y `PlanningOpeningHoursTests.cs` verifican puntuaciones, orden, motivos y selección de comida en Rank y RankAsync, con horarios vacíos, inválidos, múltiples, exactos y nocturnos en es-ES y en-US. En el primer montaje dos casos de planificación coincidían por el texto inglés formado entre el título y la categoría. Usé un título neutro para aislar el horario antes de tocar producción. A `DeterministicRecommendationRankerTests|PlanningOpeningHoursTests|DayPlanServiceTests` 57/57 antes y 57/57 después. Diff y espacios correctos.

Fuentes (1051 rutas) `F7ADA0C14A22647C005C76262224B6183F69C0052A90CF6BC92D592869D5F8FE`. Api.Tests `F1110293A67C9F4F3C52E831DE1942A36060E1B59124DE3A06876F0E5C1AFA1A`.

### Verificación adicional de L-05 · CTA-01

Al contrastar CTA-01.b con dos cuentas registradas reproduje dos fallos en `TA/CommercePlanningTests.Verifying_another_existing_email`. Tras verificar correctamente el correo de B desde A, el DTO de B conservaba el viaje de A, tanto si B tenía viaje como si no. En `A/Services/EmailAccountService.VerifyCodeAsync` limité la elección posterior al commit a viajes del titular verificado. El viaje previo sigue teniendo preferencia cuando le pertenece, incluida la fusión. Esto añade una consulta si la sesión ya tenía viaje y conserva OTP, revocación y forma del DTO. Ningún cambio sobre históricos.

Amplié también `TA/FreeBuilderTrialTests.Account.cs`, Postgres_account_lost_verification_response, con HTTP, descarte del primer cuerpo, relectura independiente, 400 de reuso y recuperación sin sesión con desafío nuevo. A con P `Postgres_account_|CommercePlanningTests` 40/40. Verificados DTO y sesión persistida para ambos titulares en memoria, además de consumo único, recuperación y consentimiento en PostgreSQL. Diff correcto.

Fuentes (1051 rutas) `3A0AAD1A430A7B1218D92F39AAB3670C9F1AB78788B3987180B78269ED3755A1`. Api.Tests `0445AD042199DF65947B98B2179D8DC46EA1E919460AF4D6E2FE67D2529DD4C6`.

## Cierre integrado del Goal 3

### Comparación contra el plan

- Se implementaron 19 de 19 lotes LISTO en orden. Los 72 criterios tienen evidencia local con los límites descritos. Quedan fuera 14 lotes VALIDAR, 13 DECIDIR y 5 DIFERIDO. Ninguna decisión de producto ni migración nueva aplicada. No hay un lote LISTO bloqueado en implementación. La verificación nativa es parcial.
- Los cambios en cuenta, viaje, cierre de sesión y reintentos respetan el contrato de los clientes anteriores. Las pruebas usan consumidores simulados y JSON. Las hipótesis que exigen operaciones externas, usuarios reales o un dispositivo no se dan por resueltas.
- Las entradas, el documento de Figma, sus archivos asociados y los pines se conservaron. En los dos AppResources se recupera la huella inicial al excluir la línea de OfflinePlaces. El csproj de TM es el inicial con tres enlaces nuevos. En FreeMapViewModel y su test se comparó el contenido inicial, incluidas las ediciones previas, con las ramas y casos añadidos.
- HEAD inicial y final `ae7f96e71d93812bd15879f568bc8aa825e14914` en main. No hubo commits, push, PR ni despliegue. `git status --short -uall`, `git diff --stat`, `git diff --cached --stat`, `git diff --check` y `git diff --cached --check`. Índice con las mismas 28 líneas previas preparadas. El registro tiene solo intención de alta. Respecto del inventario inicial se modificaron 61 archivos y se añadieron 16 de código y pruebas, además de este registro. Sin bajas. Los nuevos se leyeron directamente y se revisaron espacios, fin de línea y conflictos.

Archivos nuevos propios fuera del registro, por raíz relativa del plan.

- A — `Services/RecommendationOpeningHours.cs`.
- M — `Services/MobileBootstrapCopies.cs`, `ViewModels/TravelChatViewModel.CardLocalization.cs`.
- TA — `AdminPageFactory.cs`, `AdminPinEndpointTests.cs`, `CapturedLog.cs`, `FreeBuilderTrialTests.Account.cs`, `LogPrivacyTests.cs`, `MobileSyncETagTests.cs`, `NotificationWorkerTests.cs`, `PlanningOpeningHoursTests.cs`, `PostgresPinGenerationTests.cs`, `PostgresPlacesDestinationTests.cs`, `PostgresReminderTitleTests.cs`.
- TM — `MobileItinerarySyncTests.cs`, `TravelChatCardLocalizationTests.cs`.

### Verificación adicional de CI-01 y aislamiento de las pruebas nuevas

La primera suite integrada pasó completa salvo la exportación privada. Al repetir solo los 46 casos PostgreSQL con agrupación de conexiones por defecto, `FreeBuilderTrialTests.Postgres_same_paid_pin_can_only_be_claimed_by_one_trip` recibió 200 y 401 en vez de 200 y 409. Pasó aislado. Tres ejecuciones del filtro reprodujeron el fallo, incluso una desde un clúster nuevo. Los registros de PostgreSQL mostraron 28, 26 y 28 rechazos por exceso de conexiones con el límite local de 100. Con `Pooling=false`, como especifica `azure-pipelines.yml`, habían pasado los 46 incluso antes de la corrección.

Para mantener el aislamiento al sumar siete casos relacionales, `TA/PerformanceDatabase.cs`, DisposeAsync, libera únicamente las conexiones del SearchPath de su esquema efímero antes de eliminarlo. No se vacía el conjunto global, no se eleva el límite y no se cambia el canje ni su aserción. El ajuste es del soporte de pruebas. DayPlanPerformance enlaza ese fichero y se volvió a validar. Después del cambio el mismo filtro local pasó 46/46 con agrupación activa y sin rechazos por límite. La ejecución con la opción exacta de CI consta a continuación.

### Resultados sobre la huella final

Fuentes (1051 rutas) `2B80E40247C31C0BDA0392CEED7012D903462E3650A9691246D739EB952F0362`. Api.Tests `5B9494ACF22C08C189974D7016324E3C39ED6155A52407AD60A94BE1C24CEAE3`. Para reproducir la primera huella, ordenar `git ls-files --cached --others --exclude-standard` con `Sort-Object -Unique`, excluir AUDITORIA.md, PLAN_MEJORAS.md e IMPLEMENTACION.md y calcular SHA-256 sobre los SHA-256 hexadecimales en mayúsculas de los contenidos unidos por LF en UTF-8 sin salto final.

Se repitieron las órdenes de la sección de entorno en Release con analizadores y fuentes de restauración locales. Salida base `artifacts/goal3-711d85`. Se usó esa raíz para A, `final-offline` para M, S y W, la carpeta del framework para cada compilación MAUI y `verified-bank` para T.

| Ejecución | Resultado observado |
|---|---|
| A con P, `dotnet test $A @flags @local --logger "trx;LogFileName=verified-api.trx" --results-directory $out` | 688 aprobadas, 0 fallos, 1 omitida en YukuTripEndpointTests por exportación privada. Incluye los 46 casos PostgreSQL. |
| M y S, `dotnet test` con sus proyectos y opciones comunes | 766 y 109 aprobadas. Total integrado con A de **1.563 aprobadas, 0 fallos y 1 omitida**. Las pruebas dirigidas y la sonda de sincronización se cuentan aparte. |
| A con P, `--no-build --no-restore --list-tests --filter "FullyQualifiedName~Postgres"` y `dotnet test $A @flags --no-restore --filter "FullyQualifiedName~Postgres" --logger "trx;LogFileName=verified-ci.trx" --results-directory $out` con `Pooling=false` | 46/46, diferencia cero con la lista, catálogo separado una vez, los 39 de L-04 y siete adicionales. Cero rechazos por exceso de conexiones. También 46/46 con el valor por defecto en pool-clean-ci.trx. |
| `dotnet build` de W y de los destinos MAUI según N del plan | W sin advertencias. Android y Windows sin errores. Con las mismas fuentes móviles, la compilación anterior al ajuste exclusivo de TA emitió 206 XC0025 en Android y 244 en Windows (206 XC0025, 36 MVVMTK0045, 2 CS0169), igual que la base. La repetición incremental emitió 0 y 243 respectivamente, sin diagnósticos nuevos. Persisten las advertencias de la compilación completa. |
| P independiente, `dotnet build $T` con opciones comunes y `dotnet "$out/verified-bank/bin/DayPlanPerformance/release/DayPlanPerformance.dll" "$out/verified-performance.json"` | Compilación sin advertencias y ejecución con código 0. 90/90 muestras válidas, 30 por escenario después de la primera llamada y cinco calentamientos. |

| Días | Ideas | Mediana de comandos | Mediana de bytes asignados | p50 ms | p95 ms |
|---|---|---|---|---|---|
| 1 | 4 | 28 | 3.054.896 | 29,30 | 44,35 |
| 3 | 12 | 28 | 4.301.368 | 39,85 | 109,11 |
| 7 | 28 | 28 | 6.779.376 | 31,42 | 46,30 |

Cero consultas SQL al catálogo en las muestras. Rige la limitación de L-16 de 120 lugares reales en la fuente sintética aunque la etiqueta del JSON indique 1.000. Estos datos describen la ejecución local y su variabilidad. No permiten inferir una mejora frente a la base que no compilaba.

**Entorno local al cierre.** Todos los servidores de prueba se detuvieron. Se comprobó la ausencia de postmaster.pid en los 20 directorios de PostgreSQL de esta salida y en el inicial bajo TEMP. La revisión automática de aprobación rechazó por política general la eliminación recursiva de ese primer directorio temporal de datos sintéticos, sin otro motivo indicado. Quedó en disco, junto con las salidas locales ignoradas en el repositorio. No distribuir esos directorios. No se conectó a producción.

### Matriz de verificación transversal

Las marcas de la lista corresponden a lógica local y a los controles de producción que se pudieron contrastar. No acreditan una prueba en el teléfono. Las referencias iniciales de archivo y línea proceden del plan, para localizar el cambio actual usar los símbolos anotados en la bitácora.

| Control | Evidencia y límite al cerrar |
|---|---|
| V-01 | L-05, L-07 y L-12. Relectura, revocación HTTP, contextos demorados, limpieza, reinicio simulado y cuenta siguiente. Faltan ciclo de vida nativo, SecureStorage real y activación coincidente con otra sincronización en curso. |
| V-02 | L-06 y L-18. Sesión ausente, viaje equivocado, distintos accesos, archivo y permisos con caducidad. Paridad de búsqueda, guardado y feedback, con H-04 conservado. No se cubrió cada cruce de rol, modo de prueba y pantalla. |
| V-03 | L-05 y L-06. Reintento sin consumir el primer cuerpo y comprobación de filas. El descarte ocurre en el cliente de prueba tras el commit. Falta un corte físico de red en primer plano y ciclo de vida móvil. Gastos y diario sin cambios. |
| V-04 | L-06 y L-10 a L-12. Alias, JSON sin campo opcional, etiqueta m2, respuesta degradada y recuperación. Pendiente ejecutar binarios antiguos y la matriz completa de rutas retiradas. |
| V-05 | L-07, L-10, L-12, L-13 y L-15. Compilación, lógica, ES/EN, error y reintento, cancelación, pines y cambios de cuenta. Sin ejecución de UI ni medición en equipo. |
| V-06 | Solo regresión general. Recuperación de clave, denegación de fotos y exportaciones fuera de la selección. |
| V-07 | L-02 a L-05, L-08 y L-17. Host local, roles, antifalsificación, libro simulado, recuento SQL y capturas de logs. El host de test no prueba el proxy ni TLS real. Kestrel de producción, importaciones privadas y revisión de históricos excluidos. |
| V-08 | Catálogo separado sobre P, caída y recuperación, simulación de Google, ranking y planificación por cultura. Sin llamadas a proveedores reales. No se agotaron todas las combinaciones de contenido y preferencias. |
| V-09 | Worker con emisor simulado, encolado, repetición, fallo y cancelación. Pendientes dos réplicas, dispositivo revocado, permiso denegado, recepción, enlaces e inicio en frío. |
| V-10 | Solo regresión general de compras y administración. No se hicieron ventas, pagos, bajas ni ajustes de conciliación o retención. |
| V-11 | P aislado, migraciones de las pruebas, filtro local de CI y reglas de exclusión. Sin cambios de infraestructura ni validación de Azure remoto. Permanecen registrados cuatro archivos de planes Terraform anteriores. PRE-01 no resuelve SEC-01. |
| V-12 | DayPlanPerformance compilado y ejecutado. No se generaron fuentes de QueryPerformance ni se ejecutaron otras utilidades ajenas a LISTO. |

### Prueba nativa pendiente

Se volvió a comprobar `adb devices` y `emulator -list-avds` al cerrar. Sin dispositivo ni AVD. Faltan Mac, Xcode y referencias de Apple en la caché local. En Android y en iOS compatible, utilizar una compilación de revisión contra un servidor local aislado y cuentas sintéticas, con PIN o contraseña. Los paquetes compilados aquí apuntan a loopback sin servicio y solo prueban compilación. No modificar la configuración de pantalla del sistema ni usar biometría. TalkBack sin ejecutar por preferencia del usuario.

1. Abrir en frío y reanudar, salir sin red y con red, volver a iniciar con otro usuario y otro viaje. Verificar inicio de sesión, navegación, revocación cuando haya conexión y ausencia de contenido previo.
2. En Hoy y Carpeta probar descarga vacía válida, catálogo caído, documento pendiente, cierre durante escritura y reintento al reconectar. Contrastar la revisión tras 304 con ambas copias. Comprobar Free sin llamada a la ruta de agenda restringida.
3. En Mapa repetir dos vacíos, reabrir, reintentar, cambiar ciudad, denegar ubicación y revisar leyenda, orden y selección de pines. En Asistente cambiar ES/EN con detalle y alternativas, mantener la selección y observar el hilo de UI y el recuento de tarjetas tras reinicios.
4. Recorrer carga, error, vacío, reintento, teclado y etiquetas largas con fuentes ampliadas solo dentro de la app. Revisar controles de 48 dp, descripciones de iconos y recorte en Release. Registrar plataforma, idioma, SHA del paquete usado y resultado por cada criterio.

### Artefactos de la verificación final

Huellas de los binarios y resultados locales de esta ejecución. Los artefactos no forman parte del diff y una nueva compilación puede generar otra firma o fechas distintas.

| Ruta relativa a `artifacts/goal3-711d85` | SHA-256 |
|---|---|
| `bin/TravelCompanion.Api.Tests/release/TravelCompanion.Api.Tests.dll` | `5B9494ACF22C08C189974D7016324E3C39ED6155A52407AD60A94BE1C24CEAE3` |
| `bin/TravelCompanion.Api.Tests/release/TravelCompanion.Api.dll` | `CC0DE77B3250FAC3CDFC32D059E778C3F066351006DD54800D3C95C342B79C9B` |
| `final-offline/bin/TravelCompanion.Mobile.Tests/release/TravelCompanion.Mobile.Tests.dll` | `447C9A1402A633DADB74BBDFAD1C3746DE418E09BDE67BBC6A21F8A9C547F49E` |
| `final-offline/bin/TravelCompanion.Shared.Tests/release/TravelCompanion.Shared.Tests.dll` | `04D5B4822E87AE38DDF45FC8B90BE918C97F3F935DE3794F8804CF6D8966C5F5` |
| `final-offline/bin/TravelCompanion.Notifications.Worker/release/TravelCompanion.Notifications.Worker.dll` | `F4F773AACC02EAD5E47E5BF409624AF458DF01C80EF88452F6326F53EA7B1D7C` |
| `final-offline/bin/TravelCompanion.Shared/release/TravelCompanion.Shared.dll` | `D83B72DA65B4693B384AED0217221D0EC6A50E32A305A38EB56EECD6D475C34C` |
| `net10.0-android/bin/TravelCompanion.Mobile/release_net10.0-android/com.yuku.travelcompanion.app-Signed.apk` | `ABD52B2A1983B9B45EE1EA58CB8BB6CBD347754D0D044F29F23FFF12A22F2BB3` |
| `net10.0-android/bin/TravelCompanion.Mobile/release_net10.0-android/com.yuku.travelcompanion.app-Signed.aab` | `FCB266C9F61E9F01CBC2993BBF341BB530A030703FA60A278D0D5262BC608464` |
| `net10.0-windows10.0.19041.0/bin/TravelCompanion.Mobile/release_net10.0-windows10.0.19041.0/TravelCompanion.Mobile.dll` | `C1012ED2EC92FE9BEA3E4D74FE7DD670CA9FF01465F79E068974DDE09C53EEFF` |
| `verified-api.trx` | `E090D7E734395A50EFFAB591B2D124040596397B2FA6DCAEF8C14852AB37014D` |
| `pool-clean-ci.trx` | `A7C8F52C95DBFC840A16A7D1245124756A431C2855C39D2998C4EE2390BA5697` |
| `verified-ci.trx` | `C92475474FD14C4F8DE815349993E06508C3D4B5C1F01F1B5A5E0BBCF7D8DBD1` |
| `verified-bank/bin/DayPlanPerformance/release/DayPlanPerformance.dll` | `543D3AE85BF7CC52724E27587E49E0AEBF7511BF32AC15789C515D9267DDB53B` |
| `verified-performance.json` | `561E6832E3D9F382992AAC1307E9DE73316D4E2A691E1513B2BA1CBF26D852D8` |
